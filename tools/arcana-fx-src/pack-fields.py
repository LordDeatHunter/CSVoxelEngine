"""Packs the image sequences build-fields.py exported into gray strips beside this script.

    python -I tools/arcana-fx-src/pack-fields.py <work dir>

Each of vapor and flame becomes <name>.png: FRAMES frames of 64x64 side by side, 8-bit gray (the red
channel of the export). These strips are the committed source generate-arcana-fx.py reads, so the effect strips
can be regenerated without Pixel Composer.
"""
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SIZE, FRAMES = 64, 32

work = sys.argv[1]
for name in ("vapor", "flame"):
    strip = Image.new("L", (SIZE * FRAMES, SIZE))
    for frame in range(FRAMES):
        image = Image.open(os.path.join(work, "%s_%d.png" % (name, frame + 1))).convert("RGB")
        if image.size != (SIZE, SIZE):
            raise SystemExit("%s frame %d is %s" % (name, frame + 1, image.size))
        strip.paste(image.getchannel("R"), (frame * SIZE, 0))
    strip.save(os.path.join(HERE, name + ".png"), optimize=True)
    print(name, strip.getextrema(), os.path.getsize(os.path.join(HERE, name + ".png")))
