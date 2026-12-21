# Draws smart-sidebar.ico: a dark tile with a screen showing the banner's wallpaper, the bar on its right edge
# with a green pill. python setup/icon.py
from pathlib import Path
from PIL import Image, ImageDraw

here = Path(__file__).parent
S, U = 1024, 1024 / 512                 # drawn at 1024, laid out in 512ths

def bezier(p0, p1, p2, p3, n=40):
    return [tuple((1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * b + 3 * (1 - t) * t * t * c + t ** 3 * d for a, b, c, d in zip(p0, p1, p2, p3))
            for t in (i / n for i in range(n + 1))]

def art(small):
    """small: a bigger screen and a thicker bar, no pill, so it still reads at 16 to 32 px."""
    x, w = (40, 432) if small else (60, 392)
    top, bottom, thick, r = (164, 348, 92, 46) if small else (180, 332, 58, 40)
    tile = Image.new("L", (S, S), 0)
    ImageDraw.Draw(tile).rounded_rectangle([0, 0, S - 1, S - 1], radius=108 * U, fill=255)
    shade = Image.linear_gradient("L").resize((S, S))   # top to bottom
    dark = Image.merge("RGB", [shade.point(lambda v, a=a, b=b: round(a + (b - a) * v / 255)) for a, b in ((0x2c, 0x0b), (0x2f, 0x0c), (0x37, 0x0f))])
    picture = dark.convert("RGBA")
    screen = Image.new("L", (S, S), 0)
    ImageDraw.Draw(screen).rounded_rectangle([x * U, x * U, (x + w) * U, (x + w) * U], radius=60 * U, fill=255)
    wall = Image.open(here / "icon-wallpaper.jpg").convert("RGBA").resize((round(w * U),) * 2, Image.LANCZOS)
    layer = Image.new("RGBA", (S, S)); layer.paste(wall, (round(x * U), round(x * U)))
    picture.paste(layer, mask=screen)
    e = x + w                                                # the bar sits on the screen's right edge
    outline = bezier((e, top - r), (e, top - r * .42), (e - thick, top - r * .55), (e - thick, top)) + \
              bezier((e - thick, bottom), (e - thick, bottom + r * .55), (e, bottom + r * .42), (e, bottom + r))
    bar = Image.new("L", (S, S), 0)
    ImageDraw.Draw(bar).polygon([(px * U, py * U) for px, py in outline], fill=255)
    bar = Image.composite(bar, Image.new("L", (S, S), 0), screen)
    picture.paste((0, 0, 0, 255), mask=bar)
    if not small:
        ImageDraw.Draw(picture).rounded_rectangle([(e - 28 - 8) * U, 212 * U, (e - 28 + 8) * U, 300 * U], radius=8 * U, fill=(0x3f, 0xe0, 0x8a, 255))
    picture.putalpha(tile)
    return picture

if __name__ == "__main__":
    sizes = [256, 64, 48, 40, 32, 24, 20, 16]
    big, small = art(False), art(True)
    images = [(big if s >= 40 else small).resize((s, s), Image.LANCZOS) for s in sizes]
    images[0].save(here / "smart-sidebar.ico", sizes=[(s, s) for s in sizes], append_images=images[1:])
