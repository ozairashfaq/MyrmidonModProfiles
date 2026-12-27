"""Draws the program's icon and pictures from scratch. Usage: python3 art.py <work folder> <chrome>
Writes app.ico, camp.png, march.png, shield.png and tavern.png beside the program's sources (tavern.png is cut from the Ko-fi cover, given as a third argument)."""
import math, os, random, subprocess, sys
from helmet import *
from PIL import Image, ImageChops
OUT=os.path.dirname(os.path.dirname(os.path.abspath(__file__))); TMP,CHROME=sys.argv[1:3]; os.makedirs(TMP,exist_ok=True)
R=random.Random(11)
def render(name,w,h,body,scale=2):
    """w x h in window units, drawn at 2x so it stays sharp on a scaled display"""
    f=f'{TMP}/{name}'; open(f+'.html','w').write(f'<style>*{{margin:0}}svg{{display:block}}</style><svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}">{body}</svg>')
    subprocess.run([CHROME,'--headless','--no-sandbox','--disable-gpu','--hide-scrollbars',f'--force-device-scale-factor={scale}','--default-background-color=00000000',f'--window-size={max(w,500)},{max(h,400)}',f'--screenshot={f}.png','file://'+f+'.html'],check=True,capture_output=True)
    im=Image.open(f+'.png').convert('RGBA').crop((0,0,w*scale,h*scale)); im.save(f+'.png'); return im
def lg(i,stops,x2=0,y2=1): return f'<linearGradient id="{i}" x1="0" y1="0" x2="{x2}" y2="{y2}">'+''.join(f'<stop offset="{o}" stop-color="{c}" stop-opacity="{a}"/>' for o,c,a in stops)+'</linearGradient>'
def rg(i,stops): return f'<radialGradient id="{i}">'+''.join(f'<stop offset="{o}" stop-color="{c}" stop-opacity="{a}"/>' for o,c,a in stops)+'</radialGradient>'
def line(x,y,X,Y,c,w): return f'<line x1="{x:.1f}" y1="{y:.1f}" x2="{X:.1f}" y2="{Y:.1f}" stroke="{c}" stroke-width="{w}" stroke-linecap="round"/>'

# ---------- icon ----------
import icons
ICON=icons.switch
bg=rg('g',[(0,'#7a4220',1),(.55,'#4b2412',1),(1,'#24110a',1)])
def tile(px): return bg+f'<rect width="1024" height="1024" rx="200" fill="url(#g)"/><g transform="translate(512 512) scale({.95 if px>=48 else 1.03}) translate(-512 -512)">{ICON()}</g>'
frames=[]
for px in (256,128,64,48,40,32,24,20,16):
    im=render(f'i{px}',1024,1024,tile(px),1); frames.append(im.resize((px,px),Image.LANCZOS))
