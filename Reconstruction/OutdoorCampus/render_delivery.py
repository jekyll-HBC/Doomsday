"""Render the campus coverage, compare imports and export the region audit tables."""

from collections import Counter
import csv
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFont

HERE = Path(__file__).resolve().parent
INK = "#eff4f9"
MUTED = "#b4c3cf"
BACKGROUND = "#111c27"
GREEN = "#50e6b3"
AMBER = "#ffd27b"
GRAY = "#c4c8d4"
RED = "#f88780"
GAP_COLORS = {"待核": AMBER, "缺资料": GRAY, "实体": RED}
IMAGE_BOUNDS = (-300, 890, -600, 280)
FOCUS = (-265, 310, -520, 200)


def font(size):
    return ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", size)


def read_json(name):
    return json.loads((HERE / name).read_text(encoding="utf-8"))


def read_rows(name):
    with (HERE / name).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def write_rows(name, header, rows):
    with (HERE / name).open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(header)
        writer.writerows(rows)


def section(zone, trips):
    return [trip for trip in trips if trip["zone"] == zone]


def coords(p):
    return " / ".join(f"{p[k]:.2f}" for k in ("x", "y", "z"))


def compare_meshes():
    source = {item["FBX renderer"]: item for item in read_rows("source-fbx-nodes.csv")}
    unity = {item["FBX renderer"]: item for item in read_rows("unity-objects.csv")}
    records = []
    for name in sorted(source.keys() | unity.keys()):
        obj, scene = source.get(name, {}), unity.get(name, {})
        delta = None
        if not obj or not scene:
            state = "单侧缺少"
        elif scene["triangles"] == "0":
            state = "渲染节点无有效三角形"
        else:
            axes = [f"{part} {axis}" for part in ("min", "max") for axis in "XYZ"]
            delta = max(abs(float(obj[axis]) - float(scene[axis])) for axis in axes)
            state = "边界有差异，见异常原面表" if delta > 0.01 else "范围匹配"
        expected = obj.get("material", "")
        actual = scene.get("material slots", "")
        records.append([name, state, obj.get("source polygons", ""), scene.get("triangles", ""),
                        "" if delta is None else round(delta, 4), expected, actual,
                        scene.get("temporary material slots", ""), scene.get("texture paths", ""), scene.get("UV0", "")])
    write_rows("导入对照.csv", ["渲染节点", "范围状态", "OBJ 多边形", "Unity 三角形", "包围盒最大边差 m",
               "源材质", "Unity 材质", "临时材质", "原贴图路径", "UV0"], records)
    return Counter(record[1] for record in records)


def pixel(x, z, bounds=IMAGE_BOUNDS, ratio=2):
    return (round((x - bounds[0]) * ratio), round((bounds[3] - z) * ratio))


