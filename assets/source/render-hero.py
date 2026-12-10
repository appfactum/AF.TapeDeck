"""Rendert assets/hero.png: Hintergrund und Text aus hero-background.svg,
rechts das Rack aus Player und Recorder (docs/screenshot3.png, freigestellt mit Schatten).

Aufruf aus dem Repository-Hauptordner (benötigt rsvg-convert und Pillow):
    python assets/source/render-hero.py
"""
import subprocess
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

repositoryRoot = Path(__file__).resolve().parents[2]
backgroundPath = repositoryRoot / "assets" / "source" / "hero-background.svg"
screenshotPath = repositoryRoot / "docs" / "screenshot3.png"
heroPath = repositoryRoot / "assets" / "hero.png"

# Hintergrund mit Text rendern
renderedBackground = repositoryRoot / "assets" / "source" / "_background.png"
subprocess.run(["rsvg-convert", "-w", "1600", "-h", "720", str(backgroundPath), "-o", str(renderedBackground)], check=True)
hero = Image.open(renderedBackground).convert("RGBA")
renderedBackground.unlink()

# Die beiden Geräte im Screenshot (Pixel): Player oben, Recorder unten
screenshot = Image.open(screenshotPath).convert("RGBA")
deviceRectangles = [(26, 20, 1098, 303), (26, 313, 1098, 656)]
deviceMask = Image.new("L", screenshot.size, 0)
maskDrawing = ImageDraw.Draw(deviceMask)
for rectangle in deviceRectangles:
    maskDrawing.rounded_rectangle(rectangle, radius=6, fill=255)
screenshot.putalpha(deviceMask)
rack = screenshot.crop((26, 20, 1098, 656))

# Auf die rechte Seite skalieren
targetWidth = 900
scale = targetWidth / rack.width
rack = rack.resize((targetWidth, round(rack.height * scale)), Image.Resampling.LANCZOS)
rackLeft = hero.width - targetWidth - 48
rackTop = (hero.height - rack.height) // 2

# Weicher Schatten und blauer Schimmer hinter dem Rack
shadow = Image.new("RGBA", hero.size, (0, 0, 0, 0))
shadowShape = Image.new("RGBA", rack.size, (0, 0, 0, 200))
shadowShape.putalpha(rack.getchannel("A").point(lambda alpha: min(alpha, 190)))
shadow.paste(shadowShape, (rackLeft + 8, rackTop + 18), shadowShape)
shadow = shadow.filter(ImageFilter.GaussianBlur(22))
hero = Image.alpha_composite(hero, shadow)
hero.alpha_composite(rack, (rackLeft, rackTop))

# Abgerundete Ecken des Banners erhalten
cornerMask = Image.new("L", hero.size, 0)
ImageDraw.Draw(cornerMask).rounded_rectangle((0, 0, hero.width - 1, hero.height - 1), radius=24, fill=255)
hero.putalpha(cornerMask)
hero.save(heroPath, optimize=True)
print(f"{heroPath} ({hero.width}x{hero.height})")
