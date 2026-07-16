#!/usr/bin/env python3
"""Run MediaPipe Pose on captured videos and export per-camera CSVs.

Input  : {input_root}/CapturedFrames_{x}_{y}_{z}/video.mp4
Output : {output_root}/Y={y}/CapturedFrames_{x}_{y}_{z}.csv
         columns: frame_id,landmark,x,y,z,visibility

Usage:
    pip install mediapipe opencv-python
    python Tools/VideoToCsv.py --input-root Output \
        --output-root 02_mediapipe_processed/mediapipe_processed_csv
"""

import argparse
import csv
import sys
from pathlib import Path

import cv2
import mediapipe as mp

LANDMARK_NAMES = [lm.name for lm in mp.solutions.pose.PoseLandmark]


def parse_folder_name(folder: Path):
    """CapturedFrames_{x}_{y}_{z} -> (x, y, z) as strings, or None."""
    parts = folder.name.split("_")
    if len(parts) != 4 or parts[0] != "CapturedFrames":
        return None
    return parts[1], parts[2], parts[3]


def process_video(video_path: Path, csv_path: Path, model_complexity: int) -> int:
    cap = cv2.VideoCapture(str(video_path))
    if not cap.isOpened():
        print(f"  ERROR: cannot open {video_path}", file=sys.stderr)
        return 0

    csv_path.parent.mkdir(parents=True, exist_ok=True)
    frames_written = 0

    with mp.solutions.pose.Pose(
        static_image_mode=False,
        model_complexity=model_complexity,
        min_detection_confidence=0.5,
        min_tracking_confidence=0.5,
    ) as pose, open(csv_path, "w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f)
        writer.writerow(["frame_id", "landmark", "x", "y", "z", "visibility"])

        frame_id = 0
        while True:
            ok, frame = cap.read()
            if not ok:
                break

            result = pose.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
            if result.pose_landmarks:
                for name, lm in zip(LANDMARK_NAMES, result.pose_landmarks.landmark):
                    writer.writerow([
                        frame_id, name,
                        f"{lm.x:.6f}", f"{lm.y:.6f}", f"{lm.z:.6f}",
                        f"{lm.visibility:.6f}",
                    ])
                frames_written += 1
            frame_id += 1

    cap.release()
    return frames_written


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input-root", required=True,
                        help="Folder containing CapturedFrames_{x}_{y}_{z}/video.mp4")
    parser.add_argument("--output-root", required=True,
                        help="Destination root for Y={y}/CapturedFrames_{x}_{y}_{z}.csv")
    parser.add_argument("--video-name", default="video.mp4")
    parser.add_argument("--model-complexity", type=int, default=1, choices=[0, 1, 2])
    args = parser.parse_args()

    input_root = Path(args.input_root)
    output_root = Path(args.output_root)

    folders = sorted(p for p in input_root.iterdir()
                     if p.is_dir() and parse_folder_name(p))
    if not folders:
        print(f"No CapturedFrames_* folders found under {input_root}", file=sys.stderr)
        sys.exit(1)

    for i, folder in enumerate(folders, 1):
        video_path = folder / args.video_name
        if not video_path.exists():
            print(f"[{i}/{len(folders)}] SKIP (no video): {folder.name}")
            continue

        _, y, _ = parse_folder_name(folder)
        csv_path = output_root / f"Y={y}" / f"{folder.name}.csv"

        n = process_video(video_path, csv_path, args.model_complexity)
        print(f"[{i}/{len(folders)}] {folder.name}: {n} frames -> {csv_path}")


if __name__ == "__main__":
    main()
