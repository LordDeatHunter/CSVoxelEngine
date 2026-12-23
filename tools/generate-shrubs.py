"""Draw the 32px bush, creosote and dry scrub tiles at native resolution."""
from pathlib import Path

from PIL import Image, ImageColor, ImageDraw

OUT = Path(__file__).resolve().parents[1] / "OpenGLTest/assets/textures/blocks"
GREEN = ["#263f32", "#31553a", "#426939", "#57803d", "#719844", "#91ae54", "#b1c568"]
OLIVE = ["#3f462a", "#52592f", "#68703b", "#808644", "#989e53", "#adb566", "#c8c97f"]
BARK = ["#50372a", "#715037", "#906a47", "#af8759", "#cfa976", "#e7c696"]
GOLD = ["#a16332", "#ce8b37", "#ecb947", "#ffdf82"]


def stamp(img, palette, x, y, rows, flip=False, shade=0):
    for j, row in enumerate(rows):
        for i, c in enumerate(row[::-1] if flip else row):
            if c != "." and 0 <= x+i < 32 and 0 <= y+j < 32:
                img.putpixel((x+i, y+j), ImageColor.getrgb(palette[min(len(palette)-1, max(0, int(c)+shade))]))


def tinted(img, name, palette):
    """Match the biome gain's reference gray without merging adjacent paint shades."""
    colors = [tuple(bytes.fromhex(c[1:])) + (255,) for c in palette]
    values = {c: 54 + 15*i for i, c in enumerate(colors)}
    visible = [values[c] for c in img.get_flattened_data() if c[3]]
    shift = round(98 - sum(visible) / len(visible))
    gray = Image.new("RGBA", img.size)
    gray.putdata([((values[c] + shift,) * 3 + (255,)) if c[3] else (0, 0, 0, 0)
                  for c in img.get_flattened_data()])
    gray.save(OUT / (name + "_textureless.png"))


def leaves():
    # Broad leaves overlap in fans, with one light edge and a shadow under each tip.
    fan = ["...45....", "..453..34", "..343.453", "43.22343.", "3542222..",
           ".3431143.", "..214543.", "...1332..", "....1...."]
    curl = ["..4554.", ".45332.", "3432.34", "22.3543", ".23232.", "..121..", "...1..."]
    tip = ["...45", ".4543", "3432.", "232..", ".1..."]
    img = Image.new("RGBA", (32, 32))
    d = ImageDraw.Draw(img)
    d.polygon([(2,15),(5,10),(10,9),(12,5),(21,5),(23,10),(28,12),(29,20),
               (24,26),(17,28),(8,26),(2,21)], GREEN[1])
    for x, y, flip in [(2,13,0),(9,6,1),(16,4,0),(23,9,1),(4,20,1),
                       (12,21,0),(20,20,0),(17,13,1),(8,12,0)]:
        stamp(img, GREEN, x,y,fan,flip,-2)
    for x,y,flip,shade in [(0,16,1,-1),(5,21,0,-1),(13,22,1,-1),(22,18,1,0),
                           (9,15,0,0),(16,14,1,0),(1,9,0,0),(23,10,0,0),
                           (6,6,1,0),(17,5,0,1),(11,1,1,1)]:
        stamp(img, GREEN, x,y,fan,flip,shade)
    for x,y,flip,shade in [(2,19,1,-1),(11,21,0,0),(21,23,1,-1),(5,13,1,0),
                           (18,11,0,0),(24,14,1,1),(10,9,0,1),(16,18,1,0),(13,5,1,1)]:
        stamp(img,GREEN,x,y,curl,flip,shade)
    for x,y,flip in [(6,4,1),(21,3,0),(13,15,1),(0,13,1),(20,16,0),(8,19,1)]:
        stamp(img,GREEN,x,y,tip,flip)
    spray = Image.new("RGBA", (32, 32))
    for x,y,flip in [(7,14,1),(12,10,0),(15,17,0),(4,15,0),(19,11,1),(11,20,1)]:
        stamp(spray,GREEN,x,y,fan,flip,-2)
    for x,y,flip,shade in [(11,21,1,-2),(5,17,1,-1),(17,16,0,-1),(13,13,0,-1),
                           (2,12,0,0),(20,12,1,0),(8,11,1,0),(16,7,0,0),(10,5,1,1)]:
        stamp(spray,GREEN,x,y,fan,flip,shade)
    for x,y,flip,shade in [(8,19,0,-1),(14,17,1,0),(21,15,1,0),(6,10,1,1),(11,13,0,1),(17,9,1,1)]:
        stamp(spray,GREEN,x,y,curl,flip,shade)
    stamp(spray,GREEN,23,9,tip)
    stamp(spray,GREEN,10,4,tip,True)
    tinted(spray, "bush_spray", GREEN)
    d.line([(14,31),(15,28),(15,26)],GREEN[1],2)
    d.line([(16,31),(16,28),(19,25)],GREEN[2])
    img.save(OUT / "bush.png")
    tinted(img, "bush", GREEN)


def twig(img, points, width):
    d = ImageDraw.Draw(img)
    d.line(points, BARK[0], width, joint="curve")
    d.line(points, BARK[2], max(1,width-1))
    for (x,y),(u,v) in zip(points,points[1:]):
        d.line([(x-1,y-1), (u-1,v)], BARK[3] if width > 1 else BARK[2])
    d.point(points[-1], BARK[5])


def dry():
    img = Image.new("RGBA",(32,32))
    for points in [[(11,22),(11,17),(8,15),(8,10)], [(8,20),(4,19),(3,16)],
                   [(16,17),(13,12),(10,11),(9,8)], [(20,22),(19,18),(21,14)],
                   [(24,18),(25,13),(24,10)], [(14,13),(16,10),(16,6)]]:
        twig(img,points,1)
    twig(img,[(16,31),(15,26),(10,24),(7,19),(5,18),(5,14)],2)
    twig(img,[(16,29),(18,25),(23,22),(24,18),(28,16),(29,12)],2)
    twig(img,[(15,31),(16,27),(15,23),(16,19),(14,14),(14,10)],3)
    twig(img,[(16,20),(17,16),(20,12),(20,8),(22,6)],2)
    for x,y,flip in [(7,13,1),(20,10,0),(26,17,0),(13,17,1),(11,24,0),(17,24,1)]:
        stamp(img,BARK,x,y,[".43","32.","1.."],flip)
    stamp(img,BARK,11,27,["...321....","..32321...",".32123221.","3211021132","1...01...1"])
    img.save(OUT / "dead_shrub.png")
    tinted(img, "dead_shrub", BARK)


def desert():
    img = Image.new("RGBA",(32,32))
    for end in [(5,16),(10,12),(16,8),(22,12),(27,17)]:
        x,y = end
        twig(img, [(16,31),(x//4+12,26),(x,21),(x,y)],2)
    sprays = ["...43..", "34.32.4", "23.2143", ".32132.", "4.212.3", "3411232", ".32121.", "...1..."]
    bud = [".3.","323",".10"]
    for x,y,light in [(2,15,-1),(6,11,0),(14,6,1),(20,10,0),(23,15,-1),
                      (9,9,1),(16,12,-1),(6,18,-1),(19,18,-1),(11,14,0),
                      (0,18,0),(7,16,1),(24,16,1),(15,18,1),(12,20,0)]:
        stamp(img,OLIVE,x,y,sprays,x%2,light)
    for x,y in [(6,14),(16,7),(21,15),(12,18)]:
        stamp(img,GOLD,x,y,bud)
    img.save(OUT / "desert_shrub.png")


if __name__ == "__main__":
    leaves()
    dry()
    desert()