import io,struct
def dib(f):
    w,h=f.size; px=f.tobytes('raw','BGRA'); rows=b''.join(px[y*w*4:(y+1)*w*4] for y in range(h-1,-1,-1)); return struct.pack('<IiiHHIIiiII',40,w,h*2,1,32,0,len(rows),0,0,0,0)+rows+bytes(((w+31)//32*4)*h)
def png(f): o=io.BytesIO(); f.save(o,'PNG',optimize=True); return o.getvalue()
data=[png(f) if f.width>=256 else dib(f) for f in frames]; at=6+16*len(frames); head=struct.pack('<HHH',0,1,len(frames)) # plain bitmaps below 256: every part of Windows reads those
for f,d in zip(frames,data): head+=struct.pack('<BBBBHHII',f.width%256,f.height%256,0,0,1,32,len(d),at); at+=len(d)
open(OUT+'/app.ico','wb').write(head+b''.join(data))
sheet=Image.new('RGBA',(620,270),'#1A1816'); x=8
for f in frames: sheet.alpha_composite(f,(x,8)); x+=f.width+6
sheet.save(TMP+'/icons.png')

# ---------- the camp at dusk, at the foot of the profile list ----------
def shield(x,y,r,emblem=True):
    s=ell(x+1.5,y+2,r,r,'#120a06','opacity=".6"')+ell(x,y,r,r,'#c98f34')+ell(x,y,r*.86,r*.86,'#5c1a18')+ell(x,y,r*.8,r*.8,'#8a2521')
    s+=path(f'M{x-r*.93:.1f} {y-r*.05:.1f}A{r*.93:.1f} {r*.93:.1f} 0 0 1 {x+r*.2:.1f} {y-r*.9:.1f}','none',f'stroke="#ffe2a0" stroke-width="{r*.09:.1f}" stroke-linecap="round" opacity=".8"')
    if emblem: # M for Myrmidon, as Greek cities put their letter on their shields
        s+=path(f'M{x-r*.48:.1f} {y+r*.44:.1f}V{y-r*.42:.1f}L{x:.1f} {y+r*.12:.1f}L{x+r*.48:.1f} {y-r*.42:.1f}V{y+r*.44:.1f}','none',f'stroke="#e8b551" stroke-width="{r*.17:.1f}" stroke-linejoin="round" stroke-linecap="round"')
    return s
def spear(x,y0,y1,lean=0): return line(x,y1,x+lean,y0,'#6b4526',2.4)+line(x-.6,y1,x+lean-.6,y0,'#a5713c',.8)+poly([(x+lean-3,y0),(x+lean,y0-15),(x+lean+3,y0),(x+lean,y0+3)],'#d5cdbd')+poly([(x+lean,y0-15),(x+lean+3,y0),(x+lean,y0+3)],'#8f8878')
def tent(x,y,w,h,lit=False):
    s=poly([(x-w/2,y),(x,y-h),(x+w/2,y)],'#4d2c1d')+poly([(x,y-h),(x+w/2,y),(x+w*.16,y)],'#351d13')+poly([(x-w*.13,y),(x,y-h*.72),(x+w*.13,y)],'#f2a03c' if lit else '#1d100b')
    if lit: s+=poly([(x-w*.13,y),(x,y-h*.72),(x-w*.02,y)],'#ffd070')
    return s+line(x,y-h,x,y-h-9,'#2a170e',1.6)+poly([(x,y-h-9),(x+11,y-h-6),(x,y-h-3)],'#a3292a')
def flame(x,y,w,h,c): return path(f'M{x} {y}C{x-w} {y} {x-w*.9} {y-h*.45} {x-w*.3} {y-h*.62}C{x-w*.25} {y-h*.8} {x-w*.05} {y-h*.9} {x+w*.08} {y-h}C{x+w*.1} {y-h*.75} {x+w*.5} {y-h*.68} {x+w*.62} {y-h*.42}C{x+w*.95} {y-h*.2} {x+w*.7} {y} {x} {y}Z',c)
def stars(w,h,n): return ''.join(ell(R.uniform(4,w-4),R.uniform(4,h),*(2*[R.choice([.6,.8,1.1])]),'#ffe9c0',f'opacity="{R.uniform(.25,.8):.2f}"') for _ in range(n))
W,H=290,300
o=['<defs>',lg('sky',[(0,'#1A1816',0),(.3,'#2a1a18',.75),(.62,'#6b3021',1),(.78,'#c26a2c',1),(1,'#c26a2c',1)]),rg('fire',[(0,'#ffb648',.75),(.4,'#f07a22',.3),(1,'#f07a22',0)]),lg('low',[(0,'#1A1816',0),(1,'#1A1816',1)]),lg('fade',[(0,'#000',1),(.12,'#444',1),(.4,'#fff',1),(1,'#fff',1)]),'<mask id="m"><rect width="290" height="300" fill="url(#fade)"/></mask></defs><g mask="url(#m)">']
o+= [rect(0,0,W,H,'url(#sky)'),stars(W,105,26),path('M226 81A11 11 0 1 0 233 97A9.5 9.5 0 0 1 226 81Z','#f6d9a2')]
o+= [path('M0 178L38 150L62 164L104 128L140 160L176 142L214 168L252 146L290 166V300H0Z','#5d2f26'),path('M104 128L140 160L122 166L112 150ZM38 150L62 164L48 168ZM252 146L290 166L262 168Z','#7a4030'),path('M0 192C60 176 110 196 160 186S250 180 290 190V300H0Z','#40211a')]
o+= [tent(42,205,54,40),tent(247,206,60,46,True),tent(100,199,36,26,True),tent(196,199,34,24)]
o+= [path('M0 204C80 194 200 196 290 206V300H0Z','#2b1711')]
o+= [ell(146,226,110,62,'url(#fire)')]
o+= ['<g transform="rotate(9 146 247)">'+rect(122,243,48,7,'#3b1d0e',3.5)+'</g><g transform="rotate(-9 146 247)">'+rect(122,243,48,7,'#5a3018',3.5)+'</g>']
o+= [flame(136,245,11,30,'#e8541d'),flame(157,245,11,34,'#e8541d'),flame(146,246,17,50,'#f5822a'),flame(146,246,11,35,'#ffb63c'),flame(146,246,6,20,'#fff0a8')]
o+= [ell(R.uniform(118,176),R.uniform(150,205),.9,.9,'#ffc261','opacity=".8"') for _ in range(9)]
o+= [rect(0,238,W,62,'url(#low)'),'</g>']
render('camp',W,H,''.join(o)).save(OUT+'/camp.png',optimize=True)

# ---------- the army on the march, behind a profile's name ----------
W,H=640,126
ridge=lambda x:108-14*math.sin(x/640*math.pi*1.1)-4*math.sin(x/47)
def walker(x,k):
    y=ridge(x)+1; c='#120b08'; s=poly([(x-3.4*k,y-13*k),(x+2.6*k,y-13*k),(x+3.8*k,y-4*k),(x-4.6*k,y-4*k)],c)+line(x-1.6*k,y-4*k,x-3.4*k,y+1,c,1.7*k)+line(x+1*k,y-4*k,x+3*k,y+1,c,1.7*k)
    s+=ell(x,y-15.6*k,2.3*k,2.8*k,c)+path(f'M{x-3.2*k:.1f} {y-13.6*k:.1f}Q{x-3.6*k:.1f} {y-21*k:.1f} {x+2*k:.1f} {y-19.6*k:.1f}Q{x-1.6*k:.1f} {y-18*k:.1f} {x-1.8*k:.1f} {y-14*k:.1f}Z','#7e201d')
    return s+line(x+4*k,y-1,x+1.4*k,y-32*k,c,1*k)+poly([(x+.5*k,y-31*k),(x+1.2*k,y-36*k),(x+2.5*k,y-31*k)],'#c9a76a')+ell(x+1.4*k,y-9*k,3.7*k,3.9*k,'#a87329')+ell(x+1.4*k,y-9*k,2.9*k,3.1*k,'#571a17')
def flag(x,k):
    y=ridge(x); return walker(x,k)+line(x-3*k,y-4*k,x-3*k,y-48*k,'#1b100b',1.4*k)+path(f'M{x-3*k:.1f} {y-47*k:.1f}q{-7*k} {-3*k} {-13*k} 0t{-11*k} 0l{4*k} {7*k}l{-4*k} {6*k}q{6*k} {3*k} {12*k} 0t{12*k} 0Z','#9b2925')+line(x-4*k,y-40.5*k,x-24*k,y-40.5*k,'#d9a441',1.3*k)
o=['<defs>',lg('sky',[(0,'#211F1C',0),(.35,'#3a211b',.8),(.8,'#a35228',1),(1,'#c26a2c',1)]),lg('side',[(0,'#000',1),(.22,'#000',1),(.62,'#bbb',1),(1,'#ddd',1)],1,0),lg('low',[(0,'#211F1C',0),(1,'#211F1C',1)]),'<mask id="m"><rect width="640" height="126" fill="url(#side)"/></mask>',rg('sun',[(0,'#ffb95a',.8),(1,'#ffb95a',0)]),'</defs><g mask="url(#m)" opacity=".62">']
o+= [rect(0,0,W,H,'url(#sky)'),ell(452,96,120,56,'url(#sun)'),ell(452,88,17,17,'#ffd58a'),stars(W,40,22)]
o+= [path('M0 104L70 84L120 96L190 70L250 92L330 74L400 96L470 82L540 98L600 80L640 92V126H0Z','#6a3324'),path('M'+'L'.join(f'{x} {ridge(x):.1f}' for x in range(0,641,8))+'V126H0Z','#1a100c')]
xs=[150+i*17.5 for i in range(28)]
o+= [flag(x,1) if i in(3,12,21) else walker(x,1) for i,x in enumerate(xs)]
o+= ['</g>']
im=render('march',W,H,''.join(o)); f=Image.new('L',(1,H*2)); f.putdata([255 if y<176 else int(255*(1-(y-176)/76)) for y in range(H*2)]); im.putalpha(ImageChops.multiply(im.getchannel('A'),f.resize(im.size)))
im.save(OUT+'/march.png',optimize=True)

# ---------- shield and crossed spears, for a profile with no saves ----------
body=''.join(f'<g transform="rotate({a} 80 62)">{spear(80,10,120)}</g>' for a in(-52,52))+shield(80,60,33,False)+f'<g transform="translate(80 60) scale(.047) translate(-512 -512)">{helm("z")}</g>'
render('shield',160,112,body).save(OUT+'/shield.png',optimize=True)
if len(sys.argv)>3:
    c=Image.open(sys.argv[3]).convert('RGB'); c.crop((0,60,2400,700)).resize((1500,400),Image.LANCZOS).save(OUT+'/tavern.jpg',quality=88)