def coverage(report, inventory):
    trips = report["trips"]
    count = sum(row["passed"] for row in trips)
    im = Image.new("RGB", (1750, 1590), BACKGROUND)
    left, top = 37, 101
    x0, x1, z0, z1 = FOCUS
    a, b = pixel(x0, z1)
    c, d = pixel(x1, z0)
    view = Image.open(HERE / "unity-overview.png").crop((a, b, c, d))
    view = ImageEnhance.Brightness(view).enhance(0.66)
    im.paste(view, (left, top))
    draw = ImageDraw.Draw(im)

    def xy(x, z):
        u, v = pixel(x, z, FOCUS)
        return left + u, top + v

    def position(point):
        return xy(point["x"], point["z"])

    draw.text((left, 19), "澳科大 · 室外步行覆盖", font=font(36), fill=INK)
    draw.text((left, 65),
              f"Unity {report['unity']}     从 N 座单一起点连续运行     {count} / {len(trips)} 检查点到达并通过",
              font=font(19), fill=MUTED)
    for x in range(-250, 310, 50):
        u, _ = xy(x, 0)
        draw.line((u, top, u, top + (z1 - z0) * 2), fill="#59696c", width=1)
        draw.text((u + 4, top + 4), str(x), font=font(15), fill=INK, stroke_width=2, stroke_fill=BACKGROUND)
    for z in range(-500, 200, 50):
        _, v = xy(0, z)
        draw.line((left, v, left + (x1 - x0) * 2, v), fill="#59696c", width=1)
        draw.text((left + 4, v + 3), str(z), font=font(15), fill=INK, stroke_width=2, stroke_fill=BACKGROUND)

    # Trace the campus compound as seen in the source export. The legal boundary is not established.
    outline = [(-184, 184), (-153, 183), (-105, 170), (1, 112), (48, 67), (88, 29),
               (162, -51), (234, -132), (294, -207), (299, -251), (270, -283),
               (195, -326), (88, -389), (-6, -444), (-112, -506), (-150, -484),
               (-175, -435), (-213, -369), (-237, -311), (-235, -271), (-218, -226),
               (-195, -194), (-215, -153), (-230, -85), (-234, -13), (-230, 61), (-207, 139), (-184, 184)]
    draw.line([xy(*p) for p in outline], fill="#c9bfb5", width=2, joint="curve")

    for row in trips:
        track = [position(point) for point in row["actual"]]
        if len(track) > 1:
            draw.line(track, fill="#112c30", width=6, joint="curve")
            draw.line(track, fill=GREEN if row["passed"] else AMBER, width=3, joint="curve")
    for row in trips:
        u, v = position(row["goal"] if row["passed"] else row["requested"])
        if row["passed"]:
            draw.ellipse((u - 4, v - 4, u + 4, v + 4), fill=GREEN, outline=BACKGROUND, width=1)
        else:
            draw.polygon(((u, v - 7), (u + 7, v), (u, v + 7), (u - 7, v)), fill=RED, outline=BACKGROUND)

    for fid, x, z, _ in inventory["footprints"]:
        u, v = xy(x, z)
        draw.rounded_rectangle((u - 13, v - 11, u + 13, v + 11), radius=5, fill="#152936", outline="#9eb4c1")
        draw.text((u, v - 1), fid, font=font(13), fill=INK, anchor="mm")
    for fid, x, z, status, _ in inventory["gaps"]:
        u, v = xy(x, z)
        color = GAP_COLORS[status]
        draw.rounded_rectangle((u - 15, v - 10, u + 17, v + 10), radius=4, fill=BACKGROUND, outline=color)
        draw.text((u + 1, v - 1), fid, font=font(12), fill=color, anchor="mm")
    u, v = position(report["spawn"])
    draw.ellipse((u - 8, v - 8, u + 8, v + 8), outline="#f4ffff", fill="#3eace1", width=2)
    draw.text((u - 12, v + 12), "出生点", font=font(17), fill=INK, stroke_width=2, stroke_fill=BACKGROUND, anchor="ra")
    u, v = xy(202, 142)
    draw.line((u, v, u + 100, v), fill=INK, width=2)
    draw.text((u, v - 24), "50 m", font=font(16), fill=INK)
    draw.text((u, v + 17), "北 ≈ +X →", font=font(16), fill=INK)

    side = 1215
    draw.text((side, 111), "步行区检查", font=font(26), fill=INK)
    for index, (zone, label, _) in enumerate(inventory["zones"]):
        values = section(zone, trips)
        passed = sum(trip["passed"] for trip in values)
        yy = 160 + index * 35
        draw.text((side, yy), label, font=font(19), fill=INK)
        draw.text((1700, yy), f"{passed:02} / {len(values):02}", font=font(18),
                  fill=GREEN if passed == len(values) else AMBER, anchor="ra")
    yy = 648
    draw.line((side, yy, 1700, yy), fill="#405365")
    for i, (color, label) in enumerate([
        (GREEN, "CharacterController 实际轨迹"),
        (AMBER, "现场入口或连接待核"),
        (GRAY, "缺测量或现况资料"),
        (RED, "模型实体阻隔或候选连接未通过"),
        ("#c9bfb5", "源模型校园组团视觉外缘"),
    ]):
        y = yy + 29 + i * 31
        draw.line((side, y + 10, side + 25, y + 10), fill=color, width=4)
        draw.text((side + 39, y), label, font=font(17), fill=MUTED)
    yy = 854
    draw.text((side, yy), "需要复核的位置", font=font(24), fill=INK)
    for index, (fid, _, _, status, label) in enumerate(inventory["gaps"]):
        yy = 901 + index * 32
        draw.text((side, yy), fid, font=font(15), fill=GAP_COLORS[status])
        draw.text((side + 43, yy), label, font=font(16), fill=MUTED)
    draw.text((side, 1322), "楼组编号、坐标和逐点结果见验收表", font=font(17), fill=MUTED)
    draw.text((side, 1360), f"累计持续移动 {report['traveledMeters']:,.1f} m（含往返）", font=font(18), fill=INK)
    draw.text((left, 1551), "X／Z（米）    轨迹代表本次走过的线；路线以外及绿色线附近门槛仍须按现场开放状态核验。", font=font(17), fill=MUTED)
    im.save(HERE / "全校步行覆盖.png")


