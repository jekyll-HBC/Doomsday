"""Draw measured Unity routes on the local SketchUp coordinate plan."""

import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont


LABELS = {
    "n-baseline": "N 座连廊与斑马线", "n-to-b": "N 座至 B 座", "n-outer-extension": "N 座外路延伸",
    "n-to-rocket": "N 座至火箭广场外侧", "n-to-tis": "N 座至 TIS 外路",
    "n-to-field-i": "N 座至 I 座运动场外围", "n-to-dorm-l": "N 座至 L 座宿舍外路",
    "n-to-jr": "N 座至 J/R 室外通道", "rocket-to-outdoor-court-approach": "火箭广场至室外球场外路",
}
PASS = ["#51e5bf", "#65baff", "#fdde79", "#c1f28a", "#f9a6df"]
BLOCKED = "#ff996d"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--workflow", type=Path, default=Path(__file__).resolve().parent)
    args = parser.parse_args()
    root = args.workflow
    report = json.loads((root / "Verification/unity-route-report.json").read_text(encoding="utf-8"))
    plan = Image.open(root / "Routes/obj-plan.png").convert("RGB")
    original_width, original_height = plan.size
    if original_width > 1120:
        plan.thumbnail((1120, 1800))
    width, height = plan.size
    with np.load(root / "Routes/obj-plan.npz") as grid:
        left, _, _, top = grid["bounds"].tolist()
        ppm = float(grid["ppm"])
    xscale, yscale = width / original_width, height / original_height
    side = 405
    canvas = Image.new("RGB", (width + side, height + 74), "#18242e")
    canvas.paste(plan, (0, 74))
    draw = ImageDraw.Draw(canvas)
    fontfile = Path("C:/Windows/Fonts/msyh.ttc")
    title = ImageFont.truetype(fontfile, 29)
    label = ImageFont.truetype(fontfile, 20)
    small = ImageFont.truetype(fontfile, 16)
    draw.text((22, 12), "澳科大 Unity 步行验收", font=title, fill="white")
    draw.text((22, 50), "SketchUp 米制平面 · 已实走线路与阻断位置", font=small, fill="#c0d4e4")

    def screen(world):
        return round((world["x"] - left) * ppm * xscale), 74 + round((top - world["z"]) * ppm * yscale)

    def mark(world, text, color):
        x, y = screen(world)
        if 8 <= x < width - 8 and 82 <= y < height + 66:
            draw.ellipse((x - 9, y - 9, x + 9, y + 9), fill=color, outline="#17242e", width=2)
            draw.text((x, y), text, font=small, fill="#142831", anchor="mm")

    for i, route in enumerate(report["routes"]):
        color = PASS[i % len(PASS)] if route["passed"] else BLOCKED
        y = 94 + i * 77
        status = "通过" if route["passed"] else "待修 / 待核"
        region = LABELS.get(route["id"], route["label"])
        draw.text((width + 22, y), f"{i + 1}  {region}", font=label, fill=color)
        samples = route["groundSamples"]
        draw.text((width + 22, y + 30), f"{status}   实走 {route['traveledMeters']:.1f} m   贴地 {route['groundedSamples']}/{samples}",
                  font=small, fill="white")
        path = route["path"]
        if route["passed"] and len(path) > 1:
            draw.line([screen(point) for point in path], fill="#142833", width=7, joint="curve")
            draw.line([screen(point) for point in path], fill=color, width=3, joint="curve")
        mark(route["reached"], str(i + 1), color)
    if report["routes"]:
        mark(report["routes"][0]["start"], "起", "#ffffff")
    canvas.save(root / "Verification/campus-route-results.png", optimize=True)


if __name__ == "__main__":
    main()
