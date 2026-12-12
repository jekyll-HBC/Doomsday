"""Extract measured road-top faces from the unfiltered campus OBJ for Unity collision."""

import argparse
from collections import Counter
import json
from pathlib import Path


def projected_area(points):
    origin = points[0]
    return 0.5 * sum((a[0] - origin[0]) * (b[2] - origin[2]) -
                     (b[0] - origin[0]) * (a[2] - origin[2])
                     for a, b in zip(points, points[1:]))


def extract(source, names):
    vertices = []
    ground = {group: [] for group in names}
    group = ""
    with source.open("r", encoding="utf-8", errors="replace") as stream:
        for line in stream:
            if line.startswith("v "):
                x, z, y = map(float, line[2:].split())
                # Unity OBJ import mirrors X, so write the intermediate position in its source handedness.
                vertices.append((-(x + 1080), y, z - 2240))
            elif line.startswith("g "):
                group = line.split()[1]
            elif group in names and line.startswith("f "):
                indices = [int(item.split("/", 1)[0]) for item in line[2:].split()]
                positions = [vertices[index - 1 if index > 0 else index] for index in indices]
                low, high = min(point[1] for point in positions), max(point[1] for point in positions)
                area = projected_area(positions)
                if low < -2.0 or high > 3.0 or abs(area) < 0.0005:
                    continue
                # Road planes are flat or gently sloped. Drop wall and curb sides by XZ footprint.
                if high - low > 0.12 and abs(area) < (high - low)**2:
                    continue
                ground[group].append(positions if area < 0 else positions[::-1])
    return ground


def write_obj(path, ground):
    vertices = {}
    with path.open("w", encoding="ascii", newline="\n") as stream:
        stream.write("# Original campus road tops, metres, OBJ coordinates for Unity\n")
        for polygons in ground.values():
            for polygon in polygons:
                for point in polygon:
                    if point not in vertices:
                        vertices[point] = len(vertices) + 1
                        stream.write("v {:.8f} {:.8f} {:.8f}\n".format(*point))
        for group, polygons in ground.items():
            stream.write(f"o Road_{group}\n")
            for polygon in polygons:
                stream.write("f " + " ".join(str(vertices[point]) for point in polygon) + "\n")
    return len(vertices)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("asset", type=Path)
    parser.add_argument("selection", type=Path)
    args = parser.parse_args()
    selection = json.loads(args.selection.read_text(encoding="utf-8"))
    surfaces = extract(args.source, selection["groups"])
    face_counts = Counter({group: len(faces) for group, faces in surfaces.items()})
    if not face_counts or not all(face_counts.values()):
        raise ValueError(f"A selected OBJ group has no suitable measured road tops: {face_counts}")
    count = write_obj(args.asset, surfaces)
    print(f"{count} vertices, {face_counts.total()} measured road faces: {dict(face_counts)}")


if __name__ == "__main__":
    main()
