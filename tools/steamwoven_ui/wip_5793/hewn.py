"""rough hewn stone as real blocks show it: flat facets and chips of many sizes with a crisp broken edge, sand between them, here and there a pore; light from the upper left"""
import numpy as np
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
g=ndi.gaussian_filter
def facets(sh,rng,step,slant=1.,stretch=(1.,1.6),lean=.5,rough=3.):
    """a broken face: every chip is a plane of its own tilt, highest ones win, so the edges are crisp"""
    n=lambda s:(lambda q:q/q.std())(g(rng.normal(size=sh),s)); yy,xx=np.mgrid[0:sh[0],0:sh[1]].astype('f4'); yy+=rough*n(step*.22)+.35*rough*n(1.6); xx+=rough*n(step*.22)+.35*rough*n(1.6)
    c,s_=np.cos(lean),np.sin(lean); u=(xx*c+yy*s_)/stretch[1]; v=(-xx*s_+yy*c)/stretch[0]; N=int(sh[0]*sh[1]/step**2*1.1/(stretch[0]*stretch[1])*1.6); px,py=rng.uniform(-20,sh[1]+20,N),rng.uniform(-20,sh[0]+20,N); q=np.c_[(px*c+py*s_)/stretch[1],(-px*s_+py*c)/stretch[0]]
    d,i=cKDTree(q).query(np.c_[u.ravel(),v.ravel()],k=3,workers=6); tilt=rng.normal(size=(N,2))*slant; lift=rng.normal(size=N)*step*.10; P=q[i]; h=lift[i]+((u.ravel()[:,None]-P[...,0])*tilt[i,0]+(v.ravel()[:,None]-P[...,1])*tilt[i,1])*.35-d*.22; return h.max(1).reshape(sh)
def light(h): return -(np.gradient(h,axis=0)*.78+np.gradient(h,axis=1)*.62)*-1
def stone(sh,seed=816):
    rng=np.random.default_rng(seed); n=lambda s:(lambda q:q/q.std())(g(rng.normal(size=sh),s)); un=lambda a:a/a.std(); out=0
    for step,w in((105,.55),(46,.62),(21,.60),(9.5,.34)): h=facets(sh,rng,step); out=out+w*np.clip(un(light(g(h,.8))),-2.6,2.6)
    grit=.55*un(light(n(.8)))+.45*un(light(n(1.5))); pores=np.zeros(sh)
    f=n(1.5)+.5*n(9); pores=np.clip((f-2.35)/.5,0,1); f=n(3.)+.4*n(20); pores=np.maximum(pores,np.clip((f-2.15)/.3,0,1)); lip=np.clip(un(light(-g(pores,1.)))*.12,-.5,1.); out=un(out); some=np.clip(.5+.9*n((7,9)),0,1); out=np.where(out>.8,.8+(out-.8)*(.25+.75*some),out)*np.clip(.92+.30*n(38),.45,1.4); return un(out),grit,g(pores,.5),lip
