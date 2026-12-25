"""Vertalingen voor de dienst en de app; de widget leest hetzelfde teksten.json."""
import json
import os

from gi.repository import GLib

LANGUAGES = ("nl", "en", "de", "fr", "es")
HERE = os.path.dirname(os.path.realpath(__file__))
FILE = next(f for f in (os.path.join(HERE, "teksten.json"), os.path.join(HERE, "extension", "teksten.json"))
            if os.path.exists(f))
with open(FILE, encoding="utf-8") as f:
    TEXTS = json.load(f)


def pick(names):
    """De eerste taal van de gebruiker die we kennen, anders Engels."""
    return next((n[:2] for n in names if n[:2] in LANGUAGES), "en")


language = pick(GLib.get_language_names())


def _(text, *values):
    """Vertaal een Nederlandse tekst en vul de {} in."""
    if language != "nl":
        text = TEXTS[text][language]
    return text.format(*values) if values else text


def number(value):
    """Eén decimaal, zonder overbodige nul en met het juiste decimaalteken."""
    text = f"{value:.1f}".removesuffix(".0")
    return text if language == "en" else text.replace(".", ",")
