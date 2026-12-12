"""Extract a textured OBJ section in the coordinate system used by CampusRoute01."""

import argparse
import shutil
from collections import defaultdict
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("campus_obj", type=Path)
    parser.add_argument("section_obj", type=Path)
    parser.add_argument("--bounds", type=float, nargs=4, required=True,
                        metavar=("MIN_X", "MAX_X", "MIN_Z", "MAX_Z"))
    args = parser.parse_args()
    x_min, x_max, z_min, z_max = args.bounds
    source = args.campus_obj
    output = args.section_obj
    output.parent.mkdir(parents=True, exist_ok=True)
    positions, uvs, normals = [None], [None], [None]
    remapped_positions, remapped_uvs, remapped_normals = {}, {}, {}
    faces = defaultdict(list)
    material = "Default"

    def remap(old, new, index):
        canonical = index if index > 0 else len(old) + index
        return new.setdefault(canonical, len(new) + 1)

    with source.open(encoding="utf-8") as stream:
        for line in stream:
            key, _, value = line.strip().partition(" ")
            if key == "v":
                x, y, z = map(float, value.split())
                positions.append((x + 1080, z, y - 2240))
            elif key == "vt":
                uvs.append(value)
            elif key == "vn":
                x, y, z = map(float, value.split())
                normals.append((x, z, y))
            elif key == "usemtl":
                material = value
            elif key == "f":
                tokens = [token.split("/") for token in value.split()]
                vertices = [positions[int(token[0])] for token in tokens]
                xs, _, zs = zip(*vertices)
                if min(xs) > x_max or max(xs) < x_min or min(zs) > z_max or max(zs) < z_min:
                    continue
                face = []
                for token in tokens:
                    face.append("/".join(str(remap(old, new, int(index))) if index else ""
                                         for old, new, index in zip(
                                             (positions, uvs, normals),
                                             (remapped_positions, remapped_uvs, remapped_normals), token)))
                faces[material].append("f " + " ".join(face) + "\n")

    # Unity's OBJ importer mirrors X. Author the intermediate geometry in that
    # right-handed space so the imported coordinates agree with CampusRoute01.
    with output.open("w", encoding="utf-8") as stream:
        stream.write(f"mtllib {output.stem}.mtl\no CampusSection\n")
        for index in remapped_positions:
            x, y, z = positions[index]
            stream.write(f"v {-x:.6f} {y:.6f} {z:.6f}\n")
        for index in remapped_uvs:
            stream.write(f"vt {uvs[index]}\n")
        for index in remapped_normals:
            x, y, z = normals[index]
            stream.write(f"vn {-x:.8g} {y:.8g} {z:.8g}\n")
        for name, group in faces.items():
            stream.write(f"usemtl {name}\n")
            stream.writelines(group)

    mtl = source.with_suffix(".mtl").read_text(encoding="utf-8")
    materials = []
    for block in mtl.split("newmtl ")[1:]:
        name, _, lines = block.partition("\n")
        if name.strip() not in faces:
            continue
        records = []
        for line in lines.splitlines():
            if line.startswith("map_Kd "):
                relative = Path(line.split(maxsplit=1)[1])
                local = output.parent / relative
                local.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source.parent / relative, local)
            records.append(line)
        materials.append(f"newmtl {name}\n" + "\n".join(records))
    output.with_suffix(".mtl").write_text("\n\n".join(materials) + "\n", encoding="utf-8")
    print(f"{len(remapped_positions):,} positions, {sum(map(len, faces.values())):,} faces, {len(faces)} materials")


if __name__ == "__main__":
    main()
