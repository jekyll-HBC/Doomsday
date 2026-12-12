"""Transfer the N corridor alignment to the joint sparse model and exterior run."""

import argparse
import csv
import json
from pathlib import Path

import numpy as np
from scipy.optimize import least_squares
from scipy.spatial.transform import Rotation


MIRROR = np.diag([1, -1, 1])


def read_times(path):
    with path.open(newline="", encoding="utf-8-sig") as stream:
        return {row["frame"]: float(row["approximate_source_seconds"]) for row in csv.DictReader(stream)}


def read_poses(path):
    poses = {}
    with path.open(encoding="utf-8") as stream:
        for line in stream:
            if line.startswith("#") or not line.strip():
                continue
            fields = line.split(maxsplit=9)
            next(stream)
            rotation = Rotation.from_quat(np.roll(np.array(fields[1:5], float), -1)).as_matrix()
            translation = np.array(fields[5:8], float)
            poses[fields[9].strip()] = (-MIRROR @ rotation.T @ translation,
                                        MIRROR @ rotation[2], -MIRROR @ rotation[1])
    return poses


def fit_transform(source, target, frames, interval):
    source, target = np.array(source), np.array(target)
    fit = np.arange(len(source)) % interval != 0
    train_source, train_target = source[fit], target[fit]
    rotation, _ = Rotation.align_vectors(train_target[:, 1:].reshape(-1, 3),
                                         train_source[:, 1:].reshape(-1, 3))
    positions = rotation.apply(train_source[:, 0])
    targets = train_target[:, 0]
    centered_positions = positions - positions.mean(axis=0)
    scale = np.sum(centered_positions * (targets - targets.mean(axis=0))) / np.sum(centered_positions ** 2)
    offset = targets.mean(axis=0) - scale * positions.mean(axis=0)

    def residual(parameters):
        r = Rotation.from_rotvec(parameters[:3])
        position = np.exp(parameters[-1]) * r.apply(train_source[:, 0]) + parameters[3:6]
        directions = r.apply(train_source[:, 1:].reshape(-1, 3)).reshape(-1, 2, 3)
        return np.r_[(position - targets).ravel(), (directions - train_target[:, 1:]).ravel() * 3]

    start = np.r_[rotation.as_rotvec(), offset, np.log(scale)]
    parameters = least_squares(residual, start, loss="soft_l1", f_scale=0.2).x
    rotation = Rotation.from_rotvec(parameters[:3])
    offset, scale = parameters[3:6], np.exp(parameters[-1])
    distances = np.linalg.norm(offset + scale * rotation.apply(source[:, 0]) - target[:, 0], axis=1)
    dots = np.einsum("ij,ij->i", rotation.apply(source[:, 1]), target[:, 1])
    angles = np.rad2deg(np.arccos(np.clip(dots, -1, 1)))

    def report(mask):
        return {"count": int(mask.sum()), "median_distance": float(np.median(distances[mask])),
                "max_distance": float(np.max(distances[mask])), "max_direction_degrees": float(np.max(angles[mask]))}

    return {"splatPosition": offset.tolist(), "splatRotation": rotation.as_quat().tolist(), "splatScale": scale,
            "fit": report(fit), "holdout": report(~fit),
            "matchedFrames": [dict(frame, holdout=not used) for frame, used in zip(frames, fit)]}


def apply(transform, pose):
    position, forward, up = pose
    rotation = Rotation.from_quat(transform["splatRotation"])
    return (transform["splatScale"] * rotation.apply(position) + transform["splatPosition"],
            rotation.apply(forward), rotation.apply(up))


def save(run, transform, poses):
    transformed = []
    for name, pose in sorted(poses.items()):
        position, forward, up = apply(transform, pose)
        transformed.append({"image": name, "position": position.tolist(),
                            "forward": forward.tolist(), "up": up.tolist()})
    transform["poses"] = transformed
    (run / "alignment-provisional.json").write_text(json.dumps(transform, indent=2) + "\n", encoding="utf-8")
    print(run.name, transform["holdout"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--runs", type=Path, default=Path(__file__).parent / "Runs")
    args = parser.parse_args()
    corridor = args.runs / "Dec11NCorridor"
    bridge = args.runs / "Dec11NSeamWide"
    exterior = args.runs / "Dec11NExterior"
    original = json.loads((corridor / "alignment-data.json").read_text())["poses"]
    times = read_times(corridor / "frame-times.csv")
    reference_times = [times[pose["image"]] for pose in original]
    reference = np.array([[pose["position"], pose["forward"], pose["up"]] for pose in original])
    joint_poses = read_poses(bridge / "CameraText-0" / "images.txt")
    frames, source, target = [], [], []
    for name, seconds in read_times(bridge / "frame-times-0001-refined.csv").items():
        if reference_times[0] <= seconds <= reference_times[-1]:
            interpolated = np.array([[np.interp(seconds, reference_times, reference[:, row, col])
                                      for col in range(3)] for row in range(3)])
            interpolated[1:] /= np.linalg.norm(interpolated[1:], axis=1, keepdims=True)
            frames.append({"image": name, "approximate_source_seconds": seconds})
            source.append(joint_poses[name])
            target.append(interpolated)
    bridge_transform = fit_transform(source, target, frames, 4)
    save(bridge, bridge_transform, joint_poses)

    exterior_poses = read_poses(exterior / "Brush1800" / "CameraText" / "images.txt")
    common = [name.removeprefix("0002_") for name in sorted(joint_poses) if name.startswith("0002_")]
    exterior_transform = fit_transform([exterior_poses[name] for name in common],
                                       [apply(bridge_transform, joint_poses["0002_" + name]) for name in common],
                                       [{"image": name} for name in common], 5)
    save(exterior, exterior_transform, exterior_poses)


if __name__ == "__main__":
    main()