def comparison():
    image = Image.new("RGB", (1640, 704), BACKGROUND)
    draw = ImageDraw.Draw(image)
    draw.text((24, 15), "完整源模型与 Unity 俯视对照", font=font(32), fill=INK)
    draw.text((24, 57), "同坐标、同尺度。右侧大片灰面是完整源模型的场地外背景平面。", font=font(18), fill=MUTED)
    for i, (asset, title) in enumerate((("source-overview.png", "SketchUp OBJ 原面 / 材质底色"),
                                       ("unity-overview.png", "Unity 场景 / 原始贴图"))):
        x = 24 + 809 * i
        image.paste(Image.open(HERE / asset).resize((783, 579), Image.Resampling.LANCZOS), (x, 86))
        draw.rectangle((x, 86, x + 783, 665), outline="#566575")
        draw.text((x + 9, 672), title, font=font(17), fill=INK)
    image.save(HERE / "源模型与Unity俯视对照.png")


def eye_level(trips):
    picks = ["unity-spawn.png", "n-corridor", "rocket", "courts-approach", "court-side-fence",
             "g-road-side", "hospital-south", "jr-link", "jr-ramp-approach", "stadium-stand",
             "south-courts", "tis-road", "dorm-l", "o-entry", "b-road", "outer-adrive"]
    image = Image.new("RGB", (1328, 891), BACKGROUND)
    draw = ImageDraw.Draw(image)
    draw.text((20, 14), "分区眼高抽查 · 最终 Unity 场景", font=font(28), fill=INK)
    labels = {t["id"]: t["label"] for t in trips}
    for i, key in enumerate(picks):
        x, y = (i % 4) * 326 + 20, (i // 4) * 205 + 58
        asset = key if key.endswith(".png") else "check-" + key + ".jpg"
        image.paste(Image.open(HERE / asset).resize((312, 176), Image.Resampling.LANCZOS), (x, y))
        draw.text((x + 1, y + 179), labels.get(key, "N 座出生点"), font=font(15), fill=MUTED)
    image.save(HERE / "分区眼高抽查.jpg", quality=91)


def main():
    report = read_json("continuous-walk.json")
    inventory = read_json("regions.json")
    trips = report["trips"]
    write_rows("逐点验收.csv", ["区域", "检查点", "项目", "结果", "现场机位线索", "开始 X/Y/Z",
               "目标 X/Y/Z", "实到 X/Y/Z", "实走 m", "落脚帧", "贴地帧", "无地面支撑帧", "偏心支撑帧", "问题"],
               ([t["zone"], t["id"], t["label"], "走通" if t["passed"] else "待核", "有" if t["fieldEvidence"] else "缺",
                 coords(t["from"]), coords(t["requested"]), coords(t["reached"]), round(t["traveledMeters"], 2),
                 t["samples"], t["groundedSamples"], t["unsupportedSamples"], t["offCenterSupportSamples"],
                 t["issue"]] for t in trips))
    write_rows("分区验收.csv", ["区域", "名称", "检查点", "走通", "本轮未通过", "楼组与待核"],
               ([zone, label, len(group), sum(t["passed"] for t in group),
                 "、".join(t["label"] for t in group if not t["passed"]), note]
                for zone, label, note in inventory["zones"] for group in [section(zone, trips)]))
    write_rows("楼组与位置.csv", ["图号", "Unity X m", "Unity Z m", "建筑物或源模型组"], inventory["footprints"])
    write_rows("现场待核与不可通行.csv", ["图号", "Unity X m", "Unity Z m", "状态", "位置和原因"], inventory["gaps"])
    print(compare_meshes())
    coverage(report, inventory)
    comparison()
    eye_level(trips)
    print(f"{sum(t['passed'] for t in trips)}/{len(trips)}; {report['traveledMeters']:.2f} m; {report['movieFrames']} frames.")


if __name__ == "__main__":
    main()
