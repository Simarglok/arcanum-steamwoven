"""763: the sea by the coasts and in the strait: short uneven dashes of the pen in rows, as the original's; want is how much ink the place asks for, 0..0.66"""
import numpy as np
from scipy import ndimage as ndi
S=2406/668; g=ndi.gaussian_filter
def draw(want,uu,vv,seed=763,step=1.62):
    rng=np.random.default_rng(seed); W_=want.shape[1]; rows=int(400/step)+2; low=np.random.default_rng(seed+2).uniform(-7,5,rows); want=want*np.where((uu<172)&(vv<294),np.clip((276+.30*(uu-100)+1.6*low[np.minimum((vv/step).astype(int),rows-1)]-vv)/16,0,1),1); r=np.floor(vv/step).astype(int); ix=np.broadcast_to(np.arange(W_)[None],want.shape)
    ink=np.zeros((rows,W_)); wide=np.zeros((rows,W_)); lift=np.zeros((rows,W_))
    for k in range(rows):
        x=rng.uniform(-20,0)
        while x<668:
            n=rng.gamma(2.6,5.2)+3.; a,b=int(max(x,0)*S),int(min(x+n,668)*S)
            if b>a+3:
                t=np.linspace(0,1,b-a); ink[k,a:b]=np.clip(np.minimum(t*9,(1-t)*2.4),0,1)*rng.uniform(.72,1); wide[k,a:b]=rng.uniform(.60,.92)*(1-.55*t)*(1+.18*np.sin(rng.uniform(0,6)+t*rng.uniform(2,7))); lift[k,a:b]=rng.uniform(-.3,.3)+rng.uniform(-.14,.14)*(t-.5)
            x+=n+rng.uniform(.5,3.2)
    d=np.abs((vv/step-r-.5-lift[r,ix])*step); need=np.random.default_rng(seed+1).uniform(.12,.9,size=rows*2)[r%(rows*2)]; keep=np.clip((want-.05)/.10,0,1)*np.clip((want/.34-need*.5)/.18+.5,0,1)
    dry=g(rng.normal(size=want.shape),(.8,2.4)); dry=np.clip(1+.16*dry/dry.std(),.55,1.15)
    tint=.13*g(np.clip(want/.4,0,1),(9,2)); return tint+(1-tint)*np.clip(np.clip((wide[r,ix]/2-d)*S+.5,0,1)*ink[r,ix]*keep*dry,0,1)
