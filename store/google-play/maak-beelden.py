#!/usr/bin/env python3
"""Maakt de afbeeldingen voor Google Play en controleert teksten en formaten.

Eerst in android/:  ./gradlew testPlayDebugUnitTest   (tekent de schermen in app/build/winkel)
Daarna:             store/google-play/maak-beelden.py
"""
import re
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


def screen(language, name):
    return Image.open(SCREENS / language / f"{name}.png").convert("RGBA")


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
    (OUT / name).parent.mkdir(parents=True, exist_ok=True)
    image.save(OUT / name, optimize=True)


# Regels: banner, app licht, widgets, app donker, widgets donker
TEXTS = {
    "nl-NL": ("Zie hoe vol je\nAirPods zijn", "Batterij en geluidsmodi\nin één oogopslag", "Widgets voor je\nbeginscherm",
              "Adaptief geluid en\ngespreksdetectie", "Groot of compact,\nlicht of donker"),
    "en-US": ("See how full your\nAirPods are", "Battery and sound modes\nat a glance", "Widgets for your\nhome screen",
              "Adaptive sound and\nconversation detection", "Large or compact,\nlight or dark"),
    "de-DE": ("Sieh, wie voll deine\nAirPods sind", "Akku und Geräuschmodi\nauf einen Blick", "Widgets für den\nStartbildschirm",
              "Adaptiver Klang und\nGesprächserkennung", "Groß oder kompakt,\nhell oder dunkel"),
    "fr-FR": ("Voyez la batterie\nde vos AirPods", "Batterie et modes d’écoute\nen un coup d’œil", "Des widgets pour\nl’écran d’accueil",
              "Son adaptatif et détection\ndes conversations", "Grand ou compact,\nclair ou sombre"),
    "es-ES": ("Mira la batería de\ntus AirPods", "Batería y modos de sonido\nde un vistazo", "Widgets para la\npantalla de inicio",
              "Sonido adaptativo y\ndetección de conversaciones", "Grande o compacto,\nclaro u oscuro"),
}

icon = Image.new("RGBA", (512, 512), BLUE)
paste(icon, logo(512), 0, 0)
save(icon, "icoon-512.png")

for language, (slogan, light, widgets, dark, widgets_dark) in TEXTS.items():
    banner = Image.new("RGB", (1024, 500), BLUE)
    draw = ImageDraw.Draw(banner)
    paste(banner, logo(170), 27, 107)
    draw.text((172, 190), "Podbalk", WHITE, font(66, 700), "lm")
    draw.text((72, 268), slogan, WHITE, font(38, 500), "la", spacing=14)
    paste(banner, screen(language, "widget-4x2-donker").resize((520, 260), Image.LANCZOS), 456, 120)
    save(banner, f"{language}/functieafbeelding-1024x500.png")

    for number, name, text in (("1", "app-licht", light), ("3", "app-donker", dark)):
        image = headline(text, WHITE)
        paste(image, screen(language, name), 0, 300)
        save(image, f"{language}/schermafbeelding-{number}-{name}.png")

    for number, suffix, background, text in (("2", "", LIGHT, widgets), ("4", "-donker", DARK, widgets_dark)):
        image = headline(text, background)
        draw = ImageDraw.Draw(image)
        for size, y in (("4x2", 620), ("3x1", 1330)):
            part = screen(language, f"widget-{size}{suffix}")
            draw.text((540, y - 60), size, LIGHT if suffix else DARK, font(40, 500), "mm")
            paste(image, part, (1080 - part.width) // 2, y)
        save(image, f"{language}/schermafbeelding-{number}-widgets{suffix}.png")

for path in sorted(OUT.rglob("*.png")):
    with Image.open(path) as image:
        size = {"icoon-512": (512, 512), "functieafbeelding-1024x500": (1024, 500)}.get(path.stem, (1080, 1920))
        assert image.size == size and path.stat().st_size < 1024 * 1024, path
LIMITS = {"titel": 30, "korte-beschrijving": 80, "volledige-beschrijving": 4000}
for path in sorted(HERE.glob("teksten/*/*.txt")):
    length = len(path.read_text().strip())
    print(f"{path.parent.name}/{path.name}: {length} van {LIMITS[path.stem]} tekens")
    assert length <= LIMITS[path.stem], path
for path in sorted(HERE.glob("teksten/release-opmerkingen-*.txt")):
    for language, text in re.findall(r"<([\w-]+)>\n(.*?)\n</\1>", path.read_text(), re.S):
        print(f"{path.name} {language}: {len(text)} van 500 tekens")
        assert len(text) <= 500, language
