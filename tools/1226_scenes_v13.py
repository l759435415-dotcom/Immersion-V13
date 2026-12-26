"""Render the eight original Vista wallpapers from geometry and seeded noise."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter
import math
import random
import numpy as np

OUT = Path(__file__).resolve().parents[1] / "assets"
W, H = 2560, 1440
Y, X = np.mgrid[0:H, 0:W].astype("f")
x, y = X/W, Y/H


def noise(w, h):
    a = rng.random((h, w), dtype="f")
    return np.asarray(Image.fromarray(a).resize((W, H), Image.Resampling.BICUBIC))


def rgb(s):
    return np.array(bytes.fromhex(s).hex() and list(bytes.fromhex(s)), dtype="f")


def ramp(t, *colors):
    t = np.clip(t, 0, 1) * (len(colors)-1)
    return np.stack([np.interp(t, range(len(c)), c) for c in zip(*map(rgb, colors))], -1).astype("f")


def image(a):
    return Image.fromarray(np.clip(a, 0, 255).astype("B"))


def stars(im, n):
    d = ImageDraw.Draw(im, "RGBA")
    for _ in range(n):
        u, v = rand.randrange(W), int(rand.random()**1.6 * H * .62)
        r = min(3, int(rand.expovariate(1.6)))
        if r == 3:
            d.ellipse((u-10, v-10, u+10, v+10), (180, 230, 255, 30))
            d.line((u-8,v,u+8,v),fill=(240,249,255,155),width=1)
            d.line((u,v-11,u,v+11),fill=(240,249,255,155),width=1)
        d.ellipse((u-r,v-r,u+r+1,v+r+1),(242,245,255,rand.randrange(70,245)))


def pine(d, u, v, size, color):
    d.line((u,v,u,v-size), fill=color, width=max(1,int(size*.016)))
    for side in (-1,1):
        for k in range(1,25):
            f = k/28
            w = size * (.013+f*.22) * side * rand.uniform(.48,1.18)
            z = v-size*(1-f)
            d.polygon([(u,z-size*.05),(u+w,z+size*.09),(u+w*.42,z+size*.067),
                       (u+w*.67,z+size*.10),(u,z+size*.06)], fill=color)


def landscape(i, sky, mountains, orb, mode):
    u, v, r = orb
    dist = np.hypot((x-u)*W/H, y-v)
    haze = sum((noise(5*2**k,15*2**k)-.5)/1.65**k for k in range(7))
    a = ramp(y*1.46+haze*.055, *sky)
    if mode == "aurora":
        for j in range(3):
            center = .14+j*.068+.092*np.sin(x*6+j*.5)+.022*np.sin(21*x)+.006*np.cos(51*x)
            band = y-center
            light = np.exp(-abs(band)*np.where(band>0,85,12))
            light *= .36+.37*noise(105,3)+.2*noise(513,2)+.14*np.sin(x*70)
            a += light[...,None]*rgb(["17e1bb","259ddd","61b6a8"][j])
    else:
        tint = "ff8044" if mode in ("sun","sail") else "80baff"
        a += np.exp(-dist*6)[...,None]*rgb(tint)*.65
    a += (np.maximum(0,haze-.08)**1.4)[...,None]*rgb("5584b4")*.7
    clouds = sum((noise(4*2**k,38*2**k)-.5)/1.55**k for k in range(6))
    mask = np.clip((clouds+.09)*3,0,1)*np.clip(y*1.8,0,.84)
    a = a*(1-mask[...,None]*.42)+mask[...,None]*rgb(sky[2])*.55
    im = image(a)
    if mode not in ("sun","sail"):
        stars(im,3400)
    d = ImageDraw.Draw(im,"RGBA")
    U,V,R = int(u*W),int(v*H),int(r*H)
    d.ellipse((U-R,V-R,U+R,V+R),fill="#fff3ce" if mode in ("sun","sail") else "#e6f9ff")
    for _ in range(48):
        z = rand.uniform(-1,1)
        length = R*math.sqrt(1-z*z)
        d.line((U-length,V+R*z,U+length,V+R*z),fill=(168,191,255,30),width=rand.randrange(1,6))
    for _ in range(26):
        z=rand.randrange(330,850)
        left=rand.randrange(-90,W)
        d.polygon([(left,z),(left+rand.randrange(75,440),z-5),(left+90,z+rand.randrange(3,12))],
                  fill=(207,214,255,rand.randrange(10,58)))
    for j,c in enumerate(mountains):
        ridge = np.full(W, .445+j*.047)
        ridge += np.interp(x[0],[0,.22,.48,.63,.79,1],[-.08,.012,.068,.018,-.035,-.155])
        for k in range(9):
            pivots = 12*2**k
            ridge += np.interp(x[0],np.linspace(0,1,pivots),rng.random(pivots)-.5)*.143/(1.8**k)
        ridge = (ridge*H).astype(int)
        d.polygon([(int(q),int(z)) for q,z in enumerate(ridge)]+[(W,H),(0,H)],fill="#"+c)
        if j >= 2:
            for q in range(0,W,rand.randrange(4,9)):
                pine(d,q,int(ridge[q])+8,rand.uniform(8,13)*j,"#"+c)
        if j == 2:
            for q in range(92):
                z=rand.randrange(W)
                h=int(ridge[z])+rand.randrange(2,52)
                d.rectangle((z,h,z+rand.randint(1,4),h+2),fill="#ffdd99")
    base=970
    if mode in ("train","sun"):
        # Railway viaduct and illuminated cars
        ink = "#111833" if mode=="train" else "#361f3b"
        for q in range(-15,W,200):
            for step in range(92):
                height=109-int(math.sqrt(max(0,92**2-step**2)))
                d.line((q+step,792,q+step,792+height),fill=ink,width=2)
                d.line((q-step,792,q-step,792+height),fill=ink,width=2)
            d.rectangle((q+90,792,q+110,base),fill=ink)
        d.rectangle((0,787,W,813),fill=ink)
        for q in range(0,W,12):
            d.line((q,770,q,789),fill=ink,width=2)
        d.line((0,770,W,770),fill=ink,width=3)
        for q in range(0,W,330):
            d.rectangle((q,657,q+5,792),fill=ink)
            d.line((q-17,668,q+29,668),fill=ink,width=5)
            d.arc((q-109,622,q+439,692),53,127,fill=ink,width=2)
        for q in range(1120,2090,164):
            d.rounded_rectangle((q,722,q+161,781),radius=9,fill="#30334b",outline="#ad9198",width=2)
            d.rectangle((q+1,758,q+161,763),fill="#f07447")
            for k in range(8):
                cx=q+7+k*19
                d.rounded_rectangle((cx,733,cx+13,751),radius=2,fill=rand.choice(["#ffe3a6","#ffc87a","#e68c54"]))
                if rand.random()>.5:
                    d.ellipse((cx+4,742,cx+10,751),fill=ink)
            d.rectangle((q+9,779,q+151,786),fill=ink)
        d.ellipse((2100,744,2110,753),fill="#fff5cd")
    if mode=="sail":
        d.polygon([(1550,946),(1710,946),(1680,966),(1580,966)],fill="#172338")
        d.polygon([(1630,738),(1630,938),(1540,938)],fill="#ffe8ce")
        d.polygon([(1638,772),(1715,938),(1638,938)],fill="#ec9970")
    if mode in ("sun","sail","aurora"):
        for k in range(16):
            q,z = rand.randrange(1020,1660),rand.randrange(320,615)
            f=rand.randint(7,23)
            d.line((q-f,z-7,q,z,q+f,z-10),fill="#212239",width=3)
    a = np.asarray(im).astype("f")
    water = noise(50,610)+noise(15,156)*.75-.86
    yy = np.clip((2*base-Y+water*(16+.14*(Y-base))).astype(int),0,base-1)
    xx = np.clip((X+water*44).astype(int),0,W-1)
    t = np.clip((y-.67)*3,0,1)
    a[base:] = (a[yy[base:],xx[base:]]*(.79-.3*t[base:])[...,None]+
                rgb(sky[1])*.14+water[base:,:,None]*18)
    im = image(a)
    d = ImageDraw.Draw(im,"RGBA")
    for _ in range(610):
        q=rand.gauss(U,110)
        z=rand.randrange(base,H)
        d.line((q,z,q+rand.randrange(3,56),z),fill=(255,230,190,rand.randrange(15,120)),width=2)
    for side in [0,1]:
        for _ in range(135):
            n=rand.random()
            q=W*(side+(1 if side==0 else -1)*n*.34)
            z=H-(1-n)**2*320
            d.ellipse((q-87,z,q+87,H+375),fill="#080f22")
            pine(d,q,z+60,rand.uniform(50,540)*(1-n)**1.55,"#080f22")
    return im


def abstract(i):
    if i==5:
        dx,dy=(x-.62)*W/H,y-.43
        r=np.hypot(dx,dy)
        a=ramp(r*1.27,"333563","1e2350","0d1231","050719")
        a+=np.exp(-np.abs(r-.276)*29)[...,None]*rgb("ff9259")
        a+=np.exp(-np.abs(r-.276)*169)[...,None]*rgb("ffebc1")
        a[r<.273]=ramp(r[r<.273]*3.6,"050615","080918","22193b")
        b=dy+dx*.29
        ring=np.hypot(dx,b*7)
        a+=((ring>.36)*(ring<.74)*((r>.276)|(b>0))*(.54+.33*np.sin(ring*240)+.25*np.sin(ring*687)))[...,None]*rgb("f6c3a4")
        im=image(a)
        stars(im,1400)
        return im
    colors=[["050d24","0c518b","20d6cb","e3ffff"],["170d28","613392","ff5d87","ffcd81"],
            ["040717","28257c","7a86ff","b0eaff"]][i-6]
    a=ramp(y*.32,*colors)
    for j in range(6):
        z=.64+.19*np.sin(x*5+j*.8+i)+.114*np.cos(x*7-j*.55)+j*.043-.13*x
        diff=y-z
        intensity=np.exp(-abs(diff)*np.where(diff<0,17,8))
        intensity*=.62+.29*np.sin(x*7+j)+.09*np.cos(diff*280)
        a=a*np.where(diff>0,.33,1)[...,None]+ramp(intensity,*colors)
    return image(a*.72)


if __name__ == "__main__":
    for i in range(1,9):
        rand=random.Random(i+72)
        rng=np.random.default_rng(i+19)
        themes=[
            (["060d31","29397e","9c72bb","ff987a"],["83649a","544487","2e3565","1a2549"],(.658,.319,.096),"train"),
            (["021831","034967","44829c","aecca8"],["537388","335778","163b54","0d243d"],(.285,.29,.035),"aurora"),
            (["321948","ac3959","ff7856","ffde87"],["d46753","903553","582950","361f3b"],(.71,.397,.132),"sun"),
            (["16346e","4b92cd","ffb59c","fff0c9"],["b77986","806487","455880","273c69"],(.579,.36,.063),"sail")]
        scene=landscape(i,*themes[i-1]) if i<=4 else abstract(i)
        grain=rng.normal(0,1.65,(H,W,1)).astype("f")
        image(np.asarray(scene)+grain).save(OUT/f"1226_scene{i}_v1.jpg",quality=94,subsampling=0)
        print(i,flush=True)
