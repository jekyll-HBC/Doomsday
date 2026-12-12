"""Retriangulate the source's discarded Mesh22220 track paint/paving fragment."""

import argparse
import json
from pathlib import Path

from shapely import constrained_delaunay_triangles, get_parts, make_valid
from shapely.geometry import Polygon


def main(source, output):
    vertices = []
    repairs = []
    group = material = b""
    with source.open("rb") as stream:
        for line in stream:
            if line.startswith(b"v "):
                x, z, y = map(float, line[2:].split())
                vertices.append((x + 1080, y, z - 2240))
            elif line.startswith(b"g "):
                group = line[2:].split()[0]
            elif line.startswith(b"usemtl "):
                material = line[7:].strip()
            elif line.startswith(b"f ") and group == b"Mesh22220" and material == b"_WhiteSmoke_":
                points = [vertices[int(part.split(b"/")[0]) - 1] for part in line[2:].split()]
                if min(x for x, _, _ in points) > -35 or max(x for x, _, _ in points) < -32:
                    continue
                y = points[0][1]
                if any(abs(height - y) > 0.0001 for _, height, _ in points):
                    raise ValueError("The identified SketchUp surface is not horizontal.")
                sketch = Polygon((x, z) for x, _, z in points)
                if sketch.is_valid:
                    raise ValueError("Expected the rejected self-intersecting source face.")
                area = 0.0
                for part in get_parts(make_valid(sketch)):
                    if part.geom_type != "Polygon":
                        continue
                    for triangle in get_parts(constrained_delaunay_triangles(part)):
                        ring = list(triangle.exterior.coords)[:3]
                        if triangle.exterior.is_ccw:
                            ring.reverse()
                        repairs.extend(dict(x=x, y=y, z=z) for x, z in ring)
                        area += triangle.area
                if not 1.30 < area < 1.50:
                    raise ValueError(f"Unexpected repair area {area:.3f} square metres.")
    if not repairs:
        raise ValueError("Missing source face Mesh22220 / _WhiteSmoke_.")
    output.write_text(json.dumps({"vertices": repairs}, indent=2), encoding="utf-8")
    print(f"Mesh22220: {len(repairs) // 3} triangles.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("obj", type=Path)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().with_name("track-paving.json"))
    args = parser.parse_args()
    main(args.obj, args.output)
