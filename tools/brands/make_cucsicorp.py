"""Makes CucsiCorp's own logo from the one on the cover of its operating system's manual (external/sw86/doc/logo.jpg).

  python tools/brands/make_cucsicorp.py

Needs Pillow. The manuals carry the company's name with a product's beside a striped bar; here the product goes and the
bar runs on, with the same stripes, up to the tail of the "p". Writes assets/corporations/cucsicorp/logo.png, ink on nothing.
"""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
SCALE = 4                       # worked on at this size, saved at half of it
INK = (7, 20, 37)
TOP, BOTTOM, END = 465.6, 530.6, 800    # the bar, in the cover's pixels
SLANT = 0.985                   # the stripes lean this much, pixels across to one up
FIRST, PERIOD, WIDTH = 579.2, 18.75, 9.4    # the first stripe drawn here, at the height MIDDLE, and the ones after it
MIDDLE = 497

cover = Image.open(ROOT / "external/sw86/doc/logo.jpg").convert("L")
cover = cover.resize((cover.width * SCALE, cover.height * SCALE), Image.LANCZOS)
ink = cover.point(lambda v: max(0, min(255, round((150 - v) * 255 / 70))))
draw = ImageDraw.Draw(ink)


def lean(x0, x1, low=TOP, high=BOTTOM):
    """A slanted strip between two places taken at MIDDLE."""
    return [(x * SCALE, y * SCALE) for x, y in (
        (x0 + (MIDDLE - low) * SLANT, low), (x1 + (MIDDLE - low) * SLANT, low),
        (x1 - (high - MIDDLE) * SLANT, high), (x0 - (high - MIDDLE) * SLANT, high))]


# The product's name and the bar's old end (the "p" comes down beside them, from x 812)
draw.polygon(lean(FIRST - 4, 900, 452, 545), fill=0)
tail = cover.point(lambda v: max(0, min(255, round((150 - v) * 255 / 70)))).crop((808 * SCALE, 440 * SCALE, 860 * SCALE, 484 * SCALE))
bar = Image.new("L", ink.size, 0)
stripes = ImageDraw.Draw(bar)
at = FIRST
while at < END + 60:
    stripes.polygon(lean(at, at + WIDTH), fill=255)
    at += PERIOD
ImageDraw.Draw(bar).rectangle((END * SCALE, 0, bar.width, bar.height), fill=0)
ink.paste(255, (0, 0), bar)
ink.paste(tail, (808 * SCALE, 440 * SCALE))

box = ink.point(lambda v: 255 if v > 200 else 0).getbbox()
ink = ink.crop((box[0] - 8, box[1] - 8, box[2] + 8, box[3] + 8))
ink = ink.resize((ink.width // 2, ink.height // 2), Image.LANCZOS)
logo = Image.new("RGBA", ink.size, INK + (0,))
logo.putalpha(ink)
out = ROOT / "assets/corporations/cucsicorp/logo.png"
logo.save(out, optimize=True)
print(out, logo.size)
