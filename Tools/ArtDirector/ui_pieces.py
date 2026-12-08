# Builds the UI redesign's sprites (agreed with the Art Director, 2026-12-08; STYLE_GUIDE.md "UI redesign") from the
# keyed drawings in Tools/ArtDirector/Sources/UI into Assets/Art/UI:
#   - each piece trimmed to its painted pixels and scaled uniformly to its final height (the width follows; the
#     9-slice middle absorbs any difference, so caps and corners never squash)
#   - each button's BASE made from its face's own alpha: same silhouette, lip colour darkening toward the bottom,
#     the brown outline kept inside the silhouette
#   - a soft SHADOW per shape: the silhouette blurred, in outline brown at full strength (Unity sets its opacity)
#   - the hog icon: frame 0 of the Idle sheet, trimmed and fitted on a square canvas
#   - the main button's shine band
# Slice borders and text insets are NOT decided here: ContentBuilder's UI piece table is their one home.
#
# usage: python -E Tools/ArtDirector/ui_pieces.py   (from the repo root)
import os
import sys
import numpy as np
from PIL import Image, ImageFilter
from scipy.ndimage import binary_erosion

SRC = "Tools/ArtDirector/Sources/UI"
OUT = "Assets/Art/UI"
OUTLINE = (0x3B, 0x23, 0x14)

# source file -> (output name, final width, final height in px): the AD's canvases. The drawing is scaled to the
# height, then plain middle columns are taken out until it is the width (the middle is what 9-slicing stretches,
# so nothing distinctive is lost)
PIECES = {
    "button-green.png": ("Button_Green_Face", 768, 256),
    "button-terracotta.png": ("Button_Terracotta_Face", 768, 256),
    "ribbon-record.png": ("Ribbon_Record", 768, 192),
    "hud-tag.png": ("Hud_Tag", 512, 192),
    "map-score-tag.png": ("Map_ScoreTag", 384, 128),
    "panel-parchment.png": ("Panel_Parchment", 1024, 768),
}
# button face -> (base name, lip colour at the top, lip colour at the bottom)
BASES = {
    "Button_Green_Face": ("Button_Green_Base", (0x2F, 0x5E, 0x17), (0x1F, 0x40, 0x0F)),
    "Button_Terracotta_Face": ("Button_Terracotta_Base", (0x8A, 0x3F, 0x1F), (0x5E, 0x2A, 0x14)),
}
# shape -> (shadow name, blur radius in px of that shape's final size)
SHADOWS = {
    "Button_Green_Base": ("Button_Shadow", 10),
    "Panel_Parchment": ("Panel_Shadow", 24),
    "Hud_Tag": ("Hud_Tag_Shadow", 12),
    "Map_ScoreTag": ("Map_ScoreTag_Shadow", 8),
}
# the main button's shine: a soft white band, tinted warm and faded in Unity
SHINE = ("Shine_Band", 64, 256, 12.0)  # name, width, height, blur sigma across
IDLE_SHEET = "Assets/Art/SpriteSheets/Idle.png"
IDLE_GRID = 4
ICON = ("Icon_Hog", 256, 12)  # name, canvas, margin

OUTLINE_FRACTION = 0.035  # the base's outline thickness as a share of its height (matches the faces' painted line)
ALPHA_SOLID = 128


def fail(message):
    sys.exit(f"ui_pieces: {message}")


def load(path):
    if not os.path.exists(path):
        fail(f"missing {path}")
    im = Image.open(path).convert("RGBA")
    box = im.getbbox()
    if box is None:
        fail(f"{path} is fully transparent")
    return im.crop(box)


def fit(im, width, height):
    scaled = im.resize((round(im.width * height / im.height), height), Image.LANCZOS)
    if scaled.width < width:
        fail(f"a piece is {scaled.width} px wide at height {height}, narrower than its {width} px canvas: redraw it wider")
    left = width // 2
    out = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    out.paste(scaled.crop((0, 0, left, height)), (0, 0))
    out.paste(scaled.crop((scaled.width - (width - left), 0, scaled.width, height)), (left, 0))
    return out


