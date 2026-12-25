#!/usr/bin/env python3
"""Maakt de afbeeldingen voor Google Play en controleert teksten en formaten.

Eerst in android/:  ./gradlew testPlayDebugUnitTest   (tekent de schermen in app/build/winkel)
Daarna:             store/google-play/maak-beelden.py
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
SCREENS = HERE.parents[1] / "android/app/build/winkel"
OUT = HERE / "beelden"
FONT = "/usr/share/fonts/truetype/ubuntu/UbuntuSans[wdth,wght].ttf"
BLUE, WHITE, LIGHT, DARK = "#0073E5", "#FFFFFF", "#E9EDF2", "#1B1F24"


def font(size, weight):
    f = ImageFont.truetype(FONT, size)
    f.set_variation_by_axes([{b"Weight": weight, b"Width": 100}[a["name"]] for a in f.get_variation_axes()])
    return f


def screen(name):
    return Image.open(SCREENS / f"{name}.png").convert("RGBA")


def paste(image, part, x, y):
    image.paste(part, (x, y), part)


def logo(size):
    return Image.open(HERE / "bron/logo-wit.png").resize((size, size), Image.LANCZOS)


def headline(text, background):
    """Blauwe balk van 300 px (16% van de hoogte) met een korte regel, daaronder het scherm."""
    image = Image.new("RGB", (1080, 1920), background)
    draw = ImageDraw.Draw(image)
    draw.rectangle((0, 0, 1080, 300), fill=BLUE)
    draw.text((540, 150), text, WHITE, font(64, 700), "mm", align="center", spacing=14)
    return image


def save(image, name):
    image.save(OUT / name, optimize=True)


icon = Image.new("RGBA", (512, 512), BLUE)
paste(icon, logo(512), 0, 0)
save(icon, "icoon-512.png")

banner = Image.new("RGB", (1024, 500), BLUE)
draw = ImageDraw.Draw(banner)
paste(banner, logo(170), 27, 107)
draw.text((172, 190), "Podbalk", WHITE, font(66, 700), "lm")
draw.text((72, 285), "Zie hoe vol je", WHITE, font(40, 500), "lm")
draw.text((72, 337), "AirPods zijn", WHITE, font(40, 500), "lm")
widget = screen("widget-4x2-donker").resize((520, 260), Image.LANCZOS)
paste(banner, widget, 456, 120)
save(banner, "functieafbeelding-1024x500.png")

for number, name, text in (
    ("1", "app-licht", "Links, rechts en doosje\nin één oogopslag"),
    ("3", "app-donker", "Zie wat er oplaadt,\nook in donkere modus"),
):
    image = headline(text, WHITE)
    paste(image, screen(name), 0, 300)
    save(image, f"schermafbeelding-{number}-{name}.png")

for number, suffix, background, text in (
    ("2", "", LIGHT, "Widgets voor je\nbeginscherm"),
    ("4", "-donker", DARK, "Groot of compact,\nlicht of donker"),
):
    image = headline(text, background)
    draw = ImageDraw.Draw(image)
    color = DARK if suffix == "" else LIGHT
    for size, y in (("4x2", 620), ("3x1", 1330)):
        part = screen(f"widget-{size}{suffix}")
        draw.text((540, y - 60), f"Widget {size}", color, font(40, 500), "mm")
        paste(image, part, (1080 - part.width) // 2, y)
    save(image, f"schermafbeelding-{number}-widgets{suffix}.png")

for path in sorted(OUT.glob("*.png")):
    with Image.open(path) as image:
        print(f"{path.name}: {image.size[0]}x{image.size[1]} {image.mode} {path.stat().st_size // 1024} KB")
        assert path.stat().st_size < 1024 * 1024
for path in sorted(HERE.glob("teksten/*/*.txt")):
    text = path.read_text().rstrip("\n")
    if path.name.startswith("release"):
        text = "\n".join(text.splitlines()[1:-1])
    limit = {"titel": 30, "korte-beschrijving": 80, "volledige-beschrijving": 4000}.get(path.stem, 500)
    print(f"{path.parent.name}/{path.name}: {len(text)} van {limit} tekens")
    assert len(text) <= limit
