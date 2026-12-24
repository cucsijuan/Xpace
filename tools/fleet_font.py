"""Makes software/fleet/small.h: the 8 x 8 letters FLEET writes on its map, characters 32 to 95, taken from the
computer's own font (external/pc86, unscii, public domain).

    python tools/fleet_font.py
"""
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def main():
    source = open(os.path.join(ROOT, "external", "pc86", "vga86", "src", "font_cp437.c"), encoding="ascii", errors="replace").read()
    table = source[source.index("vga_font_8x8"):]
    glyphs = re.findall(r"\{((?:0x[0-9A-Fa-f]{2},? ?){8})\}", table)
    with open(os.path.join(ROOT, "software", "fleet", "small.h"), "w", newline="\n") as f:
        f.write("/* small.h - the map's letters (tools/fleet_font.py): characters 32 to 95, 8 rows of 8 bits */\n\nchar small[] = {\n")
        for g in glyphs[32:96]:
            f.write("    " + ", ".join(str(int(v, 16)) for v in re.findall(r"0x[0-9A-Fa-f]{2}", g)) + ",\n")
        f.write("};\n")


if __name__ == "__main__":
    main()
