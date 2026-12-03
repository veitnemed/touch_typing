"""Rebuild the six Windows sticker-board wallpapers from the bundled art and fonts.

Run with Python 3 and Pillow. No network or generated random assets are required.
"""
from functools import lru_cache
from pathlib import Path
import math
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageOps

ARCADE = Path(__file__).resolve().parents[1]
FONTS = ARCADE.parent / "fonts"
SIZE = (1536, 864)
SHEET = Image.open(ARCADE / "underground.png").convert("RGBA")
PAPER = "#cbbfa9"
MILK = "#ddd3b9"
INK = "#27232a"
LAVENDER = "#a096c6"
ICE = "#8eaab8"
RUST = "#ce886c"
OCHRE = "#d1aa68"
PALE = "#c0adbe"


@lru_cache(maxsize=60)
def face(size, style="bold"):
    file = {"bold": "Roboto-Bold.ttf", "body": "Roboto-Regular.ttf", "pixel": "PixelifySans.ttf"}[style]
    return ImageFont.truetype(str(FONTS / file), size)


def lettering(im, xy, text, size, ink=INK, style="bold", anchor="mm", limit=None):
    f = face(size, style)
    while limit and f.getlength(text) > limit and size > 7:
        size -= 1
        f = face(size, style)
    ImageDraw.Draw(im).text(xy, text, font=f, fill=ink, anchor=anchor)


