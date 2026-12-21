"""把生成的动漫风格原图加工成输入法图标：
- assets/icon/source_zh.png（1536 透明底原图）→ 裁剪居中成 1024 的 icon_zh.png
- 灰度版 icon_en.png（英文模式用）
- 多尺寸 ICO：src/LocalIME.App/Assets/app.ico（中）/ app_en.ico（英）
- assets/icon/preview.png：预览对照图（浅色/深色背景 × 各尺寸）
用法：python tools/build_icons.py
"""
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "assets" / "icon" / "source_zh.png"
ICON_DIR = ROOT / "assets" / "icon"
ASSETS = ROOT / "src" / "LocalIME.App" / "Assets"
ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def normalize(im: Image.Image, out_size: int = 1024, margin: float = 0.02) -> Image.Image:
    """按 alpha 裁掉空白，四周留一点边距，再居中放到正方形画布并缩放到 out_size。"""
    im = im.convert("RGBA")
    alpha = im.split()[3]
    bbox = alpha.point(lambda a: 255 if a > 8 else 0).getbbox()
    if bbox:
        im = im.crop(bbox)
    side = int(max(im.width, im.height) * (1 + margin * 2))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(im, ((side - im.width) // 2, (side - im.height) // 2), im)
    return canvas.resize((out_size, out_size), Image.LANCZOS)


def to_gray(im: Image.Image, brightness: float = 0.86) -> Image.Image:
    """英文模式的灰色版：去饱和 + 稍微压暗。"""
    r, g, b, a = im.split()
    gray = Image.merge("RGB", (r, g, b)).convert("L")
    gray = gray.point(lambda v: int(min(255, v * brightness)))
    out = Image.merge("RGB", (gray, gray, gray))
    out.putalpha(a)
    return out


def make_preview(zh: Image.Image, en: Image.Image, path: Path) -> None:
    sizes = [128, 64, 48, 32, 24, 16]
    rows = [("light", (245, 247, 250, 255), zh), ("light", (245, 247, 250, 255), en),
            ("dark", (28, 30, 36, 255), zh), ("dark", (28, 30, 36, 255), en)]
    pad, gap = 16, 18
    w = pad * 2 + sum(sizes) + gap * (len(sizes) - 1)
    row_h = max(sizes) + pad * 2
    sheet = Image.new("RGBA", (w, row_h * len(rows)), (255, 255, 255, 255))
    for idx, (_, bg, img) in enumerate(rows):
        top = idx * row_h
        sheet.paste(Image.new("RGBA", (w, row_h), bg), (0, top))
        x = pad
        for s in sizes:
            small = img.resize((s, s), Image.LANCZOS)
            sheet.alpha_composite(small, (x, top + (row_h - s) // 2))
            x += s + gap
    sheet.convert("RGB").save(path)


def main() -> None:
    ICON_DIR.mkdir(parents=True, exist_ok=True)
    ASSETS.mkdir(parents=True, exist_ok=True)

    zh = normalize(Image.open(SRC))
    en = to_gray(zh)
    zh.save(ICON_DIR / "icon_zh.png")
    en.save(ICON_DIR / "icon_en.png")

    for img, name in ((zh, "app.ico"), (en, "app_en.ico")):
        img.save(ASSETS / name, format="ICO", sizes=[(s, s) for s in ICO_SIZES])

    make_preview(zh, en, ICON_DIR / "preview.png")
    print("生成完成：")
    for p in [ICON_DIR / "icon_zh.png", ICON_DIR / "icon_en.png", ICON_DIR / "preview.png",
              ASSETS / "app.ico", ASSETS / "app_en.ico"]:
        print(f"  {p.relative_to(ROOT)}  {p.stat().st_size:,} bytes")


if __name__ == "__main__":
    main()