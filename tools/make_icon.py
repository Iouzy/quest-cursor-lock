"""Regenerates assets/icon.ico (the exe icon) and assets/icon.png (README).
Same design the app draws at runtime for the tray icon (see MakeIcon in
src/QuestCursorLock.cs): a rounded square (the box) with a cursor inside.
Requires Pillow:  python tools/make_icon.py"""
from pathlib import Path
from PIL import Image, ImageDraw

BLUE = (30, 136, 229, 255)
# Arrow cursor on a 16x16 grid, tip at the top left.
ARROW = [(0, 0), (0, 12), (3, 9), (5.5, 14), (8, 13), (5.5, 8.5), (9.5, 8.5)]

def draw(size, ss=8):
    n = size * ss
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    pad = n * 0.04
    d.rounded_rectangle([pad, pad, n - pad, n - pad], radius=n * 0.22, fill=BLUE)
    # The box the cursor is kept in.
    inset = n * 0.17
    d.rounded_rectangle([inset, inset, n - inset, n - inset], radius=n * 0.08,
                        outline=(200, 228, 255, 255), width=max(1, round(n * 0.045)))
    scale = n * 0.50 / 16
    ox, oy = n * 0.35, n * 0.26
    pts = [(ox + x * scale, oy + y * scale) for x, y in ARROW]
    d.polygon(pts, fill=(255, 255, 255, 255))
    return img.resize((size, size), Image.LANCZOS)

root = Path(__file__).resolve().parent.parent / "assets"
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
big = draw(256)
big.save(root / "icon.ico", sizes=[(s, s) for s in sizes],
         append_images=[draw(s) for s in sizes if s != 256])
draw(128).save(root / "icon.png")
