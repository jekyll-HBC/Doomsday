"""Generate two style simulations from existing eye-level screenshots.

A = 写实灰败 (graded photoreal).  B = 漫画末日 (cel-shaded + ink outline).
Pure image processing; this is a look reference, not a Unity render.
"""
import os
import numpy as np
from PIL import Image, ImageFilter, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
SRC = [
    os.path.join(ROOT, "Reconstruction", "OutdoorCampus", "check-rocket.jpg"),
    os.path.join(ROOT, "Reconstruction", "OutdoorCampus", "check-dorm-entry.jpg"),
]
OUT = HERE


def load(path):
    return np.asarray(Image.open(path).convert("RGB")).astype(np.float32) / 255.0


def save(arr, path, quality=92):
    Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8)).save(path, quality=quality)


def lum_of(img):
    return img @ np.array([0.299, 0.587, 0.114], dtype=np.float32)


def vignette(shape, strength=0.45, power=2.2):
    h, w = shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    cy, cx = (h - 1) / 2.0, (w - 1) / 2.0
    r = np.sqrt(((yy - cy) / cy) ** 2 + ((xx - cx) / cx) ** 2) / np.sqrt(2)
    return (1.0 - strength * np.clip(r, 0, 1) ** power)[..., None]


def grain(shape, amount=0.022, seed=7):
    rng = np.random.default_rng(seed)
    return rng.normal(0.0, amount, size=shape[:2])[..., None]


# ---------------------------------------------------------------- style A
def style_photoreal(img):
    lum = lum_of(img)[..., None]
    # 1. desaturate toward luminance
    out = lum * 0.55 + img * 0.45
    # 2. contrast
    out = (out - 0.5) * 1.38 + 0.46
    # 3. split tone: cool shadows, warm highlights
    shadow = np.array([0.05, 0.08, 0.14], dtype=np.float32)
    high = np.array([0.16, 0.10, 0.03], dtype=np.float32)
    out = out + (1.0 - lum) ** 2 * shadow * 0.85 + lum ** 2 * high * 0.55
    # 4. haze band at the horizon
    h = out.shape[0]
    yy = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None, None]
    fog_w = np.clip(0.34 - np.abs(yy - 0.44) * 1.0, 0.0, 0.20)
    fog = np.array([0.70, 0.72, 0.74], dtype=np.float32)
    out = out * (1.0 - fog_w) + fog * fog_w
    # 5. bloom on bright areas
    bright = np.clip(out - 0.72, 0.0, None)
    b = Image.fromarray((bright * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(22))
    out = out + np.asarray(b).astype(np.float32) / 255.0 * 1.1
    # 6. finishing
    out = out * vignette(out.shape, 0.52) + grain(out.shape, 0.018)
    return out


# ---------------------------------------------------------------- style B
PALETTE = np.array([
    [0.11, 0.13, 0.16],   # 0 近黑蓝
    [0.22, 0.24, 0.27],   # 1 深灰
    [0.38, 0.40, 0.42],   # 2 中灰
    [0.56, 0.57, 0.57],   # 3 浅灰
    [0.74, 0.75, 0.74],   # 4 亮灰
    [0.90, 0.91, 0.90],   # 5 近白
], dtype=np.float32)
LEVELS = np.array([0.22, 0.36, 0.50, 0.64, 0.78], dtype=np.float32)


def style_comic(img):
    lum = lum_of(img)
    # --- ink edges: gradient magnitude on a lightly blurred luminance
    g = Image.fromarray((lum * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))
    gs = np.asarray(g).astype(np.float32) / 255.0
    gx = np.zeros_like(gs)
    gy = np.zeros_like(gs)
    gx[:, 1:-1] = gs[:, 2:] - gs[:, :-2]
    gy[1:-1, :] = gs[2:, :] - gs[:-2, :]
    mag = np.hypot(gx, gy)
    thr = max(np.percentile(mag, 96.5), 0.035)
    edges = (mag > thr).astype(np.uint8) * 255
    edges = np.asarray(Image.fromarray(edges).filter(ImageFilter.MaxFilter(3))) > 127
    # --- flat colour bands
    idx = np.digitize(lum, LEVELS)
    flat = PALETTE[idx]
    # keep a trace of the original hue so green buildings stay green-ish
    chroma = img - lum[..., None]
    scale = np.abs(chroma).max() + 1e-6
    out = flat + 0.26 * (chroma / scale)
    # --- ink on top
    out[edges] = np.array([0.05, 0.05, 0.06], dtype=np.float32)
    # --- finishing
    out = out * vignette(out.shape, 0.26, 2.0) + grain(out.shape, 0.009, seed=11)
    return out


# ---------------------------------------------------------------- compose
def font(size):
    for p in (r"C:\Windows\Fonts\msyh.ttc", r"C:\Windows\Fonts\simhei.ttf"):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, size)
            except OSError:
                pass
    return ImageFont.load_default()


def panel(arr, title, sub):
    im = Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))
    bar = 54
    out = Image.new("RGB", (im.width, im.height + bar), (18, 18, 20))
    out.paste(im, (0, bar))
    d = ImageDraw.Draw(out)
    d.text((14, 9), title, font=font(22), fill=(240, 240, 240))
    f2 = font(15)
    d.text((14, 34), sub, font=f2, fill=(150, 150, 155))
    return out


def main():
    for src in SRC:
        name = os.path.splitext(os.path.basename(src))[0]
        img = load(src)
        a = style_photoreal(img)
        b = style_comic(img)
        save(a, os.path.join(OUT, f"{name}-A-写实灰败.jpg"))
        save(b, os.path.join(OUT, f"{name}-B-漫画末日.jpg"))
        tiles = [
            panel(img, "原图（现在 Unity 里的样子）", "SketchUp 底模 + 原始贴图，干净、扁平、像建筑模型"),
            panel(a, "A · 写实灰败", "低饱和、冷暗部暖亮部、地平线薄雾、暗角颗粒"),
            panel(b, "B · 漫画末日", "赛璐璐分色 + 墨线描边 + 有限色板（Telltale《行尸走肉》风）"),
        ]
        w = sum(t.width for t in tiles) + 16 * 2
        h = max(t.height for t in tiles)
        sheet = Image.new("RGB", (w, h), (10, 10, 12))
        x = 0
        for t in tiles:
            sheet.paste(t, (x, 0))
            x += t.width + 16
        sheet.save(os.path.join(OUT, f"对比-{name}.jpg"), quality=92)
        print("wrote", name)


if __name__ == "__main__":
    main()
