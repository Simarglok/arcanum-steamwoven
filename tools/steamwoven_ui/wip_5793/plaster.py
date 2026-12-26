"""lime plaster as real walls show it: a flat matte field with fine sand, and in it narrow ragged dents, dark under the upper edge and lit along the lower one, short and long, deep and shallow, in uneven groups
with bare field between. The groups and the deeper dents lie where the original has them"""
import numpy as np
from scipy import ndimage as ndi
g=ndi.gaussian_filter
def surface(own,soft,quiet,seed=788,depth=.228,sand=.034,sizes=((2.0,1.0,.022),(3.6,1.3,.017),(6.,1.7,.0072),(10.,2.0,.0020),(17.,2.2,.0004)),spread=.95):
    rng=np.random.default_rng(seed); sh=own.shape; n=lambda s:(lambda q:q/q.std())(g(rng.normal(size=sh),s)); where=np.exp(1.0*np.clip(-own,-2,2)+.75*n((16,30))+.5*n((6,12))); where/=where.mean(); H=0
    for long,wide,share in sizes:
        for k in range(11):
            an=spread*(2*(k+rng.random())/11-1)*(1 if long<9 else .5); l=long*rng.uniform(.7,1.4); w=wide*rng.uniform(.75,1.3); r=int(l+4); y,x=np.mgrid[-r:r+1,-r:r+1].astype(float); a=x*np.cos(an)+y*np.sin(an); b=-x*np.sin(an)+y*np.cos(an)+rng.uniform(-.8,.8)*a*a/l*.35; t=np.clip((1-np.hypot(a/l,b/w))*w/.8,0,1)
            f=(rng.random(sh)<np.minimum(share/11*where,.2))*rng.uniform(.35,1.35,sh); K=np.zeros(sh); K[:2*r+1,:2*r+1]=t; H=H+np.fft.rfft2(f)*np.fft.rfft2(np.roll(K,(-r,-r),(0,1)))
    d=np.fft.irfft2(H,sh); rag=1+.45*n(1.1); d=1.6*np.tanh(np.maximum(d*rag,0)/1.6); d=g(d,.45); s=-(np.gradient(d,axis=0)*.9+np.gradient(d,axis=1)*.42); s=np.where(s<0,s,s*.75); grain=.7*n(.7)+.6*n(1.4)
    return (depth*2.1*np.clip(s,-1.1,.9)-.045*np.minimum(d,1.4))*quiet+sand*grain*(.6+.4*quiet)
