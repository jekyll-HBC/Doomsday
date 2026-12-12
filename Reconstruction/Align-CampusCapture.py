"""Align two undistorted COLMAP models from named and independently checked image landmarks."""

import argparse
import json
from collections import Counter
from pathlib import Path

import numpy as np
from matplotlib.path import Path as Polygon
from scipy.optimize import least_squares
from scipy.spatial.transform import Rotation


def read_model(folder):
    cameras = {}
    for line in (folder / "cameras.txt").read_text().splitlines():
        if line.startswith("#") or not line.strip():
            continue
        number, model, _, _, fx, fy, cx, cy = line.split()
        if model != "PINHOLE":
            raise ValueError("Export undistorted PINHOLE cameras before alignment.")
        fx, fy, cx, cy = map(float, (fx, fy, cx, cy))
        cameras[number] = np.array([[fx, 0, cx], [0, fy, cy], [0, 0, 1]])
    poses = {}
    with (folder / "images.txt").open(encoding="utf-8") as stream:
        for line in stream:
            if line.startswith("#") or not line.strip():
                continue
            _, qw, qx, qy, qz, tx, ty, tz, camera, name = line.split(maxsplit=9)
            next(stream)
            r = Rotation.from_quat([qx, qy, qz, qw]).as_matrix()
            t = np.array([tx, ty, tz], dtype=float)
            poses[name.strip()] = (r, t, cameras[camera] @ np.column_stack([r, t]))
    return poses


def triangulate(poses, tracks, landmark):
    views = [(poses[name][2], 2 * (np.array(marks[landmark]) - origin))
             for name, origin, marks in tracks if marks[landmark] is not None]
    if len(views) < 3:
        raise ValueError(f"Landmark {landmark} needs at least three views per model")
    system = [coord * matrix[2] - matrix[axis]
              for matrix, pixel in views for axis, coord in enumerate(pixel)]
    _, _, vh = np.linalg.svd(system)
    initial = vh[-1, :3] / vh[-1, 3]

    def residual(point):
        projections = [matrix @ np.append(point, 1) for matrix, _ in views]
        return np.concatenate([proj[:2] / proj[2] - pixel
                               for proj, (_, pixel) in zip(projections, views)])

    fit = least_squares(residual, initial, loss="soft_l1", f_scale=3)
    return fit.x, np.linalg.norm(fit.fun.reshape(-1, 2), axis=1).tolist()


def fit_similarity(source, target):
    source_center, target_center = source.mean(axis=0), target.mean(axis=0)
    x, y = source - source_center, target - target_center
    u, singular, vh = np.linalg.svd(y.T @ x)
    signs = np.array([1, 1, np.sign(np.linalg.det(u @ vh))])
    rotation = (u * signs) @ vh
    scale = (singular @ signs) / np.square(x).sum()
    return rotation, scale, target_center - scale * rotation @ source_center


def xyz(value):
    return np.array([value["x"], value["y"], value["z"]])


def ground_points(model, ground):
    polygons = ground["polygons"]
    views = Counter()
    with (model / "images.txt").open(encoding="utf-8") as stream:
        for line in stream:
            if line.startswith("#") or not line.strip():
                continue
            name = line.split(maxsplit=9)[9].strip()
            points = np.fromstring(next(stream), sep=" ").reshape(-1, 3)
            if name in polygons:
                inside = Polygon(polygons[name]).contains_points(points[:, :2])
                views.update(set(points[inside & (points[:, 2] > 0), 2].astype(int)))
    selected = []
    for line in (model / "points3D.txt").read_text().splitlines():
        if line.startswith("#") or not line.strip():
            continue
        fields = line.split(maxsplit=8)
        if views[int(fields[0])] >= 2:
            selected.append(fields[1:4])
    if len(selected) < 12:
        raise ValueError("Ground marking needs more triangulated points visible in multiple views.")
    return np.array(selected, float)


