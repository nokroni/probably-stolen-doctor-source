"""Redraw the portable ECMO console at the inventory and bedside pixel scales."""

from pathlib import Path

from PIL import Image, ImageDraw


TEXTURES = Path(__file__).resolve().parents[1] / "packaging" / "Textures"
INK, SIDE, DARK = "#283334", "#3e5451", "#46504b"
FRONT, TOP, EDGE = "#92937b", "#a9a995", "#bbbca5"
SCREEN, LIGHT, AMBER = "#283b36", "#d8d5bc", "#c49851"
RED, RED_LIT, RETURN = "#794645", "#a45c51", "#615c72"


def panel():
    image = Image.new("RGBA", (52, 31), FRONT)
    d = ImageDraw.Draw(image)
    d.line((0, 0, 51, 0), fill=EDGE)
    d.rectangle((3, 4, 18, 13), fill=DARK)
    d.rectangle((4, 5, 17, 12), fill=SCREEN)
    for x, height in ((6, 2), (9, 3), (12, 4)):
        d.rectangle((x, 11-height, x+1, 11), fill=AMBER)
    # Small stamped Ashvin A, without a printed word competing with the vital signs.
    d.line([(21, 9), (23, 5), (25, 9)], fill=DARK)
    d.point((23, 8), fill=DARK)
    hot = [(25, 19), (29, 16), (31, 7), (34, 4), (39, 4), (42, 8)]
    cold = [(24, 24), (29, 28), (39, 28), (43, 24)]
    for tube, shade in ((hot, RED), (cold, RETURN)):
        d.line(tube, fill=INK, width=4)
        d.line(tube, fill=shade, width=2)
    d.line([(31, 7), (34, 4), (38, 4)], fill=RED_LIT)
    d.ellipse((13, 12, 29, 28), fill=DARK, outline=INK)
    d.ellipse((15, 14, 27, 26), fill=TOP, outline=EDGE)
    d.ellipse((17, 16, 25, 24), fill=SIDE)
    d.rectangle((20, 18, 22, 22), fill=FRONT)
    d.rectangle((38, 9, 47, 24), fill=DARK)
    d.rectangle((39, 10, 46, 23), fill=TOP)
    d.rectangle((40, 11, 42, 22), fill=LIGHT)
    d.line((45, 11, 45, 22), fill=FRONT)
    for y in (9, 23):
        d.rectangle((37, y, 48, y+1), fill=EDGE, outline=DARK)
    d.line((2, 29, 50, 29), fill=TOP)
    return image


def place_front(image, face, point, across, down):
    # Inverse affine map takes the square front panel into the front face of the ward camera.
    a, b = across[0]/face.width, down[0]/face.height
    c, d = across[1]/face.width, down[1]/face.height
    determinant = a*d - b*c
    x, y = point
    inverse = (d/determinant, -b/determinant, (b*y-d*x)/determinant,
               -c/determinant, a/determinant, (c*x-a*y)/determinant)
    image.alpha_composite(face.transform(image.size, Image.Transform.AFFINE, inverse, Image.Resampling.NEAREST))


def inventory(face):
    image = Image.new("RGBA", (64, 48))
    d = ImageDraw.Draw(image)
    for x in (7, 48):
        d.rectangle((x, 40, x+5, 45), fill=INK)
    d.polygon([(2, 13), (9, 6), (60, 6), (62, 9), (60, 38), (54, 43), (2, 43)], fill=INK)
    d.polygon([(4, 12), (10, 7), (59, 7), (54, 12)], fill=TOP)
    d.polygon([(55, 14), (61, 9), (59, 37), (55, 41)], fill=SIDE)
    for y in (20, 23, 26):
        d.line((57, y, 59, y-2), fill=INK)
    image.alpha_composite(face, (3, 12))
    d.line([(19, 9), (19, 5), (22, 2), (40, 2), (43, 4), (43, 9)], fill=INK, width=3)
    d.line([(20, 7), (20, 5), (23, 3), (40, 3)], fill=FRONT)
    return image


def bedside(face):
    image = Image.new("RGBA", (92, 66))
    d = ImageDraw.Draw(image)
    d.ellipse((10, 39, 80, 62), fill=(30, 40, 39, 66))
    d.ellipse((16, 40, 77, 59), fill=(30, 40, 39, 92))
    d.polygon([(12, 19), (27, 7), (79, 14), (79, 44), (63, 57), (12, 49)], fill=INK)
    d.polygon([(13, 19), (28, 8), (77, 15), (62, 27)], fill=TOP)
    d.line([(17, 18), (29, 10), (72, 16)], fill=EDGE)
    d.polygon([(64, 27), (78, 16), (77, 43), (64, 54)], fill=SIDE)
    for y in (32, 36, 40):
        d.line((67, y, 74, y-6), fill=INK, width=2)
    place_front(image, face, (13, 20), (50, 7), (0, 28))
    d.line([(31, 14), (31, 8), (35, 5), (53, 8), (55, 10), (55, 18)], fill=INK, width=3)
    d.line([(32, 11), (32, 8), (35, 6), (53, 9)], fill=FRONT)
    return image


def table_with_console(face):
    # Match the green enamel top, front rail and casters on the adjacent ward tables.
    cart = Image.new("RGBA", (100, 76))
    d = ImageDraw.Draw(cart)
    d.ellipse((0, 46, 99, 75), fill=(39, 54, 58, 66))
    d.rectangle((9, 45, 90, 65), fill="#455c4b")
    d.rectangle((11, 63, 88, 66), fill="#273b33")
    for x in (7, 85):
        d.rectangle((x, 45, x+7, 67), fill="#3d504c")
        d.line((x, 49, x, 65), fill="#65786a")
        d.rectangle((x+1, 66, x+7, 71), fill="#1b2526")
        d.rectangle((x+2, 71, x+6, 72), fill="#10181a")
    d.rectangle((5, 20, 94, 58), fill="#65786a")
    d.rectangle((5, 58, 94, 60), fill="#1c2a2a")
    d.line((7, 57, 92, 57), fill="#8e9e83")
    cart.alpha_composite(bedside(face), (4, -3))
    return cart


if __name__ == "__main__":
    face = panel()
    item = inventory(face)
    item.save(TEXTURES / "Items/doctor_ecmo_equipment_v2.png")
    icon = Image.new("RGBA", (32, 32))
    icon.alpha_composite(item.resize((32, 24), Image.Resampling.NEAREST), (0, 4))
    icon.save(TEXTURES / "Items/doctor_ecmo.png")
    table_with_console(face).save(TEXTURES / "doctor_ward_ecmo.png")
