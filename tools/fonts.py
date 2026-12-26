"""Cuts the typefaces of the interface, and Print for shirts and boards, from the variable font Archivo (SIL Open Font License).

    python tools/fonts.py          needs fonttools

Writes godot/fonts/{Title,Figures,Semi,Text,Print}.ttf and OFL.txt. In Figures all digits are equally wide, so that a running clock stands still.
"""
import io
import urllib.request
from pathlib import Path
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

FONTS = Path(__file__).resolve().parents[1] / "godot" / "fonts"
SOURCE = "https://raw.githubusercontent.com/google/fonts/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/archivo/"
# Width in percent and weight.
CUTS = dict(Title=(104, 800), Figures=(88, 750), Semi=(94, 620), Text=(94, 500), Print=(70, 700))


def cut(data, name, width, weight):
    font = instancer.instantiateVariableFont(TTFont(io.BytesIO(data)), dict(wdth=width, wght=weight))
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
    read = lambda name: urllib.request.urlopen(SOURCE + name).read()
    whole = read("Archivo%5Bwdth,wght%5D.ttf")
    for name, (width, weight) in CUTS.items():
        cut(whole, name, width, weight)
    (FONTS / "OFL.txt").write_bytes(read("OFL.txt"))
