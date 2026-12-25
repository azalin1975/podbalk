"""Maakt Podbalk/podbalk.ico van het icoon dat Ubuntu en Android ook gebruiken."""
import io
import os

import gi
gi.require_version("GdkPixbuf", "2.0")
from gi.repository import GdkPixbuf
from PIL import Image

HERE = os.path.dirname(os.path.realpath(__file__))
images = []
for size in (16, 20, 24, 32, 40, 48, 64, 256):
    # Snij de lege rand weg: Windows toont iconen al klein genoeg.
    full = round(size * 128 / 106)
    pixbuf = GdkPixbuf.Pixbuf.new_from_file_at_size(os.path.join(HERE, "..", "org.podbalk.App.svg"), full, full)
    image = Image.open(io.BytesIO(pixbuf.save_to_bufferv("png", [], [])[1])).convert("RGBA")
    edge = (full - size) // 2
    images.append(image.crop((edge, edge, edge + size, edge + size)))
images[-1].save(os.path.join(HERE, "Podbalk", "podbalk.ico"), sizes=[i.size for i in images], append_images=images[:-1])
