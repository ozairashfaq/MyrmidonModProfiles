# the helmet from the Ko-fi profile picture, drawn from scratch as SVG shapes
import math
def mix(a,b,t):
    a=[int(a[i:i+2],16) for i in(1,3,5)];b=[int(b[i:i+2],16) for i in(1,3,5)]
    return '#%02x%02x%02x'%tuple(max(0,min(255,round(x+(y-x)*t))) for x,y in zip(a,b))
def rect(x,y,w,h,f,r=0,ex=''): return f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" rx="{r}" fill="{f}" {ex}/>'
def poly(p,f,ex=''): return '<polygon points="'+' '.join(f'{a:.1f},{b:.1f}' for a,b in p)+f'" fill="{f}" {ex}/>'
def path(d,f='none',ex=''): return f'<path d="{d}" fill="{f}" {ex}/>'
def ell(x,y,a,b,f,ex=''): return f'<ellipse cx="{x:.1f}" cy="{y:.1f}" rx="{a:.1f}" ry="{b:.1f}" fill="{f}" {ex}/>'

# ---------- helmet emblem, 1024 box ----------
def helm(uid):
    o=[f'''<defs>
<linearGradient id="{uid}L" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#ffe9a6"/><stop offset=".45" stop-color="#f0b944"/><stop offset="1" stop-color="#b9741f"/></linearGradient>
<linearGradient id="{uid}R" x1="0" y1="0" x2=".6" y2="1"><stop offset="0" stop-color="#e2a436"/><stop offset=".5" stop-color="#b9741f"/><stop offset="1" stop-color="#7c4413"/></linearGradient>
<clipPath id="{uid}cl"><rect x="0" y="0" width="512" height="1024"/></clipPath><clipPath id="{uid}cr"><rect x="512" y="0" width="512" height="1024"/></clipPath></defs>''']
    # transverse crest
    cx,cy=512,500; n=27; a0,a1=-172,-8
    for i in range(n):
        t0=a0+(a1-a0)*i/n; t1=a0+(a1-a0)*(i+1)/n; tm=(t0+t1)/2
        ro=372+ (10 if i%2 else 0)
        p=lambda r,t:(cx+r*math.cos(math.radians(t)),cy+r*math.sin(math.radians(t)))
        lit=.5+.5*math.cos(math.radians(tm+125))
        c=mix('#6d1219','#e2392f',lit*(1 if i%2 else .82))
        A,B,C,D=p(246,t0),p(ro,t0),p(ro,t1),p(246,t1); M=p(ro+16,tm)
        o.append(path(f'M{A[0]:.1f} {A[1]:.1f}L{B[0]:.1f} {B[1]:.1f}Q{M[0]:.1f} {M[1]:.1f} {C[0]:.1f} {C[1]:.1f}L{D[0]:.1f} {D[1]:.1f}Z',c,f'stroke="{c}" stroke-width="1.5"'))
    def arc(r,w,c):
        x0,y0=cx+r*math.cos(math.radians(a0)),cy+r*math.sin(math.radians(a0));x1=cx+r*math.cos(math.radians(a1))
        return path(f'M{x0:.1f} {y0:.1f}A{r} {r} 0 0 1 {x1:.1f} {y0:.1f}','none',f'stroke="{c}" stroke-width="{w}"')
    o.append(arc(262,34,'#7c4413')); o.append(arc(264,22,f'url(#{uid}L)'))
    shell='M512 262C388 262 290 350 286 484C285 560 300 620 304 690C306 750 312 800 326 838L472 906L494 880L494 640L530 640L530 880L552 906L698 838C712 800 718 750 720 690C724 620 739 560 738 484C734 350 636 262 512 262Z'
    o.append(path(shell,'#2a1208','stroke="#2a1208" stroke-width="26" stroke-linejoin="round"'))
    o.append(path(shell,f'url(#{uid}L)',f'clip-path="url(#{uid}cl)"')); o.append(path(shell,f'url(#{uid}R)',f'clip-path="url(#{uid}cr)"'))
    # opening
    half=lambda s:f'M512 566 C{512-s*60} 540 {512-s*130} 520 {512-s*182} 536 C{512-s*176} 590 {512-s*128} 634 {512-s*66} 632 C{512-s*48} 680 {512-s*46} 780 {512-s*40} 906 L512 906Z'
    for s in(1,-1): o.append(path(half(s),'#1c0b06'))
    # brow ridge
    for s,c in((1,'#fff1c0'),(-1,'#eeb347')):
        o.append(path(f'M512 556C{512-s*70} 522 {512-s*140} 498 {512-s*206} 522','none',f'stroke="{c}" stroke-width="15" stroke-linecap="round"'))
    # nose guard
    o.append(poly([(512,520),(484,556),(490,690),(512,742)],f'url(#{uid}L)')); o.append(poly([(512,520),(540,556),(534,690),(512,742)],'#a8651b'))
    # centre ridge + cheek rim
    o.append(poly([(512,262),(494,300),(500,520),(512,536)],'#fff1c0')); o.append(poly([(512,262),(530,300),(524,520),(512,536)],'#9a5a18'))
    for s,c in((1,'#fbd676'),(-1,'#d18f2f')):
        o.append(path(f'M{512-s*184} 640C{512-s*184} 720 {512-s*180} 780 {512-s*168} 818L{512-s*66} 866','none',f'stroke="{c}" stroke-width="9" stroke-linecap="round" opacity=".8"'))
    o.append(path('M340 440C352 370 392 322 444 304','none','stroke="#fffbe6" stroke-width="16" stroke-linecap="round" opacity=".75"'))
    return ''.join(o)