def fit_ground_level(initial, source, controls, ground_y):
    rotation, scale, offset = initial
    points = scale * (source @ rotation.T) + offset
    predictors = np.column_stack([points[:, 0], points[:, 2], np.ones(len(points))])
    best = np.zeros(len(points), bool)
    rng = np.random.default_rng(42)
    for _ in range(1500):
        sample = rng.choice(len(points), 3, replace=False)
        if abs(np.linalg.det(predictors[sample])) < 1e-4:
            continue
        model = np.linalg.solve(predictors[sample], points[sample, 1])
        inliers = np.abs(predictors @ model - points[:, 1]) < 0.12
        if inliers.sum() > best.sum():
            best = inliers
    if best.sum() < len(points) * 0.6:
        raise ValueError("Ground observations do not support a single local plane.")
    center = source[best].mean(axis=0)
    _, _, axes = np.linalg.svd(source[best] - center, full_matrices=False)
    up = rotation @ axes[-1]
    up *= np.sign(up[1])
    world_up = np.array([0, 1, 0])
    tilt, _ = Rotation.align_vectors([world_up], [up])
    level = tilt.as_matrix() @ rotation

    def transform(parameters):
        theta, x, z, log_s = parameters
        r = Rotation.from_rotvec(theta * world_up).as_matrix() @ level
        s = np.exp(log_s)
        return r, s, np.array([x, ground_y - s * (r @ center)[1], z])

    def residual(parameters):
        r, s, t = transform(parameters)
        errors = []
        for projection, point, pixel in controls:
            uvw = projection @ np.append(r.T @ (point - t) / s, 1)
            errors.extend(uvw[:2] / uvw[2] - pixel)
        return errors

    trial = [0, offset[0], offset[2], np.log(scale)]
    solution = least_squares(residual, trial, loss="soft_l1", f_scale=3)
    r, s, t = transform(solution.x)
    heights = (s * (source[best] @ r.T) + t)[:, 1] - ground_y
    report = {"inliers": int(best.sum()), "selectedPoints": len(source),
              "planeRmsMeters": float(np.sqrt(np.mean(heights ** 2))),
              "targetGroundY": ground_y, "fitMedianPx": float(np.median(
                  np.linalg.norm(np.array(solution.fun).reshape(-1, 2), axis=1)))}
    return r, s, t, report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture_model", type=Path)
    parser.add_argument("reference_run", type=Path)
    parser.add_argument("observations", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--ground", type=Path)
    args = parser.parse_args()
    capture = read_model(args.capture_model)
    reference = read_model(args.reference_run / "CameraText")
    ref_to_world = json.loads((args.reference_run / "alignment-data.json").read_text())
    observations = json.loads(args.observations.read_text())
    names = observations["names"]
    holdouts = observations["holdouts"]
    capture_points, capture_errors = zip(*(triangulate(capture, observations["capture"], i)
                                           for i in range(len(names))))
    reference_points, reference_errors = zip(*(triangulate(reference, observations["reference"], i)
                                               for i in range(len(names))))
    fit = [i for i in range(len(names)) if i not in holdouts]
    rotation, scale, offset = fit_similarity(np.array(capture_points)[fit], np.array(reference_points)[fit])
    controls = [(capture[name][2], reference_points[i], 2 * (np.array(marks[i]) - origin))
                for name, origin, marks in observations["capture"] for i in fit if marks[i] is not None]

    # Fit the capture's projections directly. Distant landmarks are poorly conditioned
    # when the camera approaches them head-on, so avoid fitting their capture depth.
    def residual(parameters):
        r = Rotation.from_rotvec(parameters[:3]).as_matrix()
        t = parameters[3:6]
        s = np.exp(parameters[6])
        values = []
        for projection, point, pixel in controls:
            xyz = r.T @ (point - t) / s
            uvw = projection @ np.append(xyz, 1)
            values.extend(uvw[:2] / uvw[2] - pixel)
        return values

    initial = np.r_[Rotation.from_matrix(rotation).as_rotvec(), offset, np.log(scale)]
    solution = least_squares(residual, initial, loss="soft_l1", f_scale=3, max_nfev=3000)
    rotation = Rotation.from_rotvec(solution.x[:3]).as_matrix()
    offset, scale = solution.x[3:6], np.exp(solution.x[6])
    print("Control fit median reprojection (px):", np.median(np.linalg.norm(np.array(solution.fun).reshape(-1, 2), axis=1)))

    mirror = np.diag([1, -1, 1])
    ref_rotation = ref_to_world["splatRotation"]
    ref_r = Rotation.from_quat([*xyz(ref_rotation), ref_rotation["w"]]).as_matrix()
    ref_matrix = ref_to_world["splatScale"] * ref_r @ mirror
    ref_offset = xyz(ref_to_world["splatPosition"])
    world_offset = ref_offset + ref_matrix @ offset
    world_rotation = ref_r @ mirror @ rotation @ mirror
    world_scale = ref_to_world["splatScale"] * scale
    world_matrix = world_scale * world_rotation @ mirror
    ground_report = None
    edges = []
    if args.ground:
        ground = json.loads(args.ground.read_text())
        world_controls = [(projection, ref_offset + ref_matrix @ point, pixel)
                          for projection, point, pixel in controls]
        ground_source = ground_points(args.capture_model, ground)
        rotation_including_mirror = world_rotation @ mirror
        rotation_including_mirror, world_scale, world_offset, ground_report = fit_ground_level(
            (rotation_including_mirror, world_scale, world_offset), ground_source,
            world_controls, ground["targetGroundY"])
        world_rotation = rotation_including_mirror @ mirror
        world_matrix = world_scale * rotation_including_mirror
        for image, pixels in ground.get("edges", {}).items():
            r, t, projection = capture[image]
            camera_center = world_offset - world_matrix @ r.T @ t
            row = {"image": image}
            for name, pixel in zip(("left", "right"), pixels):
                ray = world_matrix @ np.linalg.solve(projection[:, :3], [*pixel, 1])
                if ray[1] >= 0:
                    raise ValueError(f"{image} edge ray does not point downward.")
                row[name] = (camera_center + (ground["targetGroundY"] - camera_center[1]) / ray[1] * ray).tolist()
            edges.append(row)

    landmarks = []
    for i, name in enumerate(names):
        position = world_offset + world_matrix @ capture_points[i]
        reference_position = ref_offset + ref_matrix @ reference_points[i]
        projected_errors = []
        for image, origin, marks in observations["capture"]:
            if marks[i] is not None:
                p = capture[image][2] @ np.append(np.linalg.solve(world_matrix, reference_position - world_offset), 1)
                projected_errors.append(float(np.linalg.norm(p[:2] / p[2] - 2 * (np.array(marks[i]) - origin))))
        landmarks.append({"name": name, "position": position.tolist(), "referencePosition": reference_position.tolist(),
                          "errorMeters": float(np.linalg.norm(position - reference_position)), "holdout": i in holdouts,
                          "captureReprojectionPx": capture_errors[i], "referenceReprojectionPx": reference_errors[i],
                          "transferredReprojectionPx": projected_errors})
    poses = [{"image": name, "position": (world_offset - world_matrix @ r.T @ t).tolist(),
              "forward": (world_rotation @ mirror @ r[2]).tolist(),
              "up": (-world_rotation @ mirror @ r[1]).tolist()} for name, (r, t, _) in sorted(capture.items())]
    result = {"splatPosition": world_offset.tolist(), "splatRotation": Rotation.from_matrix(world_rotation).as_quat().tolist(),
              "splatScale": world_scale, "landmarks": landmarks, "poses": poses, "ground": ground_report,
              "edges": edges}
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(f"Scale {world_scale:.4f} meters per unit")
    print("Holdout residuals (m):", [round(landmarks[i]["errorMeters"], 3) for i in holdouts])
    print("Capture camera centers:", poses[0]["position"], poses[len(poses)//2]["position"], poses[-1]["position"])


if __name__ == "__main__":
    main()