# how far each end of a piece differs from its middle: the slice border has to be at least this. a column (row)
# belongs to the end while its alpha profile is not yet the same as the middle one's
def ends(im, tolerance=24):
    alpha = np.array(im.getchannel("A")).astype(int)

    def run(profiles, middle):
        n = 0
        while n < len(profiles) // 2 and np.abs(profiles[n] - middle).max() > tolerance:
            n += 1
        return n

    cols, rows = alpha.T, alpha
    return (run(cols, cols[len(cols) // 2]), run(cols[::-1], cols[len(cols) // 2]),
            run(rows[::-1], rows[len(rows) // 2]), run(rows, rows[len(rows) // 2]))


def make_base(face, top, bottom):
    rgba = np.array(face)
    alpha = rgba[..., 3]
    h, w = alpha.shape
    t = np.linspace(0.0, 1.0, h)[:, None, None]
    fill = (np.array(top)[None, None, :] * (1 - t) + np.array(bottom)[None, None, :] * t).repeat(w, axis=1)
    thickness = max(2, round(h * OUTLINE_FRACTION))
    solid = alpha >= ALPHA_SOLID
    inner = binary_erosion(solid, iterations=thickness)
    out = np.zeros_like(rgba)
    out[..., :3] = np.where(inner[..., None], fill, np.array(OUTLINE)[None, None, :]).astype(np.uint8)
    out[..., 3] = alpha
    return Image.fromarray(out, "RGBA")


def make_shadow(shape, radius):
    pad = radius * 3
    alpha = Image.new("L", (shape.width + 2 * pad, shape.height + 2 * pad), 0)
    alpha.paste(shape.getchannel("A"), (pad, pad))
    alpha = alpha.filter(ImageFilter.GaussianBlur(radius))
    out = Image.new("RGBA", alpha.size, OUTLINE + (0,))
    out.putalpha(alpha)
    return out, pad


def make_icon():
    sheet = Image.open(IDLE_SHEET).convert("RGBA")
    cell = sheet.width // IDLE_GRID, sheet.height // IDLE_GRID
    frame = sheet.crop((0, 0, cell[0], cell[1]))
    box = frame.getbbox()
    if box is None:
        fail(f"{IDLE_SHEET} frame 0 is empty")
    frame = frame.crop(box)
    name, size, margin = ICON
    frame.thumbnail((size - 2 * margin, size - 2 * margin), Image.LANCZOS)
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    canvas.alpha_composite(frame, ((size - frame.width) // 2, (size - frame.height) // 2))
    return name, canvas


def make_shine():
    name, width, height, sigma = SHINE
    x = np.arange(width) - (width - 1) / 2
    across = np.exp(-(x ** 2) / (2 * sigma ** 2))
    alpha = (np.tile(across, (height, 1)) * 255).astype(np.uint8)
    out = np.full((height, width, 4), 255, np.uint8)
    out[..., 3] = alpha
    return name, Image.fromarray(out, "RGBA")


def main():
    built = {}
    for src, (name, width, height) in PIECES.items():
        built[name] = fit(load(os.path.join(SRC, src)), width, height)
        print(f"{name}: shape ends (left, right, bottom, top) {ends(built[name])}")
    for face, (name, top, bottom) in BASES.items():
        built[name] = make_base(built[face], top, bottom)
    pads = {}
    for shape, (name, radius) in SHADOWS.items():
        built[name], pads[name] = make_shadow(built[shape], radius)
    icon_name, icon = make_icon()
    built[icon_name] = icon
    shine_name, shine = make_shine()
    built[shine_name] = shine

    for name, im in built.items():
        path = os.path.join(OUT, f"{name}.png")
        im.save(path, optimize=True)
        extra = f", shadow pad {pads[name]}" if name in pads else ""
        print(f"{path}: {im.width}x{im.height}{extra}")


main()
