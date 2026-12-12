"""Inventory and draw all visible OBJ faces in the established Unity coordinates."""

import argparse
import csv
from collections import Counter
from pathlib import Path
import re

import cv2
import numpy as np


def main(obj, output):
    # Grid matches Unity's orthographic camera. Image up is Unity +Z.
    x0, x1, z0, z1 = -300, 890, -600, 280
    ppm = 2
    shape = ((z1 - z0) * ppm, (x1 - x0) * ppm)
    vertices = []
    polygons = []
    groups = {}
    fbx_nodes = {}
    material_ids = {}
    tags = b""
    with obj.open("rb") as stream:
        for line in stream:
            if line.startswith(b"v "):
                x, z, y = map(float, line[2:].split())
                vertices.append((x + 1080, y, z - 2240))
            elif line.startswith(b"g "):
                tags = line[2:].strip()
                chain = tags.split()
                parent = chain[-2] if len(chain) > 1 else b"Campus"
            elif line.startswith(b"usemtl "):
                material = line[7:].strip()
                index = material_ids.setdefault(material, len(material_ids) + 1)
            elif line.startswith(b"f "):
                mesh = tags.split(maxsplit=1)[0]
                pts = [vertices[int(entry.split(b"/", 1)[0]) - 1] for entry in line[2:].split()]
                record = groups.get(mesh)
                if record is None:
                    record = groups[mesh] = [tags, 0, list(pts[0]), list(pts[0]), Counter()]
                record[1] += 1
                record[4][material] += 1
                node = fbx_nodes.get((parent, material))
                if node is None:
                    node = fbx_nodes[parent, material] = [0, 0, list(pts[0]), list(pts[0])]
                node[0] += 1
                if len(set(pts)) < 3:
                    node[1] += 1
                for point in pts:
                    for axis, value in enumerate(point):
                        record[2][axis] = min(value, record[2][axis])
                        record[3][axis] = max(value, record[3][axis])
                        node[2][axis] = min(value, node[2][axis])
                        node[3][axis] = max(value, node[3][axis])
                area = sum(a[0]*b[2] - a[2]*b[0] for a, b in zip(pts, pts[1:] + pts[:1])) / 2
                if abs(area) >= 0.035:
                    height = sum(p[1] for p in pts) / len(pts)
                    polygons.append((height, index, pts))

    output.mkdir(exist_ok=True, parents=True)
    with (output / "source-objects.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["OBJ mesh", "OBJ group chain", "polygons", "min X", "min Y", "min Z",
                         "max X", "max Y", "max Z", "materials (polygon counts)"])
        for mesh, (chain, count, minimum, maximum, mats) in groups.items():
            writer.writerow([mesh.decode(), chain.decode(), count, *minimum, *maximum,
                             " | ".join(f"{mat.decode()} ({n})" for mat, n in mats.most_common())])

    with (output / "source-fbx-nodes.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(["FBX renderer", "source polygons", "degenerate by vertex count",
                         "min X", "min Y", "min Z", "max X", "max Y", "max Z", "material"])
        for (parent, material), (count, degenerate, minimum, maximum) in sorted(fbx_nodes.items()):
            name = re.sub(r'["\\\r\n]+', '_', parent.decode() + "_" + material.decode())
            writer.writerow([name, count, degenerate, *minimum, *maximum, material.decode()])

    heights = np.full(shape, -1000, np.float32)
    low = heights.copy()
    top_material = np.zeros(shape, np.uint16)
    low_material = top_material.copy()
    for height, material, pts in sorted(polygons, key=lambda row: row[0]):
        pixel = np.array([(round((x - x0)*ppm*16 - 8), round((z1 - z)*ppm*16 - 8))
                          for x, _, z in pts], np.int32)
        cv2.fillPoly(heights, [pixel], height, shift=4)
        cv2.fillPoly(top_material, [pixel], material, shift=4)
        if height < 6:
            cv2.fillPoly(low, [pixel], height, shift=4)
            cv2.fillPoly(low_material, [pixel], material, shift=4)

    colors = np.zeros((len(material_ids) + 1, 3), np.uint8)
    colors[0] = (37, 31, 27)
    material = b""
    with obj.with_suffix(".mtl").open("rb") as stream:
        for line in stream:
            if line.startswith(b"newmtl "):
                material = line[7:].strip()
            if line.startswith(b"Kd ") and material in material_ids:
                colors[material_ids[material]] = np.clip(np.array(list(map(float, line[3:].split())))[::-1] * 200 + 35, 0, 255)
    plan = colors[top_material].copy()
    edges = cv2.morphologyEx(np.uint8(np.clip(heights + 10, 0, 255)), cv2.MORPH_GRADIENT, np.ones((3, 3), np.uint8))
    plan[edges > 3] = (plan[edges > 3] * 0.66).astype(np.uint8)
    cv2.imwrite(str(output / "source-overview.png"), plan)
    np.savez_compressed(output / "source-grid.npz", high=heights, low=low, low_material=low_material,
                        materials=list(material_ids), bounds=(x0, x1, z0, z1), ppm=ppm)
    print(f"{sum(record[1] for record in groups.values())} OBJ polygons, {len(groups)} groups, {len(material_ids)} materials")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("obj", type=Path)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parent)
    args = parser.parse_args()
    main(args.obj, args.output)
