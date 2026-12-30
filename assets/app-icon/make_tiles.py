"""Draws the two tiles of AppIcon.icon by calculation, from no picture (ARC-DEV-3468): make_tiles.py OUTPUT_FOLDER.
Needs numpy, scipy and Pillow; packaging does not run it."""
import sys
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter as G
from PIL import Image
OUT=Path(sys.argv[1])
N=1024; r=np.random.default_rng(3468)
def n(sx,sy=None):
    a=G(r.standard_normal((N,N)),(sy or sx,sx),mode='wrap'); return a/a.std()
def fbm(s0,o,g=.55):
    a=sum(n(s0/2**i)*g**i for i in range(o)); return a/a.std()
def shade(h,k):  # light from the upper left
    gy,gx=np.gradient(h); return np.clip(k*(gx+gy),-1,1)
def lines(count,lmin,lmax,wob,wid):
    a=np.zeros((N,N))
    for _ in range(count):
        L=int(r.uniform(lmin,lmax)); t=r.uniform(0,2*np.pi); x,y=r.uniform(0,N,2); amp=r.uniform(.3,1)
        for i in range(L*2):
            t+=r.normal(0,wob); x+=.5*np.cos(t); y+=.5*np.sin(t)
            a[int(y)%N,int(x)%N]=max(a[int(y)%N,int(x)%N],amp*np.sin(np.pi*i/(L*2)))
    return G(a,wid)
yy,xx=np.mgrid[0:N,0:N]/N
fall=.5-(xx+yy)/2   # broad light, upper left
def save(c,f): Image.fromarray((np.clip(c,0,1)*255+r.uniform(0,1,c.shape)).clip(0,255).astype('uint8')).save(OUT/f)
# dark: blackened, hand-planished iron
cells=fbm(38,2,.4); dents=np.tanh(cells*1.1)
h=dents*5+fbm(9,4,.6)*.7
pits=np.clip(n(1.6)-2.1,0,None); pits=G(pits,.8)
scr=lines(150,60,420,.004,.65)
l=.165+.10*fall+.055*shade(h,1.3)+.016*fbm(90,3)+.012*n(.8)+.10*scr-.16*pits
rust=np.clip(fbm(60,5,.65)-.75,0,1.5)
c=np.stack([l*1.06,l*.99,l*.93],-1)+rust[...,None]*np.array([.045,.018,.002])
save(c,'tile-iron.png')
# parchment: rough rag paper, matte grain and fibres
fib=lines(2600,25,110,.05,.7); fd=lines(700,15,70,.07,.6)
h=fbm(7,4,.7)*.9+fib*5+n(.9)*.25
cloud=fbm(120,4,.6)
l=.80+.07*fall+.085*shade(h,.55)+.008*cloud+.016*n(.7)
c=l[...,None]*np.array([1.0,.905,.735])
c-=(fd*.55)[...,None]*np.array([.16,.21,.24]); c-=np.clip(cloud-.4,0,2)[...,None]*np.array([.004,.008,.013])
save(c,'tile-parchment.png')
