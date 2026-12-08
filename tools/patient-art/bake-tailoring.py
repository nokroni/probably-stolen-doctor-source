"""Draw original bedside garment patterns. The only input is the geometry below.

The runtime colours these panels from the portrait in the installed game. Red
identifies anatomy, green identifies fabric, blue records the pixel-art shading.
"""
from pathlib import Path
from PIL import Image, ImageDraw

WIDTH, HEIGHT = 180, 352
JACKET, SHIRT, TROUSERS, BOOT, SKIN, METAL, TRIM, LEATHER = range(1, 9)
STYLES = ("work", "patrol", "coat", "casual", "apron")


def panel(style):
    image = Image.new("RGBA", (WIDTH, HEIGHT))
    ink = ImageDraw.Draw(image)
    section = 3
    side = 1

    def points(coords):
        return [(90 + side*x, y) for x, y in coords]

    def shape(mat, tone, *coords):
        ink.polygon(points(coords), fill=(section, mat, tone, 255))

    def line(mat, tone, coords, width=1):
        ink.line(points(coords), fill=(section, mat, tone, 255), width=width)

    rugged = style in ("work", "patrol")
    for side in (-1, 1):
        section = 10 if side == -1 else 13
        # Hip to heel. The calf tapers inward and the boot turns slightly outward.
        shape(TROUSERS, 72, (-4,65),(32,59),(42,79),(45,106),(43,139),(39,167),(39,188),
              (37,207),(36,237),(32,271),(30,299),(26,318),(7,318),(6,303),
              (2,277),(1,252),(3,230),(3,206),(0,186),(-2,153),(-1,125),(-7,102))
        shape(TROUSERS, 121, (0,77),(34,73),(40,99),(39,133),(34,157),(36,181),(32,199),
              (33,223),(30,250),(27,293),(24,309),(10,307),(7,287),(6,259),(8,233),
              (8,209),(5,191),(4,166),(5,126),(-4,101))
        shape(TROUSERS, 143, (10,88),(26,84),(32,99),(28,119),(21,139),(16,160),
              (11,172),(10,157),(15,123),(12,118))
        shape(TROUSERS, 100, (6,128),(10,146),(8,166),(10,177),(8,188),(16,182),
              (26,177),(33,164),(29,178),(22,186),(17,190),(5,194),(4,188))
        shape(TROUSERS, 148, (10,192),(22,183),(34,179),(30,186),(20,189),(14,196))
        shape(TROUSERS, 98, (8,197),(21,193),(27,192),(18,198),(14,204),(10,211))
        shape(TROUSERS, 141, (21,212),(30,200),(32,213),(29,234),(26,245),(25,266),
              (20,285),(17,277),(20,245))
        line(TROUSERS, 153, [(37,100),(36,139),(32,157)],1)
        line(TROUSERS, 83, [(9,257),(11,280),(14,295),(21,299)],2)
        if rugged:
            shape(TROUSERS, 85, (27,109),(42,104),(41,138),(37,147),(25,146))
            shape(TROUSERS, 132, (28,112),(40,108),(37,139),(33,142),(27,141))
            shape(TROUSERS, 154, (26,107),(41,103),(42,111),(35,115),(27,115))
            line(TROUSERS, 93, [(27,115),(35,116),(41,112)],2)
        if style == "patrol":
            shape(LEATHER, 113, (9,178),(24,172),(32,174),(32,187),(24,198),(15,198),(8,192))
            line(TRIM, 133, [(12,181),(22,176),(29,177)],2)
            line(LEATHER, 90, [(11,187),(23,181),(30,181)],2)
        section = 12 if side == -1 else 15
        shape(BOOT, 74, (6,285),(29,284),(32,299),(32,310),(36,320),(41,327),(44,337),
              (43,345),(35,348),(12,348),(6,345),(5,338),(6,328),(4,319))
        shape(BOOT, 126, (8,287),(27,286),(28,304),(30,314),(35,322),(40,330),(40,338),
              (35,342),(13,342),(8,337),(10,324),(8,314))
        shape(BOOT, 151, (11,311),(23,306),(28,311),(24,314),(16,314))
        shape(BOOT, 149, (12,327),(23,322),(33,324),(37,329),(32,329),(22,327),(14,333))
        line(BOOT, 85, [(8,337),(15,342),(33,343),(41,339)],2)
        if rugged:
            for y in (295,300,305):
                line(TRIM, 140, [(12,y+2),(22,y)],1)
        section = 10 if side == -1 else 13
        shape(TROUSERS, 115, (5,276),(14,283),(27,278),(31,274),(30,289),(24,295),(13,293),(6,290))
        line(TROUSERS, 153, [(9,285),(17,288),(27,284)],2)

    side, section = 1, 3
    hem = {"coat":131, "apron":127, "patrol":62, "casual":73, "work":79}[style]
    if hem < 90:
        shape(TROUSERS, 117, (-42,44),(42,44),(45,83),(40,106),(23,110),(3,125),(-5,123),(-24,112),(-41,107),(-45,83))
        line(TROUSERS, 84, [(0,78),(3,89),(3,106),(-2,113)],2)
        line(TROUSERS, 154, [(-31,79),(-28,88),(-18,96)],1)
        shape(LEATHER, 109, (-44,65),(43,65),(44,74),(29,77),(-31,77),(-44,74))
        shape(METAL, 163, (-7,67),(6,67),(6,74),(-7,74))
        shape(LEATHER, 126, (-4,69),(3,69),(3,72),(-4,72))
    # Panels start above the crop. The drawn cut is continuous through the join.
    shape(JACKET, 109, (-57,0),(57,0),(53,21),(48,41),(48,60),(52,hem-8),
          (48,hem),(22,hem+4),(0,hem-1),(-22,hem+4),(-49,hem),(-52,hem-6),(-48,57),(-49,35))
    for side in (-1,1):
        shape(JACKET, 132, (2,0),(48,0),(46,22),(42,40),(43,57),(48,hem-8),(45,hem-4),
              (25,hem-2),(7,hem-4),(5,hem-19))
        shape(JACKET, 108, (32,8),(46,0),(42,16),(30,24),(37,16))
        shape(JACKET, 148, (11,44),(25,34),(36,31),(32,35),(16,46))
        if style in ("work","patrol","coat"):
            y = min(hem-25,57)
            shape(JACKET, 97, (18,y),(43,y-6),(42,y-1),(22,y+8),(18,y+7))
            line(JACKET, 157, [(18,y-1),(40,y-7)],2)
        if style == "coat":
            line(TRIM, 119, [(7,0),(8,46),(10,86),(12,125)],3)
            shape(JACKET, 91, (27,86),(39,68),(36,90),(44,117),(41,128),(34,121))
        line(JACKET, 82, [(7,hem-4),(23,hem),(45,hem-2)],2)
    side = 1
    if style == "coat":
        shape(SHIRT, 128, (-14,0),(17,0),(15,18),(9,41),(7,81),(12,122),(4,129),
              (-4,127),(-2,83),(-6,44),(-9,21))
        line(SHIRT, 109, [(2,3),(1,43),(4,82),(5,107)],2)
    elif style == "apron":
        shape(SHIRT, 141, (-34,0),(33,0),(37,44),(42,93),(44,124),(18,129),
              (-16,126),(-40,123),(-37,79),(-35,35))
        shape(SHIRT, 116, (-18,54),(20,53),(18,77),(9,82),(-9,82),(-17,78))
        line(SHIRT, 156, [(-17,53),(19,52)],2)
        line(SHIRT, 107, [(24,80),(29,110),(35,119)],2)
    else:
        line(JACKET, 85, [(2,0),(1,20),(4,43),(3,hem-4)],2)
        line(JACKET, 157, [(-1,0),(-2,22),(1,42)],1)
        if style == "patrol":
            shape(LEATHER, 121, (-39,4),(39,4),(36,25),(27,32),(-23,33),(-35,26))
            line(LEATHER, 153, [(-31,23),(-20,28),(23,28),(33,23)],2)
        if style == "work":
            for y in (17,39,61):
                shape(METAL, 132, (5,y),(7,y),(7,y+2),(5,y+2))

    for side in (-1,1):
        section = 5 if side == -1 else 8
        sleeve = SKIN if style=="patrol" else JACKET
        shape(sleeve, 83, (52,0),(84,0),(85,19),(83,35),(81,50),(78,67),(75,78),
              (62,78),(58,71),(57,56),(54,43),(52,29),(49,18))
        shape(sleeve, 132, (55,0),(81,0),(82,17),(79,31),(79,41),(74,62),(72,73),
              (63,73),(61,54),(57,42),(55,28),(52,18))
        shape(sleeve, 149, (66,6),(74,4),(75,12),(70,17),(62,25),(58,26))
        shape(sleeve, 109, (57,30),(66,27),(72,20),(69,28),(58,38))
        shape(sleeve, 148, (67,39),(76,30),(74,41),(70,52),(65,60))
        if sleeve != SKIN:
            shape(JACKET, 93, (59,66),(75,64),(77,69),(75,79),(62,81),(59,76))
            line(JACKET, 155, [(61,69),(74,66)],2)
        section = 6 if side == -1 else 9
        shape(SKIN, 86, (62,77),(73,75),(75,81),(78,88),(77,102),(74,111),
              (70,115),(65,114),(63,110),(62,99),(58,96),(57,90),(59,84))
        shape(SKIN, 132, (63,79),(71,77),(72,82),(75,88),(75,99),(72,108),
              (68,112),(65,108),(64,96),(61,93),(59,89))
        shape(SKIN, 152, (62,84),(67,81),(71,83),(73,88),(71,91),(65,88),(62,90))
        line(SKIN, 106, [(69,96),(70,103),(68,110)],1)
        line(SKIN, 98, [(73,95),(73,102),(71,108)],1)

    # Use distinct anatomical ownership through the pant leg and the coat hem.
    px=image.load()
    for y in range(HEIGHT):
        for x in range(WIDTH):
            site,mat,tone,alpha=px[x,y]
            if site in (10,13) and y>=195: site+=1
            if site==3 and y>=91: site=10 if x<90 else 13
            px[x,y]=site,mat,tone,alpha
    return image


if __name__ == "__main__":
    atlas=Image.new("RGBA",(WIDTH*len(STYLES),HEIGHT))
    for index,style in enumerate(STYLES):
        atlas.paste(panel(style),(WIDTH*index,0))
    atlas.save(Path(__file__).resolve().parents[2]/"packaging/Textures/doctor_ward_tailoring.png",optimize=True)
