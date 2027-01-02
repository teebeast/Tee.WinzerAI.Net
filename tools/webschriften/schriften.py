"""
Baut die Schriften des Browser-Kopfs (src/Winzer.Web/wwwroot/fonts). Im Browser gibt es weder Segoe UI noch Georgia,
und beide dürfen nicht mitgeliefert werden. Ersatz mit gleichen Laufweiten, alle unter der SIL Open Font License:

  Selawik            statt Segoe UI
  Gelasio            statt Georgia (feste Schnitte aus der variablen Schrift)
  WinzerSymbole      Pfeile, Rechenzeichen und Ähnliches – Auswahl aus Noto Sans Math / Noto Sans Symbols 2
  WinzerEmoji        nur die Emojis, die im Spiel vorkommen – Auswahl aus Noto Color Emoji

Nach neuen Symbolen oder Emojis in Engine, Präsentation oder Oberfläche erneut aufrufen, sonst bleiben sie im Browser leer:

  pip install fonttools
  python tools/webschriften/schriften.py            baut alles neu
  python tools/webschriften/schriften.py --pruefen  meldet nur Zeichen ohne Schrift (Exitcode 1)
"""
import io, pathlib, re, sys, urllib.request, zipfile
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

ROOT = pathlib.Path(__file__).resolve().parents[2]
OUT = ROOT / "src/Winzer.Web/wwwroot/fonts"
RAW = "https://raw.githubusercontent.com/google/fonts/main/ofl/"
SELAWIK = "https://github.com/microsoft/Selawik/releases/download/1.01/Selawik_Release.zip"
# Die Fassung mit Bitmaps: Skia zeichnet sie im Browser ohne weitere Bausteine
EMOJI = "https://raw.githubusercontent.com/googlefonts/noto-emoji/main/2D/fonts/NotoColorEmoji.ttf"
# Steuern nur die Darstellung und brauchen kein eigenes Bild
INVISIBLE = {0xFE0F, 0x200D, 0xA0, 0xFEFF}


def used():
    chars = set()
    for folder in ("Winzer.Engine", "Winzer.Presentation", "Winzer.Ui"):
        for file in (ROOT / "src" / folder).rglob("*"):
            if file.suffix not in (".cs", ".txt") or {"obj", "bin"} & set(file.parts):
                continue
            for line in file.read_text("utf-8-sig").splitlines():
                if not line.strip().startswith("//"):
                    # \uXXXX in C#-Texten zählt mit
                    line = re.sub(r"\\u([0-9a-fA-F]{4})", lambda m: chr(int(m[1], 16)), line)
                    chars |= {ord(c) for c in line if ord(c) > 126 and not 0xD800 <= ord(c) <= 0xDFFF}
    return chars


def load(url):
    return io.BytesIO(urllib.request.urlopen(url).read())


def cut(font, chars, file, name):
    options = subset.Options(layout_features=["*"], notdef_outline=True)
    cutter = subset.Subsetter(options)
    cutter.populate(unicodes=chars)
    cutter.subset(font)
    for record in font["name"].names:
        if record.nameID in (1, 3, 4, 6, 16):
            record.string = name
    font.save(OUT / file)


def covered(*files):
    return set().union(*(TTFont(OUT / f).getBestCmap() for f in files))


def build(chars):
    OUT.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(load(SELAWIK)) as z:
        (OUT / "Selawik-Regular.ttf").write_bytes(z.read("selawk.ttf"))
        (OUT / "Selawik-Bold.ttf").write_bytes(z.read("selawkb.ttf"))
    gelasio = load(RAW + "gelasio/Gelasio%5Bwght%5D.ttf").getvalue()
    for weight, name in ((400, "Regular"), (700, "Bold")):
        font = instancer.instantiateVariableFont(TTFont(io.BytesIO(gelasio)), {"wght": weight}, updateFontNames=True)
        font.save(OUT / f"Gelasio-{name}.ttf")
    # Emoji zuerst vergeben; was es dort nicht gibt, kommt aus den einfarbigen Symbolschriften
    emoji = TTFont(load(EMOJI))
    # Erst ab U+2300: Pfeile und Rechenzeichen sollen die Textfarbe annehmen
    faces = {c for c in chars if c >= 0x2300 and c in emoji.getBestCmap()}
    cut(emoji, faces | {0x200D, 0xFE0F}, "WinzerEmoji.ttf", "WinzerEmoji")
    rest = chars - faces - covered("Selawik-Regular.ttf") - INVISIBLE
    parts = []
    for path in ("notosansmath/NotoSansMath-Regular.ttf", "notosanssymbols2/NotoSansSymbols2-Regular.ttf"):
        font = TTFont(load(RAW + path))
        here = rest & set(font.getBestCmap())
        rest -= here
        if here:
            file = f"WinzerSymbole{len(parts) + 1}.ttf"
            cut(font, here, file, file[:-4])
            parts.append(file)


def check(chars):
    missing = chars - INVISIBLE - covered(*(f.name for f in OUT.glob("*.ttf")))
    for c in sorted(missing):
        print(f"ohne Schrift: U+{c:04X}")
    return not missing


if __name__ == "__main__":
    chars = used()
    if "--pruefen" not in sys.argv:
        build(chars)
    sys.exit(0 if check(chars) else 1)
