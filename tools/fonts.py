"""Cuts the typefaces of the game from two families under the SIL Open Font License: Barlow for the interface, narrow and tall as on television, and
Archivo for the print on shirts and boards.

    python tools/fonts.py          needs fonttools

Writes godot/fonts/{Title,Figures,Semi,Text,Print}.ttf, Barlow-OFL.txt and Archivo-OFL.txt. In Figures all digits are equally wide, so that a running
clock stands still.
"""
import io
import urllib.request
from pathlib import Path
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

FONTS = Path(__file__).resolve().parents[1] / "godot" / "fonts"
SOURCE = "https://raw.githubusercontent.com/google/fonts/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/"
CUTS = dict(Title="barlowcondensed/BarlowCondensed-SemiBold.ttf", Figures="barlowcondensed/BarlowCondensed-SemiBold.ttf",
            Semi="barlowcondensed/BarlowCondensed-SemiBold.ttf", Text="barlowsemicondensed/BarlowSemiCondensed-Medium.ttf", Print="archivo/Archivo%5Bwdth,wght%5D.ttf")


def read(name):
    return urllib.request.urlopen(SOURCE + name).read()


def cut(name, source):
    font = TTFont(io.BytesIO(read(source)))
    # Width in percent and weight.
    if "fvar" in font:
        font = instancer.instantiateVariableFont(font, dict(wdth=70, wght=700))
    if name == "Figures":
        table = font["GSUB"].table
        lookups = {i for r in table.FeatureList.FeatureRecord if r.FeatureTag == "tnum" for i in r.Feature.LookupListIndex}
        swap = {a: b for i in lookups for s in table.LookupList.Lookup[i].SubTable for a, b in getattr(s, "ExtSubTable", s).mapping.items()}
        for cmap in font["cmap"].tables:
            cmap.cmap = {code: swap.get(glyph, glyph) if 48 <= code < 58 else glyph for code, glyph in cmap.cmap.items()}
    options = subset.Options(layout_features=["kern", "mark", "ccmp", "locl"], name_IDs=[0, 1, 2, 3, 4, 5, 6, 13, 14], hinting=False)
    keep = subset.Subsetter(options)
    keep.populate(unicodes=[*range(0x20, 0x180), 0x2013, 0x2014, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2026, 0x2032, 0x2212, 0x00D7])
    keep.subset(font)
    for record in font["name"].names:
        if record.nameID in (1, 4, 6):
            record.string = f"KickOff{name}"
    font.save(FONTS / f"{name}.ttf")


if __name__ == "__main__":
    for name, source in CUTS.items():
        cut(name, source)
    for family in ("Barlow", "Archivo"):
        (FONTS / f"{family}-OFL.txt").write_bytes(read({"Barlow": "barlowcondensed", "Archivo": "archivo"}[family] + "/OFL.txt"))
