"""Recover approximate source timecodes for an existing folder of video frames."""

import argparse
import csv
import itertools
from pathlib import Path
import subprocess

import cv2
import imageio_ffmpeg
import numpy as np


def match_times(video, images, start, end, pattern):
    width, height, fps = 128, 72, 10
    command = [imageio_ffmpeg.get_ffmpeg_exe(), "-hide_banner", "-loglevel", "error",
               "-threads", "3", "-ss", str(start), "-t", str(end - start), "-i", str(video),
               "-map", "0:v:0", "-an", "-filter_threads", "2", "-vf", f"fps={fps},scale={width}:{height},format=gray",
               "-f", "rawvideo", "-pix_fmt", "gray", "-"]
    data = subprocess.run(command, check=True, capture_output=True).stdout
    thumbnails = np.frombuffer(data, np.uint8).reshape(-1, width * height).astype(np.float32)
    thumbnails -= thumbnails.mean(axis=1, keepdims=True)
    thumbnails /= np.maximum(thumbnails.std(axis=1, keepdims=True), 1)
    paths = sorted(images.glob(pattern))
    descriptors = []
    for path in paths:
        frame = cv2.imdecode(np.fromfile(path, np.uint8), cv2.IMREAD_GRAYSCALE)
        values = cv2.resize(frame, (width, height), interpolation=cv2.INTER_AREA).astype(np.float32).ravel()
        values -= values.mean()
        values /= max(values.std(), 1)
        descriptors.append(values)
    if len(paths) < 5:
        raise ValueError("Provide at least five ordered frames to recover a time mapping.")
    scores = np.array(descriptors) @ thumbnails.T / (width * height)
    peaks = scores.argmax(axis=1)
    trusted = np.flatnonzero(scores.max(axis=1) >= 0.93)
    slopes = [(peaks[j] - peaks[i]) / (j - i)
              for i, j in itertools.combinations(trusted, 2) if j - i >= len(paths) // 4]
    if len(slopes) < 4 or np.median(slopes) <= 0:
        raise ValueError("Frame appearance does not support an ordered sample interval.")
    step = np.median(slopes)
    zero = np.median(peaks[trusted] - trusted * step)
    rows = []
    for i, path in enumerate(paths):
        expected = zero + i * step
        radius = max(1.0, step * 0.45)
        first = max(0, int(np.ceil(expected - radius)))
        last = min(scores.shape[1], int(np.floor(expected + radius)) + 1)
        if first >= last:
            raise ValueError(f"Frame {path.name} falls outside the preview video interval.")
        index = first + scores[i, first:last].argmax()
        status = "matched" if scores[i, index] >= 0.90 else "estimate_low_score"
        rows.append((path.name, video.name, f"{start + index / fps:.1f}", f"{scores[i, index]:.5f}", status))
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("video", type=Path)
    parser.add_argument("images", type=Path)
    parser.add_argument("start", type=float)
    parser.add_argument("end", type=float)
    parser.add_argument("output", type=Path)
    parser.add_argument("--pattern", default="*.jpg")
    args = parser.parse_args()
    rows = match_times(args.video, args.images, args.start, args.end, args.pattern)
    if not rows:
        raise ValueError("No JPG frames were found.")
    with args.output.open("w", newline="", encoding="utf-8") as stream:
        output = csv.writer(stream)
        output.writerow(("frame", "video", "approximate_source_seconds", "normalized_match", "status"))
        output.writerows(rows)
    low = sum(row[4] != "matched" for row in rows)
    print(f"{len(rows)} frames: {rows[0][2]} to {rows[-1][2]} seconds, {low} low-score estimates.")


if __name__ == "__main__":
    main()
