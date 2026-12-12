"""Rasterize the original SketchUp OBJ in the project's Unity X/Z coordinates."""

import argparse
import math
from pathlib import Path

import cv2
import numpy as np


def scan(obj, bounds):
    x0, x1, z0, z1 = bounds
    vertices = []
    polygons = []
    material = b""
    group = b""
    with obj.open("rb") as stream:
        for line in stream:
            if line.startswith(b"v "):
                x, z, y = map(float, line[2:].split())
                vertices.append((x + 1080, y, z - 2240))
            elif line.startswith(b"usemtl "):
                material = line[7:].strip()
            elif line.startswith(b"g "):
                group = line[2:].strip().split()[0]
            elif line.startswith(b"f "):
                ids = [int(item.split(b"/", 1)[0]) for item in line[2:].split()]
                pts = [vertices[i-1 if i > 0 else i] for i in ids]
                if (all(p[0] < x0 for p in pts) or all(p[0] > x1 for p in pts)
                        or all(p[2] < z0 for p in pts) or all(p[2] > z1 for p in pts)):
                    continue
                area = sum((a[0]*b[2] - a[2]*b[0]) for a, b in zip(pts, pts[1:] + pts[:1])) / 2
                if abs(area) >= 0.12:
                    polygons.append((pts, material, group))
    return polygons


def write_plan(polygons, bounds, ppm, path):
    x0, x1, z0, z1 = bounds
    width = round((x1 - x0) * ppm) + 1
    height = round((z1 - z0) * ppm) + 1
    low = np.full((height, width), -1000, np.float32)
    high = low.copy()
    material_ids = {name: i + 1 for i, name in enumerate(dict.fromkeys(face[1] for face in polygons))}
    group_ids = {name: i + 1 for i, name in enumerate(dict.fromkeys(face[2] for face in polygons))}
    low_material = np.zeros((height, width), np.uint16)
    high_group = np.zeros((height, width), np.uint16)
    sorted_faces = sorted(polygons, key=lambda face: sum(p[1] for p in face[0])/len(face[0]))
    for pts, material, group in sorted_faces:
        y = sum(p[1] for p in pts) / len(pts)
        pixel = np.array([(round((p[0] - x0)*ppm*16), round((z1 - p[2])*ppm*16)) for p in pts], np.int32)
        cv2.fillPoly(high, [pixel], y, shift=4)
        cv2.fillPoly(high_group, [pixel], group_ids[group], shift=4)
        if y < 5:
            cv2.fillPoly(low, [pixel], y, shift=4)
            cv2.fillPoly(low_material, [pixel], material_ids[material], shift=4)

    ground = np.zeros((height, width, 3), np.uint8)
    valid = low > -999
    rng = np.random.default_rng(334)
    palette = np.vstack([[18, 20, 23], rng.integers(55, 160, size=(len(material_ids), 3))]).astype(np.uint8)
    ground[valid] = palette[low_material[valid]]
    raised = high > 5
    blue = cv2.applyColorMap(np.uint8(np.clip(high / 40.0 * 200 + 50, 0, 255)), cv2.COLORMAP_TURBO)
    ground[raised] = blue[raised]
    gap = 10 if x1 - x0 <= 230 else 25
    for x in range(math.ceil(x0/gap)*gap, math.floor(x1/gap)*gap + 1, gap):
        px = round((x - x0)*ppm)
        cv2.line(ground, (px, 0), (px, height), (106, 118, 121), 1)
        cv2.putText(ground, str(x), (px + 2, 15), cv2.FONT_HERSHEY_SIMPLEX, 0.4, (235, 240, 240))
    for z in range(math.ceil(z0/gap)*gap, math.floor(z1/gap)*gap + 1, gap):
        py = round((z1 - z)*ppm)
        cv2.line(ground, (0, py), (width, py), (106, 118, 121), 1)
        cv2.putText(ground, str(z), (4, py - 4), cv2.FONT_HERSHEY_SIMPLEX, 0.4, (235, 240, 240))
    if x0 <= -18.531 <= x1 and z0 <= 1.431 <= z1:
        p = (round((-18.531 - x0)*ppm), round((z1 - 1.431)*ppm))
        cv2.circle(ground, p, 7, (250, 250, 255), 2)
        cv2.putText(ground, "N endpoint", (p[0]+10, p[1]-7), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 255), 1, cv2.LINE_AA)
    cv2.imwrite(str(path), ground)
    np.savez_compressed(path.with_suffix(".npz"), high=high, low=low, high_group=high_group,
                        low_material=low_material, groups=list(group_ids),
                        materials=list(material_ids), bounds=bounds, ppm=ppm)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("obj", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--bounds", type=float, nargs=4, default=(-240, 180, -400, 160))
    parser.add_argument("--ppm", type=float, default=2.5, help="Pixels per Unity meter")
    args = parser.parse_args()
    polygons = scan(args.obj, args.bounds)
    print(f"Included {len(polygons)} polygons", flush=True)
    write_plan(polygons, args.bounds, args.ppm, args.output)


if __name__ == "__main__":
    main()
