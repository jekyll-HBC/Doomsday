"""Project project-local landmarks and draft candidate routes over visible OBJ surfaces."""

import argparse
from collections import Counter
import heapq
import json
from math import cos, hypot, radians
from pathlib import Path

import cv2
import numpy as np


HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[2]
START = (-18.531, 0.0, 1.431)
GEO_ORIGIN = np.array([113.567, 22.15188])
DEGREES_TO_M = np.array([111194.9266 * cos(radians(GEO_ORIGIN[1])), 110740.0])
ROADS = [b"Color_A07", b"_Color_006_2", b"Color_003", b"_Color_G10_1"]


def approximate_geography():
    photo_data = PROJECT / "Reconstruction/CampusRoute01/References/Mapillary-2022-10-09.json"
    alignment_data = PROJECT / "Reconstruction/Runs/CampusENConnected/alignment-data.json"
    photos = json.loads(photo_data.read_text(encoding="utf-8-sig"))
    poses = json.loads(alignment_data.read_text(encoding="utf-8-sig"))["poses"]
    geo = {photo["id"]: photo["computed_geometry"]["coordinates"] for photo in photos}
    samples = [(pose, geo[Path(pose["image"]).stem]) for pose in poses if Path(pose["image"]).stem in geo]
    xz = np.array([[pose["position"][key] for key in ("x", "z")] for pose, _ in samples])
    en = (np.array([point for _, point in samples]) - GEO_ORIGIN) * DEGREES_TO_M
    xz_delta = xz - xz.mean(0)
    en_delta = en - en.mean(0)
    left, singular_values, right = np.linalg.svd(xz_delta.T @ en_delta)
    if np.linalg.det(left @ right) < 0:
        left[:, -1] *= -1
        singular_values[-1] *= -1
    matrix = left @ right * (singular_values.sum() / (xz_delta * xz_delta).sum())
    offset = en.mean(0) - xz.mean(0) @ matrix
    errors = np.linalg.norm(xz @ matrix + offset - en, axis=1)
    return matrix, offset, errors


