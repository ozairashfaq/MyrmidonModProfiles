"""Icon ideas: the Myrmidon helmet joined with the program's job, switching mod lists. Every shape is drawn here from scratch, in a 1024 box."""
import math
from helmet import mix,rect,poly,path,ell,helm
RED=('#7d161f','#ef4236'); TEAL=('#14504f','#35b3a4'); BLUE=('#1f3d6b','#5b94dc')
GOLD=('#f7c655','#bb7a22','#ffe6a0','#9a5a18'); STEEL=('#a9b7bd','#5f7179','#e6eef0','#43535a'); DARK='#2a1208'
pt=lambda cx,cy,r,t:(cx+r*math.cos(math.radians(t)),cy+r*math.sin(math.radians(t)))
def fan(cx,cy,r0,r1,a0,a1,n,col,bump=34,lit=-125):
    o=[]
    for i in range(n):
        t0,t1=a0+(a1-a0)*i/n,a0+(a1-a0)*(i+1)/n; a,b,c,d=(pt(cx,cy,r,t) for r,t in((r0,t0),(r1,t0),(r1,t1),(r0,t1))); m=pt(cx,cy,r1+bump,(t0+t1)/2)
        k=mix(*col,(.5+.5*math.cos(math.radians((t0+t1)/2-lit)))*(1 if i%2 else .74)); o.append(path(f'M{a[0]:.0f} {a[1]:.0f}L{b[0]:.0f} {b[1]:.0f}Q{m[0]:.0f} {m[1]:.0f} {c[0]:.0f} {c[1]:.0f}L{d[0]:.0f} {d[1]:.0f}Z',k,f'stroke="{k}" stroke-width="2"'))
    return ''.join(o)
def mask(l=GOLD,r=None):
    """a bold helmet without its crest; l and r are the colours of its two halves"""
    r=r or l; L='M512 236C370 236 262 340 262 490C262 600 284 700 300 868L462 960L452 676C360 680 300 620 296 548C380 520 462 540 512 590Z'
    o=path('M512 206C346 206 230 328 230 490C230 612 254 712 270 890L468 1000H556L754 890C770 712 794 612 794 490C794 328 678 206 512 206Z',DARK)+path('M470 960L452 676C360 680 300 620 296 548H728C724 620 664 680 572 676L554 960Z','#170905')
    o+=path(L,l[0])+f'<g transform="matrix(-1 0 0 1 1024 0)">{path(L,r[1])}</g>'
    o+=poly([(512,560),(468,590),(480,730),(512,800)],l[2])+poly([(512,560),(556,590),(544,730),(512,800)],r[3])
    return o+path('M338 470C348 390 398 330 458 310','none',f'stroke="{l[2]}" stroke-width="32" stroke-linecap="round"')
def at(x,y,k,s,flip=1): return f'<g transform="translate({x} {y}) scale({k*flip} {k}) translate(-512 -560)">{s}</g>'
def profile(c,crest,a1=-62):
    """a helmet from the side, looking left"""
    o=fan(600,480,285,450,-180,a1,8,crest)
    o+=path('M560 190C390 190 280 300 262 450L214 640L300 650L330 900L470 960L560 800L620 860L770 850C810 800 830 640 820 480C806 300 700 190 560 190Z',DARK)
    o+=path('M560 224C408 224 312 322 294 458L254 612L330 618L360 878L460 922L548 752L640 826L748 818C782 760 794 630 786 484C772 322 684 224 560 224Z',c[0])
    o+=path('M640 236C730 280 780 370 786 484C794 630 782 760 748 818L640 826L548 752C640 700 700 480 640 236Z',c[1])
    o+=path('M330 560C400 500 480 500 540 540C520 620 450 640 392 630L400 760L360 878L330 618Z','#170905')
    return o+path('M300 520C370 460 470 450 560 510','none',f'stroke="{c[2]}" stroke-width="30" stroke-linecap="round"')+path('M390 400C410 330 460 290 520 280','none',f'stroke="{c[2]}" stroke-width="30" stroke-linecap="round"')
def arrow(cx,cy,r,w,a0,a1,col,head=78):
    """a curved arrow made of crest plumes"""
    s=1 if a1>a0 else -1; o=fan(cx,cy,r-w/2,r+w/2,min(a0,a1),max(a0,a1),max(5,int(abs(a1-a0)/16)),col,16)
    t=a1-s*1; a,b=pt(cx,cy,r-w/2-head*.62,t),pt(cx,cy,r+w/2+head*.62,t); m=pt(cx,cy,r,a1); tx,ty=-math.sin(math.radians(a1))*s,math.cos(math.radians(a1))*s
    return o+poly([a,b,(m[0]+tx*head*2.1,m[1]+ty*head*2.1)],col[1],f'stroke="{col[1]}" stroke-width="18" stroke-linejoin="round"')
# 1. the crest is a switch arrow, and its twin comes back underneath in another profile's colour
def switch(): return arrow(512,512,424,118,-170,-16,RED)+arrow(512,512,424,118,10,164,TEAL)+at(512,500,.8,mask())
# 2. two profiles, back to back
def janus():
    half=lambda p,flip:f'<g transform="{flip}"><g clip-path="url(#left)"><g transform="translate(-92 0) scale(.94)">{p}</g></g></g>'
    return '<clipPath id="left"><rect x="-100" y="-100" width="604" height="1300"/></clipPath>'+half(profile(GOLD,RED),'')+half(profile(STEEL,TEAL),'matrix(-1 0 0 1 1024 0)')
# 3. a crested shield that carries the list: one row on, two waiting
def roll():
    o=fan(512,560,340,520,-160,-20,13,RED)+ell(512,570,412,412,DARK)+ell(512,570,384,384,'#d79c39')+ell(512,570,318,318,'#4a1512')+path('M176 500A344 344 0 0 1 420 236','none','stroke="#ffe6a0" stroke-width="30" stroke-linecap="round"')
    for y,w,c,b in((430,220,'#ffd36b','#ffd36b'),(570,260,'#c07865','#c07865'),(710,190,'#c07865','#c07865')):
        o+=rect(282,y-46,92,92,c,22)+rect(408,y-34,w+40,68,b,34)
    return o+path('M304 432l18 20l32 -40','none','stroke="#4a1512" stroke-width="17" stroke-linecap="round" stroke-linejoin="round"')
# 4. one warrior steps out of the ranks: the profile in use in front, the others behind
def ranks():
    back=lambda x,c,cr:at(x,440,.62,fan(512,500,250,440,-176,-4,11,cr)+mask(c)); d=('#9a6a2c','#6c4318','#c39a55','#5a3512'); 
    return back(292,d,TEAL)+back(732,d,BLUE)+at(512,600,.88,fan(512,500,250,430,-176,-4,13,RED)+mask())
IDEAS=[('switch',switch),('janus',janus),('roll',roll),('ranks',ranks)]
