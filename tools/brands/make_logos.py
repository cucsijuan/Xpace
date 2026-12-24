"""Draws the logos of Tritone Microsystems and Ostrander Field Systems as SVG.

  python tools/brands/make_logos.py <Inter variable font file>

Needs fonttools (and brotli for a .woff2). The small lettering is Inter's outlines (SIL Open Font License), turned into
paths; everything else is drawn here. Writes assets/corporations/{tritone,ostrander}/logo*.svg.
"""
import math
import sys
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen

ROOT = Path(__file__).resolve().parents[2] / "assets" / "corporations"
_fonts = {}


def words(text, x, y, size, weight, spacing=0.0, width=None):
    """The outlines of a line of text with its baseline at y; stretched in its spacing to `width` if given. (path, end x)"""
    if weight not in _fonts:
        font = TTFont(sys.argv[1])
        axes = {a.axisTag: a.defaultValue for a in font["fvar"].axes}
        axes["wght"] = weight
        if "opsz" in axes:
            axes["opsz"] = max(a.maxValue for a in font["fvar"].axes if a.axisTag == "opsz")
        _fonts[weight] = instantiateVariableFont(font, axes)
    font = _fonts[weight]
    glyphs, cmap, scale = font.getGlyphSet(), font.getBestCmap(), size / font["head"].unitsPerEm
    names = [cmap[ord(c)] for c in text]
    natural = sum(glyphs[n].width * scale for n in names)
    if width is not None:
        spacing = (width - natural) / (len(names) - 1)
    out = []
    for n in names:
        pen = SVGPathPen(glyphs, lambda v: f"{v:.2f}".rstrip("0").rstrip("."))
        glyphs[n].draw(TransformPen(pen, (scale, 0, 0, -scale, x, y)))
        out.append(pen.getCommands())
        x += glyphs[n].width * scale + spacing
    return " ".join(out), x - spacing


def svg(path, w, h, body, title):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">\n<title>{title}</title>\n{body}\n</svg>\n', encoding="utf-8", newline="\n")


# ---------- Tritone: hairline capitals; the last E is three bars, one of each tone, that run on past it

INK, TONES = "#20201E", ("#D8203C", "#F2A900", "#0091B3")


def slant(x0, y0, x1, y1, thick):
    """A slanted stroke cut level at both ends, from its left edge at the top to its left edge at the bottom."""
    across = thick * math.hypot(x1 - x0, y1 - y0) / abs(y1 - y0)
    return f"M{x0:.1f} {y0:.1f}H{x0 + across:.1f}L{x1 + across:.1f} {y1:.1f}H{x1:.1f}Z"


def tritone(small):
    H, T, y0 = 200.0, 13.0, 40.0
    top, base, mid = y0 + T / 2, y0 + H - T / 2, y0 + H / 2
    strokes, x = [], 40.0
    def T_(x):
        strokes.append(f"M{x} {top}H{x + 128}M{x + 64} {top}V{y0 + H}")
        return x + 128
    if small:
        # The mark: a T whose bar is the three tones
        body = "".join(f'<rect x="78" y="{34 + 34 * i}" width="100" height="28" fill="{c}"/>' for i, c in enumerate(TONES))
        body = f'<g id="tones">{body}</g>\n<rect id="ink" x="118" y="136" width="20" height="86" fill="{INK}"/>'
        return svg(ROOT / "tritone" / "logo_mark.svg", 256, 256, body, "Tritone")
    x = T_(x) + 26
    r = 54.0
    strokes.append(f"M{x + T / 2} {y0 + H}V{top}H{x + 74}A{r - T / 2} {r - T / 2} 0 0 1 {x + 74} {top + 2 * (r - T / 2)}H{x + T / 2}")
    slants = [slant(x + 58, top + 2 * (r - T / 2), x + 108, y0 + H, T)]
    x += 122 + 26
    strokes.append(f"M{x + T / 2} {y0}V{y0 + H}")
    x = T_(x + T + 26) + 22
    strokes.append(f"M{x + T / 2} {mid}A{H / 2 - T / 2} {H / 2 - T / 2} 0 1 1 {x + H - T / 2} {mid}A{H / 2 - T / 2} {H / 2 - T / 2} 0 1 1 {x + T / 2} {mid}Z")
    x += H + 30
    strokes.append(f"M{x + T / 2} {y0 + H}V{y0}M{x + 136 - T / 2} {y0 + H}V{y0}")
    slants.append(slant(x, y0, x + 136 - 1.24 * T, y0 + H, T))
    x += 136 + 34
    end = x + 330
    # The bars go from the top of the letters down to the foot of the small line
    foot, gap = y0 + H + 78, 14
    thick = (foot - y0 - 2 * gap) / 3
    bars = "".join(f'<rect x="{x}" y="{y0 + i * (thick + gap):.1f}" width="{w}" height="{thick:.1f}" fill="{c}"/>' for i, (w, c) in enumerate(zip((330, 270, 210), TONES)))
    line, _ = words("MICROSYSTEMS", 41, y0 + H + 78, 44, 300, width=x - 34 - 41)
    body = f'<g id="ink"><path fill="none" stroke="{INK}" stroke-width="{T}" stroke-linejoin="miter" stroke-miterlimit="8" d="{"".join(strokes)}"/>\n<path fill="{INK}" d="{"".join(slants)}{line}"/></g>\n<g id="tones">{bars}</g>'
    svg(ROOT / "tritone" / "logo.svg", round(end + 40), 360, body, "Tritone Microsystems")


# ---------- Ostrander: the lines of a field out of one pole and into the other, round a ship's section

GREEN, COPPER = "#12382C", "#B4652F"


def field(cx, cy, size, lines=5):
    """The lines of force of two poles above and below the centre: r = a sin^2(theta), both sides, each thinner than the one inside it."""
    out = []
    for i in range(lines):
        a = size * (0.30 + 0.70 * (i / (lines - 1)) ** 1.05)
        for side in (1, -1):
            points = []
            for step in range(0, 61):
                t = math.pi * step / 60
                r = a * math.sin(t) ** 2
                points.append((cx + side * r * math.sin(t), cy - 1.55 * r * math.cos(t)))
            d = "M" + "L".join(f"{x:.1f} {y:.1f}" for x, y in points) + "Z"
            out.append(f'<path d="{d}" stroke-width="{size * (0.075 - 0.009 * i):.2f}"/>')
    return f'<g id="field" fill="none" stroke="{COPPER}" stroke-linejoin="round">{"".join(out)}</g>\n<circle id="core" cx="{cx}" cy="{cy}" r="{size * 0.13:.1f}" fill="{GREEN}"/>'


def ostrander():
    svg(ROOT / "ostrander" / "logo_mark.svg", 256, 256, field(128, 128, 112), "Ostrander Field Systems")
    top, end = words("OSTRANDER", 330, 176, 150, 800, spacing=4)
    line, _ = words("FIELD SYSTEMS", 334, 262, 58, 500, width=end - 338)
    body = field(160, 160, 138) + f'\n<g id="words" fill="{GREEN}"><path d="{top}"/><path d="{line}"/></g>\n<rect id="rule" x="334" y="196" width="{end - 338:.1f}" height="7" fill="{COPPER}"/>'
    svg(ROOT / "ostrander" / "logo.svg", round(end + 40), 320, body, "Ostrander Field Systems")


tritone(False)
tritone(True)
ostrander()
