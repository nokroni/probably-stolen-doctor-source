"""Redraw the ImageGen gantry concept on the ward's pixel grid from original geometry."""
from pathlib import Path

from PIL import Image, ImageDraw


INK = '#223331'
SHADOW = '#334442'
FRONT = '#50655d'
PLANE = '#819489'
EDGE = '#a1ada0'
STEEL = '#6b7d73'
RUBBER = '#283a39'
OCHRE = '#ce9c54'
TEAL = '#78b296'


def gantry():
    image = Image.new('RGBA', (80, 44))
    draw = ImageDraw.Draw(image)
    draw.polygon([(0, 15), (5, 8), (12, 4), (29, 4), (33, 2), (47, 2),
                  (51, 4), (67, 4), (74, 7), (79, 13), (79, 40), (75, 43),
                  (67, 43), (64, 40), (64, 23), (60, 20), (19, 20), (15, 24),
                  (15, 41), (12, 43), (3, 43), (0, 40)], fill=INK)

    # Both rail clamps have an exposed top edge and a recessed side face.
    draw.polygon([(2, 20), (13, 20), (13, 34), (10, 36), (3, 36), (2, 34)], fill=FRONT)
    draw.polygon([(4, 23), (10, 23), (10, 33), (4, 33)], fill=STEEL)
    draw.polygon([(10, 22), (14, 25), (14, 35), (10, 37)], fill=SHADOW)
    draw.polygon([(1, 37), (5, 34), (11, 34), (14, 36), (14, 40), (2, 40)], fill=STEEL)
    draw.line([(3, 38), (11, 38), (13, 36)], fill=PLANE)
    draw.rectangle((3, 40, 11, 42), fill=RUBBER)

    draw.polygon([(67, 22), (75, 19), (78, 17), (78, 35), (76, 37), (67, 37)], fill=FRONT)
    draw.polygon([(69, 24), (73, 24), (73, 33), (69, 34)], fill=STEEL)
    draw.polygon([(75, 20), (78, 18), (78, 35), (75, 36)], fill=SHADOW)
    draw.polygon([(65, 37), (68, 34), (75, 34), (78, 36), (78, 39), (75, 41), (66, 41)], fill=STEEL)
    draw.line([(66, 38), (74, 38), (77, 36)], fill=PLANE)
    draw.rectangle((68, 41, 75, 42), fill=RUBBER)

    # A sloped crown catches light above the darker bridge fascia.
    draw.polygon([(1, 15), (6, 9), (12, 5), (65, 5), (72, 8), (76, 12),
                  (70, 16), (9, 16)], fill=PLANE)
    draw.line([(6, 11), (13, 6), (28, 6)], fill=EDGE)
    draw.line([(52, 6), (65, 6), (71, 9)], fill=EDGE)
    draw.polygon([(2, 16), (9, 14), (70, 14), (69, 21), (61, 22), (17, 22),
                  (13, 24), (2, 24)], fill=FRONT)
    draw.polygon([(70, 14), (76, 11), (78, 14), (78, 20), (75, 22), (69, 23)], fill=SHADOW)
    draw.line([(5, 20), (16, 20), (20, 17), (28, 17)], fill=OCHRE)
    draw.line([(52, 17), (61, 17), (65, 20), (70, 20)], fill=OCHRE)
    for x in (8, 11, 14):
        draw.line([(x, 16), (x + 1, 18)], fill=SHADOW)
    draw.rectangle((61, 14, 67, 17), fill=INK)
    draw.line([(62, 15), (65, 15)], fill=TEAL)

    # The motor cover and sleeve are fixed. The plunger lives in its own cell.
    draw.polygon([(29, 8), (34, 3), (45, 3), (50, 7), (51, 14), (48, 18),
                  (46, 19), (46, 23), (33, 23), (33, 19), (29, 16)], fill=INK)
    draw.polygon([(31, 8), (35, 4), (44, 4), (48, 7), (46, 11), (32, 11)], fill=PLANE)
    draw.line([(34, 6), (36, 5), (43, 5)], fill=EDGE)
    draw.polygon([(31, 12), (46, 12), (49, 9), (49, 14), (46, 17), (32, 17)], fill=STEEL)
    draw.rectangle((35, 18, 44, 21), fill=SHADOW)
    draw.line([(36, 18), (43, 18)], fill=EDGE)
    draw.point((34, 14), fill=INK)
    draw.point((46, 14), fill=INK)
    return image


def plunger():
    image = Image.new('RGBA', (22, 32))
    draw = ImageDraw.Draw(image)
    draw.polygon([(7, 2), (14, 2), (16, 5), (16, 20), (15, 23), (18, 24),
                  (21, 27), (20, 29), (16, 31), (5, 31), (1, 29), (0, 27),
                  (3, 24), (6, 23), (5, 21), (5, 5)], fill=INK)
    draw.rectangle((7, 4, 14, 21), fill=STEEL)
    draw.rectangle((8, 4, 10, 20), fill=EDGE)
    draw.rectangle((13, 5, 15, 20), fill=FRONT)
    draw.rectangle((7, 19, 14, 23), fill=SHADOW)
    draw.line([(8, 21), (13, 21)], fill=EDGE)
    draw.polygon([(3, 25), (7, 23), (14, 23), (18, 25), (19, 27), (15, 29),
                  (6, 29), (2, 27)], fill=STEEL)
    draw.line([(3, 26), (6, 27), (15, 27), (18, 26)], fill=EDGE)
    draw.line([(6, 29), (15, 29)], fill=RUBBER)
    return image


if __name__ == '__main__':
    atlas = Image.new('RGBA', (104, 48))
    atlas.paste(gantry(), (0, 0))
    atlas.paste(plunger(), (82, 0))
    root = Path(__file__).resolve().parents[2]
    atlas.save(root / 'packaging/Textures/doctor_ward_compressor_fitted.png')
