# Draws smart-sidebar.ico: the bar with one bubble out, on white. python setup/icon.py
from pathlib import Path
from PIL import Image, ImageDraw

S = 1024
def art(thick):
    """thick = strip width out of 64, wider at small sizes so it stays readable."""
    k = S / 64
    black = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(black)
    x = 64 - thick                      # the strip's left side
    top, bottom, r = 7, 57, 7          # strip
    b0, b1, left = 23, 41, 14           # bubble
    d.rectangle([x * k, top * k, S, bottom * k], fill=255)
    d.rounded_rectangle([left * k, b0 * k, (x + 12) * k, b1 * k], radius=8 * k, fill=255)
    def fillet(cx, cy, quarter):        # black square with a round bite, where black meets an edge
        x0, y0 = (cx if quarter[0] > 0 else cx - r), (cy if quarter[1] > 0 else cy - r)
        tile = Image.new("L", (S, S), 0); t = ImageDraw.Draw(tile)
        t.rectangle([x0 * k, y0 * k, (x0 + r) * k, (y0 + r) * k], fill=255)
        mx, my = cx + quarter[0] * r, cy + quarter[1] * r
        t.ellipse([(mx - r) * k, (my - r) * k, (mx + r) * k, (my + r) * k], fill=0)
        black.paste(255, mask=tile)
    fillet(x, b0, (-1, -1)); fillet(x, b1, (-1, 1))
    fillet(64, top, (-1, -1)); fillet(64, bottom, (-1, 1))
    # round the strip's own outer corners
    for y, way in ((top, 1), (bottom, -1)):
        bite = Image.new("L", (S, S), 0); t = ImageDraw.Draw(bite)
        y0 = y if way > 0 else y - r
        t.rectangle([x * k - 1, y0 * k - 1, (x + r) * k, (y0 + r) * k + 1], fill=255)
        my = y + way * r
        t.ellipse([x * k, (my - r) * k, (x + 2 * r) * k, (my + r) * k], fill=0)
        black.paste(0, mask=bite)
    tile = Image.new("L", (S, S), 0)
    ImageDraw.Draw(tile).rounded_rectangle([0, 0, S - 1, S - 1], radius=14 * k, fill=255)
    picture = Image.new("RGBA", (S, S), (255, 255, 255, 255))
    picture.paste((0, 0, 0, 255), mask=black)
    picture.putalpha(tile)
    return picture

sizes = [256, 64, 48, 40, 32, 24, 20, 16]
images = [art(18 if s > 32 else 20).resize((s, s), Image.LANCZOS) for s in sizes]
out = Path(__file__).parent / "smart-sidebar.ico"
images[0].save(out, sizes=[(s, s) for s in sizes], append_images=images[1:])