def shortest_raster_path(raster, start_xyz, requested_xyz, strict):
    x0, _, _, z1 = raster["bounds"]
    ppm = float(raster["ppm"])
    mats = raster["low_material"]
    high = raster["high"]
    low = raster["low"]
    road_mats = np.flatnonzero(np.isin(raster["materials"], ROADS)) + 1
    road = np.isin(mats, road_mats)
    valid = (np.abs(low) <= 0.35) & (high < 2.35)
    clearance = cv2.distanceTransform((valid & road if strict else valid).astype(np.uint8), cv2.DIST_L2, 5)

    def pixel(x, z):
        return round((x - x0) * ppm), round((z1 - z) * ppm)

    def nearest(point):
        u, v = pixel(point[0], point[2])
        radius = round(3.0 * ppm)
        candidates = [(hypot(dx, dy), (u + dx, v + dy)) for dy in range(-radius, radius + 1)
                      for dx in range(-radius, radius + 1)
                      if hypot(dx, dy) <= radius and 0 <= v + dy < valid.shape[0]
                      and 0 <= u + dx < valid.shape[1] and clearance[v + dy, u + dx] >= 2.0]
        if not candidates:
            raise ValueError(f"No candidate surface within 3 m of {point}")
        pick = min(candidates)
        return pick[1], pick[0] / ppm

    start, snap_start = nearest(start_xyz)
    end, snap_end = nearest(requested_xyz)
    queue = [(hypot(start[0] - end[0], start[1] - end[1]), start)]
    cost = {start: 0}
    prev = {}
    visited = set()
    moves = ((1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1))
    while queue:
        _, current = heapq.heappop(queue)
        if current in visited:
            continue
        visited.add(current)
        if current == end:
            break
        for dx, dy in moves:
            u, v = current[0] + dx, current[1] + dy
            if not (0 <= v < valid.shape[0] and 0 <= u < valid.shape[1]) or clearance[v, u] < 2.0:
                continue
            if dx and dy and (clearance[v, current[0]] < 2.0 or clearance[current[1], u] < 2.0):
                continue
            key = (u, v)
            weight = 1.0 + 2.0 / float(clearance[v, u]) + (0.0 if road[v, u] else 4.0)
            estimate = cost[current] + hypot(dx, dy) * weight
            if estimate < cost.get(key, float("inf")):
                cost[key] = estimate
                prev[key] = current
                heapq.heappush(queue, (estimate + hypot(end[0] - u, end[1] - v), key))
    if end not in visited:
        raise ValueError(f"No continuous raster candidate from {start_xyz} to {requested_xyz}")

    pixels = [end]
    while pixels[-1] != start:
        pixels.append(prev[pixels[-1]])
    pixels.reverse()
    thin = cv2.approxPolyDP(np.asarray(pixels, np.int32), 3.0, False).reshape(-1, 2)
    meters = [dict(x=round(x0 + u / ppm, 3), y=round(float(low[v, u]), 3), z=round(z1 - v / ppm, 3))
              for u, v in thin]
    meters[0] = dict(zip(("x", "y", "z"), start_xyz))
    return meters, {
        "lengthMeters": round(sum(hypot(b[0] - a[0], b[1] - a[1]) for a, b in zip(pixels, pixels[1:])) / ppm, 2),
        "rasterSnapStartMeters": round(snap_start, 2), "rasterSnapEndMeters": round(snap_end, 2),
        "preferredRoadFraction": round(sum(road[v, u] for u, v in pixels) / len(pixels), 3),
        "minimumRasterClearanceMeters": round(min(float(clearance[v, u]) for u, v in pixels) / ppm, 2),
        "materialSamples": Counter(raster["materials"][int(mats[v, u]) - 1].decode() for u, v in pixels),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--raster", type=Path, default=HERE / "obj-plan.npz")
    parser.add_argument("--targets", type=Path, default=HERE / "route-targets.json")
    parser.add_argument("--manifest", type=Path, default=HERE / "unity-route-candidates.json")
    parser.add_argument("--plot", type=Path, default=HERE / "route-candidates.png")
    args = parser.parse_args()
    raster = np.load(args.raster)
    config = json.loads(args.targets.read_text(encoding="utf-8"))
    matrix, offset, errors = approximate_geography()
    geo = {}
    for name, row in config["geoAnchors"].items():
        en = (np.array([row["longitude"], row["latitude"]]) - GEO_ORIGIN) * DEGREES_TO_M
        geo[name] = {**row, "projectedXZ": list(np.round((en - offset) @ np.linalg.inv(matrix), 2))}
    routes = []
    blocked = []
    base = cv2.imread(str(args.raster.with_suffix(".png")))
    x0, _, _, z1 = raster["bounds"]
    ppm = float(raster["ppm"])
    palette = [(74, 224, 255), (255, 235, 56), (255, 177, 196), (255, 255, 255), (234, 149, 94), (110, 255, 149), (184, 255, 223)]
    for index, target in enumerate(config["targets"]):
        label = target["label"]
        entry = {"id": target["id"], "label": label, "useNavigation": True, "evidence": target["evidence"],
                 "status": "obj-surface-candidate", "scope": target.get("scope", "connected-outdoor"),
                 "requestedGoal": dict(zip(("x", "y", "z"), target["goal"]))}
        try:
            waypoints, stats = shortest_raster_path(raster, tuple(target.get("start", START)), target["goal"], target.get("strict", False))
        except ValueError as error:
            blocked.append({**entry, "status": "no-continuous-raster-candidate", "reason": str(error)})
            print(label, str(error), flush=True)
            continue
        if "waypoints" in target:
            waypoints = [dict(zip(("x", "y", "z"), xyz)) for xyz in target["waypoints"]]
        routes.append({**entry, "waypoints": waypoints, "objRasterEvidence": stats})
        print(f"{label}: {stats['lengthMeters']} m; points={len(waypoints)}; road={stats['preferredRoadFraction']}", flush=True)
        coordinates = np.asarray([(round((p["x"] - x0)*ppm), round((z1 - p["z"])*ppm)) for p in waypoints], np.int32)
        color = palette[index % len(palette)]
        cv2.polylines(base, [coordinates], False, (30, 27, 32), 5, cv2.LINE_AA)
        cv2.polylines(base, [coordinates], False, color, 2, cv2.LINE_AA)
        end = tuple(coordinates[-1])
        cv2.circle(base, end, 5, color, -1, cv2.LINE_AA)
        position = (end[0] + 8, end[1] - 8)
        cv2.putText(base, target["mapLabel"], position, cv2.FONT_HERSHEY_SIMPLEX, 0.5, (23, 23, 29), 3, cv2.LINE_AA)
        cv2.putText(base, target["mapLabel"], position, cv2.FONT_HERSHEY_SIMPLEX, 0.5, color, 1, cv2.LINE_AA)
    cv2.imwrite(str(args.plot), base)
    data = {
        "coordinateContract": "Unity X=SketchUp X+1080; Y=SketchUp Z; Z=SketchUp Y-2240; all in meters",
        "rasterNotes": "Top-down raster uses visible OBJ faces; low/overhead filtering and footprint clearance are planning evidence. Test actual CharacterController, Unity wall collisions, ground and route endpoints before changing status.",
        "geography": {"role": "Approximate landmark identification only", "sampleStableMatchCount": len(errors),
                      "medianFitMeters": float(np.median(errors)), "maxFitMeters": float(errors.max()),
                      "matrixXZToEastNorth": matrix.tolist(), "offsetEastNorthM": offset.tolist(),
                      "geographicOriginLonLat": GEO_ORIGIN.tolist(), "degreeToMeters": DEGREES_TO_M.tolist(),
                      "heading": "+X roughly geographic north; -Z roughly geographic east", "anchors": geo},
        "routes": routes, "blocked": blocked,
    }
    args.manifest.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
