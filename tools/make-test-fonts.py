"""Makes the web and CFF test fonts in Net.Code.Pdf.UnitTests/Fonts from the OFL fonts in example/fonts.

Run from the repository root with fontTools and brotli installed (pip install fonttools brotli):
    python tools/make-test-fonts.py

Each font keeps the Basic Latin and Latin-1 characters plus the euro sign, the en dash and the bullet.
Both source fonts reserve their names under the SIL Open Font License, so the modified fonts are renamed:
- TestWeb-Regular.woff: Lato as WOFF (zlib), named "Test Web".
- TestWeb-Regular.woff2: the same as WOFF2 with the glyf/loca and hmtx transforms.
- TestCff-Regular.otf: Source Sans 3 with its outlines converted to CFF (name-keyed), an OpenType 'OTTO' font,
  named "Test Cff".
- TestCffSubrs-Regular.otf: a few letters of Adobe's Source Sans 3 .otf with its own hinted CFF outlines and
  subroutines (downloaded from the tag SOURCE_SANS), named "Test Cff Subrs".
"""
import io
import os
import urllib.request
from fontTools import subset
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.t2CharStringPen import T2CharStringPen
from fontTools.ttLib import TTFont
from fontTools.ttLib.woff2 import compress

SOURCE_SANS = "https://github.com/adobe-fonts/source-sans/raw/3.052R/OTF/SourceSans3-Regular.otf"
OUT = os.path.join("Net.Code.Pdf.UnitTests", "Fonts")
UNICODES = list(range(0x20, 0x7F)) + list(range(0xA0, 0x100)) + [0x20AC, 0x2013, 0x2022]


def rename(font, family):
    names = font["name"]
    for record in list(names.names):
        if record.nameID in (1, 3, 4, 6, 16, 17, 18, 21, 22):
            names.removeNames(nameID=record.nameID)
    postscript = family.replace(" ", "") + "-Regular"
    for name_id, value in ((1, family), (2, "Regular"), (3, postscript), (4, family + " Regular"), (6, postscript)):
        names.setName(value, name_id, 3, 1, 0x409)
        names.setName(value, name_id, 1, 0, 0)


def subset_font(path):
    options = subset.Options()
    options.layout_features = []
    options.hinting = False
    options.name_IDs = ["*"]
    font = TTFont(path)
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=UNICODES)
    subsetter.subset(font)
    return font


def web_fonts():
    font = subset_font(os.path.join("example", "fonts", "Lato-Regular.ttf"))
    rename(font, "Test Web")
    plain = os.path.join(OUT, "TestWeb-Regular.ttf")
    font.save(plain)
    font.flavor = "woff"
    font.save(os.path.join(OUT, "TestWeb-Regular.woff"))
    compress(plain, os.path.join(OUT, "TestWeb-Regular.woff2"), transform_tables={"glyf", "loca", "hmtx"})


def cff_font():
    source = subset_font(os.path.join("example", "fonts", "SourceSans3", "SourceSans3-Regular.ttf"))
    glyph_set = source.getGlyphSet()
    order = source.getGlyphOrder()
    charstrings = {}
    for name in order:
        pen = T2CharStringPen(source["hmtx"][name][0], glyph_set)
        glyph_set[name].draw(pen)
        charstrings[name] = pen.getCharString()

    builder = FontBuilder(source["head"].unitsPerEm, isTTF=False)
    builder.setupGlyphOrder(order)
    builder.setupCharacterMap(source.getBestCmap())
    builder.setupCFF("TestCff-Regular", {"FullName": "Test Cff Regular"}, charstrings, {})
    builder.setupHorizontalMetrics({name: source["hmtx"][name] for name in order})
    hhea = source["hhea"]
    builder.setupHorizontalHeader(ascent=hhea.ascent, descent=hhea.descent)
    builder.setupNameTable({"familyName": "Test Cff", "styleName": "Regular", "psName": "TestCff-Regular"})
    os2 = source["OS/2"]
    builder.setupOS2(sTypoAscender=os2.sTypoAscender, sTypoDescender=os2.sTypoDescender, usWinAscent=os2.usWinAscent,
                     usWinDescent=os2.usWinDescent, fsType=0, usWeightClass=400, sCapHeight=getattr(os2, "sCapHeight", 660))
    builder.setupPost()
    builder.save(os.path.join(OUT, "TestCff-Regular.otf"))


def cff_subrs_font():
    with urllib.request.urlopen(SOURCE_SANS) as response:
        font = TTFont(io.BytesIO(response.read()))
    options = subset.Options()
    options.layout_features = []
    options.name_IDs = ["*"]
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=UNICODES)
    subsetter.subset(font)
    rename(font, "Test Cff Subrs")
    cff = font["CFF "].cff
    cff.fontNames = ["TestCffSubrs-Regular"]
    cff.topDictIndex[0].FullName = "Test Cff Subrs"
    cff.topDictIndex[0].FamilyName = "Test Cff Subrs"
    font.save(os.path.join(OUT, "TestCffSubrs-Regular.otf"))


web_fonts()
cff_font()
cff_subrs_font()
