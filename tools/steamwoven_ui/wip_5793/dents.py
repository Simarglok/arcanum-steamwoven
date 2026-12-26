"""626: the relief of R3 made of what paper really has: short dents and bumps of many sizes with a crisp edge, lit from the upper left, and a fine tooth between them.
Their places follow the original's own light and dark. dents() gives one number a sheet pixel, spread 1."""
import numpy as np
from scipy import ndimage as ndi
S=2406/668; g=ndi.gaussian_filter
def stamp(long,short,angle,edge):
    """a dent's depth: flat bottom, steep crisp rim"""
    r=int(np.ceil(long+3)); y,x=np.mgrid[-r:r+1,-r:r+1]; a=x*np.cos(angle)+y*np.sin(angle); b=-x*np.sin(angle)+y*np.cos(angle); q=np.hypot(a/long,b/short); return np.clip((1-q)*short/edge,0,1)**.8*short
def dents(own,seed=626,sizes=((1.3,.9,.050),(2.2,1.2,.026),(3.6,1.5,.012),(5.4,2.0,.0050),(8.,2.4,.0016)),tooth=.55,follow=1.0,angles=9,soft=.9,body=.25,turn=.45,flat=None):
    """own: the original's light and dark on the sheet's raster (spread 1). sizes: half length, half width (px), share of pixels that start a dent"""
    rng=np.random.default_rng(seed); sh=own.shape; F=lambda a:np.fft.rfft2(a); own=np.clip(own,-1.6,1.6)
    H=np.zeros(np.fft.rfft2(np.zeros(sh)).shape,complex)
    dark=np.exp(-follow*own); dark/=dark.mean(); bright=np.exp(follow*own); bright/=bright.mean()
    for long,short,share in sizes:
        for k in range(angles):
            an=np.pi*(k+rng.uniform(0,1))/angles if flat is None else flat*(2*(k+rng.uniform(0,1))/angles-1); l=long*rng.uniform(.75,1.3); w=min(l,short*rng.uniform(.75,1.3)); u=rng.random(sh); p=share/angles*(1-turn*np.cos(2*(an+.72)))      # fewer dents across the light, which show the most
            hit=(u<p*.6*dark).astype(float)*-1+(u>1-p*.4*bright)*1.; hit*=rng.uniform(.45,1.25,sh)                 # hollows and, fewer, raised crumbs
            t=stamp(l,w,an,.9); K=np.zeros(sh); r=t.shape[0]//2; K[:t.shape[0],:t.shape[1]]=t; K=np.roll(K,(-r,-r),(0,1)); H+=F(hit)*F(K)
    h=np.fft.irfft2(H,sh); d=lambda a:-(np.gradient(a,axis=0)*.75+np.gradient(a,axis=1)*.66)*-1       # facing the light: the side that rises away from the upper left is lit
    lit=d(g(h,soft)); n=rng.normal(size=sh); f=d(g(n,1.1)-.8*g(n,2.2)); lit/=lit.std(); f/=f.std()
    lit=2.2*np.tanh(lit/2.2); b=d(g(own,2.)); out=lit+tooth*f+body*b/b.std(); return out/out.std()