def stock_mask(w, h, kind="tear"):
    mask = Image.new("L", (w, h))
    d = ImageDraw.Draw(mask)
    if kind == "round":
        d.ellipse((1, 1, w-2, h-2), fill=255)
    elif kind == "ticket":
        d.rounded_rectangle((1, 1, w-2, h-2), 5, fill=255)
        for x in [0,w]:
            d.ellipse((x-8,h//2-8,x+8,h//2+8), fill=0)
    elif kind == "square":
        d.rounded_rectangle((1,1,w-2,h-2),3,fill=255)
    else:
        rng = random.Random(w*31+h)
        top = [(x, rng.randrange(1,5)) for x in range(0,w,8)]
        bottom = [(x, h-rng.randrange(2,7)) for x in range(w,0,-8)]
        d.polygon(top+[(w-2,2),(w-2,h-5)]+bottom+[(0,h-4)], fill=255)
    return mask


def paper(w, h, tint=PAPER, kind="tear"):
    im = Image.new("RGBA",(w,h),tint)
    im.putalpha(stock_mask(w,h,kind))
    return im


def sprite(index, w, h, ink=None):
    x,y=index%8*96,index//8*96
    pic=SHEET.crop((x,y,x+96,y+96))
    alpha=pic.getchannel("A").point(lambda a: 255 if a>112 else 0)
    crop=alpha.getbbox()
    alpha=alpha.crop(crop); pic=pic.crop(crop)
    ratio=min(w/pic.width,h/pic.height)
    target=tuple(max(1,round(n*ratio)) for n in pic.size)
    alpha=alpha.resize(target,Image.Resampling.NEAREST)
    value=ImageOps.grayscale(pic).point(lambda lum: round(lum/43)*42)
    screened=ImageOps.colorize(value, "#2a2731", MILK, mid=ink or "#9c90aa", midpoint=147)
    color=Image.blend(screened,pic.convert("RGB"),.26 if ink else .4)
    pic=color.resize(target,Image.Resampling.NEAREST).convert("RGBA")
    pic.putalpha(alpha)
    return pic


def at(im,pic,cx,cy):
    im.alpha_composite(pic,(round(cx-pic.width/2),round(cy-pic.height/2)))


def badge(index, w, h, tint, name="", ring=False):
    """Ink-on-paper die cut following the art, not a rectangular icon tile."""
    raw=sprite(index,w-18,h-(33 if name else 16),tint)
    layer=Image.new("RGBA",(w,h))
    at(layer,raw,w/2,(h-20 if name else h)/2)
    if name:
        lettering(layer,(w/2,h-15),name,19,INK,"bold",limit=w-13)
    stroke=layer.getchannel("A").filter(ImageFilter.MaxFilter(11))
    plate=Image.new("RGBA",layer.size,MILK)
    plate.putalpha(stroke)
    plate.alpha_composite(layer)
    return plate


def tape(w, color="#b4a07c"):
    height=21
    mask=stock_mask(w,height)
    q=Image.new("RGBA",(w,height),color)
    q.putalpha(mask.point(lambda a:int(a*.66)))
    d=ImageDraw.Draw(q)
    for x in range(3,w-2,4): d.line((x,4,x+2,height-4),fill=(255,238,200,30),width=1)
    return q


def label(w, h, title, tint, note="", kind="ticket", size=None, dark=INK):
    q=paper(w,h,tint,kind); d=ImageDraw.Draw(q)
    if note:
        lettering(q,(15,13),note,10,dark,"pixel","lm",w-43)
        d.line((15,22,w-20,22),fill=dark,width=1)
    lettering(q,(w*.48,h*.65 if note else h*.50),title,size or int(h*.72),dark,"bold",limit=w-31)
    if kind=="ticket":
        for yy in range(5,h-3,6): d.line((w-13,yy,w-13,yy+2),fill=dark)
    return q


def zine(issue):
    w,h=(174,190) if issue=="2600" else (160,127)
    backing=paper(w,h,MILK if issue=="2600" else LAVENDER,"square")
    d=ImageDraw.Draw(backing)
    d.rectangle((6,5,w-7,h-8),outline=INK,width=2)
    if issue=="2600":
        lettering(backing,(w/2,36),"2600",54,INK,limit=w-17)
        d.rectangle((12,66,w-13,81),fill=INK)
        lettering(backing,(w/2,73),"THE HACKER QUARTERLY",10,MILK,limit=w-29)
        # A two-ink, offset-printed crop of a telephone dial.
        d.rectangle((13,86,w-14,h-27),fill="#8e6269")
        for r in range(44,0,-5):
            d.ellipse((w/2-r,128-r,w/2+r,128+r),outline=INK if r%2==0 else MILK,width=2)
        for a in range(8):
            angle=math.radians(30+a*39)
            cx=w/2+math.cos(angle)*31; cy=128+math.sin(angle)*31
            d.ellipse((cx-4,cy-4,cx+4,cy+4),fill=MILK)
        lettering(backing,(13,h-17),"VOL. 19   /   PRINT EDITION",9,INK,"pixel","lm")
    else:
        lettering(backing,(w/2,28),"PHRACK",36,INK,limit=w-19)
        d.line((11,50,w-12,50),fill=INK,width=3)
        for i in range(4):
            length=[107,126,83,98][i]
            d.line((13,60+i*7,13+length,60+i*7),fill=INK,width=2)
        lettering(backing,(12,105),"P H I L E S",13,INK,"pixel","lm")
        lettering(backing,(w-12,105),".TXT",12,INK,"pixel","rm")
    return backing


def medal(index,diam,ink,tag):
    b=paper(diam,diam,PAPER,"round"); d=ImageDraw.Draw(b)
    d.ellipse((5,5,diam-6,diam-6),fill=ink,outline=INK,width=2)
    d.arc((10,10,diam-11,diam-11),15,166,fill=PAPER,width=2)
    at(b,sprite(index,int(diam*.65),int(diam*.57),ink),diam/2,diam*.43)
    lettering(b,(diam/2,diam*.79),tag,int(diam*.14),INK,limit=diam*.74)
    return b


def con_pass():
    w,h=115,149
    b=paper(w,h,ICE,"square"); d=ImageDraw.Draw(b)
    d.rounded_rectangle((w//2-12,8,w//2+12,14),radius=3,fill=INK)
    d.rectangle((7,21,w-8,43),fill=INK)
    lettering(b,(w/2,32),"DEF CON",20,MILK,limit=w-22)
    at(b,sprite(3,74,63,ICE),w/2,80)
    for k in range(35):
        xx=11+k*2
        if k%4!=0: d.line((xx,116,xx,130),fill=INK,width=1+(k%3==0))
    lettering(b,(w/2,138),"ATTENDEE",9,INK,"pixel")
    return b


def cassette():
    w,h=167,102; b=paper(w,h,LAVENDER,"square"); d=ImageDraw.Draw(b)
    d.rounded_rectangle((4,4,w-5,h-5),8,outline=INK,width=3)
    d.rectangle((12,11,w-13,40),fill=MILK)
    lettering(b,(w/2,25),"ZERO COOL",23,INK)
    d.rounded_rectangle((19,48,w-20,73),10,fill=INK)
    for xx in (45,119):
        d.ellipse((xx-9,51,xx+9,69),fill=PAPER)
        d.ellipse((xx-4,56,xx+4,64),fill=INK)
    for xx in (12,w-13):
        for yy in (12,h-13): d.ellipse((xx-2,yy-2,xx+2,yy+2),fill=INK)
    lettering(b,(w/2,88),"SIDE A   /   1995",10,INK,"pixel")
    return b


def konami():
    b=paper(152,64,PAPER,"ticket")
    d=ImageDraw.Draw(b)
    lettering(b,(13,12),"KONAMI",10,INK,"pixel","lm")
    for i,angle in enumerate([0,0,180,180,-90,90,-90,90]):
        a=Image.new("RGBA",(13,16)); v=ImageDraw.Draw(a)
        v.line((6,2,6,12),fill=INK,width=2); v.line([(2,7),(6,2),(10,7)],fill=INK,width=2)
        b.alpha_composite(a.rotate(-angle), (12+i*13,23))
    lettering(b,(116,49),"B A",15,INK)
    return b


def square_life():
    w=75; b=paper(w,w,INK,"square"); d=ImageDraw.Draw(b)
    for y,row in enumerate(("010","001","111")):
        for x,k in enumerate(row):
            l,t=14+x*16,9+y*16
            d.rectangle((l,t,l+12,t+12),fill=LAVENDER if k=="1" else "#443b4b")
    lettering(b,(w/2,63),"LIFE",11,MILK,"pixel")
    return b


def wars():
    w,h=119,112; b=paper(w,h,ICE,"square"); d=ImageDraw.Draw(b)
    lettering(b,(12,12),"WOPR",15,INK,"pixel","lm")
    for k in (1,2):
        x=24+k*22; y=24+k*22
        d.line((x,24,x,90),fill=INK,width=2); d.line((24,y,90,y),fill=INK,width=2)
    for y,row in enumerate(("XO.","OX.","..O")):
        for x,v in enumerate(row):
            xx,yy=27+x*22,27+y*22
            if v=="O": d.ellipse((xx,yy,xx+14,yy+14),outline=INK,width=2)
            if v=="X":
                d.line((xx,yy,xx+13,yy+13),fill=INK,width=2)
                d.line((xx+13,yy,xx,yy+13),fill=INK,width=2)
    lettering(b,(w/2,101),"TIC-TAC-TOE",9,INK,"pixel")
    return b


def branch():
    b=paper(113,64,INK,"tear"); d=ImageDraw.Draw(b)
    d.line([(15,44),(15,19),(31,31),(40,22)],fill=RUST,width=3)
    for x,y in [(15,44),(15,19),(40,22)]: d.ellipse((x-3,y-3,x+3,y+3),fill=RUST)
    lettering(b,(72,34),"git",29,MILK)
    return b


def placed(wall, sticker, x, y, angle, taped=False):
    # A shallow physical shadow and worn ink make separately printed stock look related.
    rng=random.Random(x*541+y)
    q=sticker.copy(); d=ImageDraw.Draw(q)
    for _ in range(q.width*q.height//80):
        a,b=rng.randrange(q.width),rng.randrange(q.height)
        col=q.getpixel((a,b))
        if col[3]>230:
            amount=rng.choice((-17,-9,10,16))
            d.point((a,b), fill=tuple(max(0,min(255,c+amount)) for c in col[:3])+(col[3],))
    if taped:
        w=q.width+18; h=q.height+16
        staged=Image.new("RGBA",(w,h)); at(staged,q,w/2,h/2+2)
        at(staged,tape(min(52,q.width//2)).rotate(6,Image.Resampling.BICUBIC,expand=True),w*.52,12)
        q=staged
    q=q.rotate(angle,Image.Resampling.BICUBIC,expand=True)
    pos=(int(x-q.width/2),int(y-q.height/2))
    shadow=Image.new("RGBA",q.size,(0,0,0,255))
    shadow.putalpha(q.getchannel("A").filter(ImageFilter.GaussianBlur(2)).point(lambda a:int(a*.62)))
    wall.alpha_composite(shadow,(pos[0]+2,pos[1]+4))
    wall.alpha_composite(q,pos)


@lru_cache(maxsize=1)
def graphite():
    rng=random.Random(14422)
    # Grained black coated board. An indexed noise tile keeps exported files compact.
    tile=Image.new("L",(251,241))
    tile.putdata([rng.choices((7,9,10,11,12,14,16),weights=(1,3,7,9,5,2,1))[0] for _ in range(tile.width*tile.height)])
    tile=ImageOps.colorize(tile,black=(5,4,8),white=(174,177,188))
    board=Image.new("RGB",SIZE)
    for y in range(0,SIZE[1],tile.height):
        for x in range(0,SIZE[0],tile.width): board.paste(tile,(x,y))
    board=board.convert("RGBA")
    d=ImageDraw.Draw(board)
    for _ in range(280):
        x=rng.randrange(SIZE[0]); y=rng.randrange(SIZE[1])
        d.line((x,y,x+rng.choice([1,1,2,3]),y),fill=(26,26,31,255))
    return board


def draw_wall(name):
    wall=graphite().copy()
    def add(s,x,y,angle=0,tape=False): placed(wall,s,x,y,angle,tape)
    if name=="network":
        add(label(154,49,"I2P",ICE,"ROUTING MAP   //   02"),172,713,6,True)
        add(badge(0,128,157,LAVENDER,"Tor"),81,755,11)
        add(badge(4,100,81,OCHRE),186,808,-8)
        add(label(144,44,"#IRC",LAVENDER,"CHANNEL LOG"),282,842,-4)
        add(medal(2,94,ICE,"c-base"),1459,99,-12)
        add(con_pass(),1448,733,-12,True)
        add(label(145,55,"EFF","#c67e84","ELECTRONIC FRONTIER"),1370,813,4)
        add(tape(56),1509,805,21)
    elif name=="press":
        add(zine("2600"),111,724,9,True)
        add(label(118,35,".NFO",ICE),215,806,-7)
        add(zine("PHRACK"),1424,756,-11,True)
        add(badge(9,115,98,OCHRE,"418"),1332,816,8)
        add(badge(10,95,85,LAVENDER),1505,822,8)
        add(badge(8,118,101,ICE,"RFC 1149"),1470,186,-10)
    elif name=="keys":
        add(label(132,49,"tmux",ICE,"SESSION   /   03"),151,787,14)
        add(badge(11,170,157,ICE,"KALI"),87,715,9)
        add(konami(),244,832,-6)
        add(medal(12,101,LAVENDER,"Vim"),1458,731,-9)
        add(badge(13,143,124,PALE,"Emacs"),1393,812,12)
        add(label(138,48,"LAN PARTY",OCHRE,"ADMIT   ONE"),1460,73,-9,True)
    elif name=="lesson":
        add(wars(),70,780,13,True)
        add(badge(16,190,102,ICE,"TRON"),158,727,-7)
        add(square_life(),208,816,-11)
        add(label(111,38,"Winamp",OCHRE),304,843,-4)
        add(badge(18,110,110,LAVENDER),1463,320,-8)
        add(badge(19,122,110,OCHRE,"DEBUG"),1479,797,-10)
        # Rabbit is a live overlay only, centered at (0.90W, 0.88H).
    elif name=="result":
        add(badge(20,146,164,ICE,"Linux"),92,749,10)
        add(branch(),189,801,-8)
        add(badge(21,101,123,RUST,"BSD"),1469,86,-7)
        add(badge(22,146,131,OCHRE,"OpenBSD"),1438,747,-10)
        add(medal(23,87,PALE,"debian"),1350,816,8)
        add(badge(15,77,78,LAVENDER),1513,834,6)
    elif name=="archive":
        add(badge(25,168,144,OCHRE,"PGP"),111,741,8)
        add(label(121,56,"99 / 00",PALE,"Y2K   ■   ARCHIVE"),201,802,-6,True)
        add(label(110,40,"CD-R",ICE,"700 MB"),298,845,-3)
        add(label(145,60,"DEADBEEF",ICE,"0x  /  HEX"),1444,94,-8,True)
        add(cassette(),1430,727,-11)
        add(label(98,69,"42",OCHRE,"DON'T PANIC"),1349,805,7)
    else:
        raise ValueError(name)
    return wall.convert("RGB")


if __name__=="__main__":
    for scene in ("network","press","keys","lesson","result","archive"):
        path=ARCADE/("wall-"+scene+".png")
        draw_wall(scene).save(path,optimize=True)
        print(path.name,flush=True)
