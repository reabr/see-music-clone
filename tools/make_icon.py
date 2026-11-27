"""Draws the See Music Clone app icon: falling notes landing on a small keyboard.

Each size is drawn separately (supersampled, then downscaled) so small sizes keep
fewer, chunkier shapes instead of a blurred copy of the big icon.
Usage (from the repo root, needs Pillow):
    python tools/make_icon.py src/SeeMusicClone.App/Assets/app.ico icon-preview.png
"""
import sys
from PIL import Image, ImageDraw, ImageFilter

BG_TOP = (36, 32, 42)
BG_BOTTOM = (13, 13, 15)
WHITE_KEY = (238, 244, 250)
WHITE_KEY_SHADE = (196, 204, 214)
BLACK_KEY = (24, 22, 27)
BLUE = (79, 195, 247)     # left-hand color
ORANGE = (255, 138, 101)  # right-hand color
SS = 8                    # supersampling factor


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def draw_icon(size):
    S = size * SS
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # Rounded tile with vertical gradient.
    margin = int(S * (0.02 if size >= 32 else 0.0))
    radius = int(S * 0.22)
    gradient = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(gradient)
    for y in range(S):
        gd.line([(0, y), (S, y)], fill=lerp(BG_TOP, BG_BOTTOM, y / S) + (255,))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle([margin, margin, S - margin - 1, S - margin - 1], radius, fill=255)
    img.paste(gradient, (0, 0), mask)

    d = ImageDraw.Draw(img)

    small = size <= 24
    white_count = 4 if small else 6
    inner = margin + int(S * (0.13 if not small else 0.10))
    kb_left, kb_right = inner, S - inner
    kb_bottom = S - margin - int(S * (0.13 if not small else 0.10))
    kb_top = kb_bottom - int(S * (0.30 if not small else 0.34))
    key_w = (kb_right - kb_left) / white_count
    gap = max(SS, int(key_w * 0.10))

    # Falling notes: (white key index, top fraction, bottom fraction, color, lands?)
    if small:
        notes = [(0, 0.16, 0.62, BLUE, True), (2, 0.06, 0.58, ORANGE, False)]
    else:
        notes = [
            (0, 0.30, 0.62, BLUE, True),
            (2, 0.12, 0.48, ORANGE, False),
            (3, 0.20, 0.62, ORANGE, True),
            (5, 0.14, 0.34, BLUE, False),
        ]
    lit_keys = {i: c for i, _, _, c, lands in notes if lands}

    # Soft glow under the notes that are hitting the keyboard.
    if size >= 32:
        glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
        gl = ImageDraw.Draw(glow)
        for i, color in lit_keys.items():
            x0 = kb_left + i * key_w
            gl.ellipse([x0 - key_w * 0.3, kb_top - key_w * 0.9, x0 + key_w * 1.3, kb_top + key_w * 0.7],
                       fill=color + (120,))
        glow = glow.filter(ImageFilter.GaussianBlur(S * 0.04))
        glow.putalpha(Image.composite(glow.getchannel("A"), Image.new("L", (S, S), 0), mask))
        img.alpha_composite(glow)
        d = ImageDraw.Draw(img)

    # White keys (lit ones take the note color).
    for i in range(white_count):
        x0 = kb_left + i * key_w + gap / 2
        x1 = kb_left + (i + 1) * key_w - gap / 2
        fill = lit_keys.get(i, WHITE_KEY)
        d.rounded_rectangle([x0, kb_top, x1, kb_bottom], int(key_w * 0.18), fill=fill)
        if i not in lit_keys and size >= 48:
            d.rectangle([x0, kb_bottom - (kb_bottom - kb_top) * 0.12, x1, kb_bottom - int(key_w * 0.18)],
                        fill=WHITE_KEY_SHADE)

    # Black keys between white keys (piano pattern: after C, D, F, G, A).
    if size >= 32:
        pattern = [True, True, False, True, True, False]
        bw = key_w * 0.56
        bh = (kb_bottom - kb_top) * 0.58
        for i in range(white_count - 1):
            if not pattern[i % len(pattern)]:
                continue
            cx = kb_left + (i + 1) * key_w
            d.rounded_rectangle([cx - bw / 2, kb_top - SS, cx + bw / 2, kb_top + bh], int(bw * 0.22), fill=BLACK_KEY)

    # Note bars above the keyboard.
    area_top = margin + int(S * 0.08)
    area_bottom = kb_top - max(SS, int(S * 0.025))
    span = area_bottom - area_top
    for i, top, bottom, color, lands in notes:
        x0 = kb_left + i * key_w + gap
        x1 = kb_left + (i + 1) * key_w - gap
        y0 = area_top + span * top
        y1 = area_bottom if lands else area_top + span * bottom
        d.rounded_rectangle([x0, y0, x1, y1], int((x1 - x0) * 0.32), fill=color)

    return img.resize((size, size), Image.LANCZOS)


def main():
    out_ico, preview = sys.argv[1], sys.argv[2]
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [draw_icon(s) for s in sizes]
    images[-1].save(out_ico, format="ICO", sizes=[(s, s) for s in sizes], append_images=images[:-1])

    sheet = Image.new("RGBA", (sum(sizes) + 10 * len(sizes), 256), (255, 255, 255, 255))
    x = 0
    for img in images:
        sheet.alpha_composite(img, (x, 256 - img.height))
        x += img.width + 10
    sheet.save(preview)


if __name__ == "__main__":
    main()
