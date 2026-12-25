"""626: the original's own dents, bumps and specks as a light relief on the finished sheet. parts() once, then laid(new, parts, amounts)"""
import numpy as np
from scipy import ndimage as ndi
S=2406/668; g=ndi.gaussian_filter; L=np.array([.299,.587,.114])
def field(o,mask,shape,uu,vv,seed=62):
    """the paper's light and dark at the original's places, one number a pixel, ink left out and filled from paper beside it; and the specks"""
    rng=np.random.default_rng(seed); l=o@L; base=ndi.percentile_filter(l,60,size=15); base=g(base,3); ink=(l<g(ndi.percentile_filter(l,70,size=13),2)*.78); sat=np.zeros(l.shape,bool)
    lone=ndi.binary_opening(ink,iterations=1); lb,n=ndi.label(ink,np.ones((3,3))); size=np.bincount(lb.ravel()); drawn=(size>7)[lb]&ink; speck=ink&~drawn&(ndi.distance_transform_edt(~drawn)>3)
    bad=ndi.binary_dilation(drawn,iterations=2)|~ndi.binary_erosion(mask,iterations=3); free=(~bad).astype(float)
    m1=g(l*free,3.2)/(g(free,3.2)+1e-3); d=(l-m1)/np.maximum(m1,30)*free; f=d.copy(); w=free.copy()
    for dy,dx in ((0,17),(0,-17),(15,0),(-15,0),(23,29),(-23,29),(29,-23),(-31,-19),(47,5),(-5,53),(61,-37),(-67,41)):      # paper under ink: the relief of paper near by
        sh=lambda a:np.roll(a,(dy,dx),(0,1)); take=(w<.5)&(sh(free)>.5); f[take]=sh(d)[take]; w[take]=1
    f-=g(f,3.2); return f,speck&(free>.5),m1
def parts(new,o,mask,cover,uu,vv,tone,seed=62):
    f,speck,m1=field(o,mask,new.shape[:2],uu,vv,seed); rng=np.random.default_rng(seed); n=lambda k:(lambda q:q/q.std())(g(rng.normal(size=uu.shape),k))
    a,b=[.30*n(2.6)+.30*n(6) for _ in(0,1)]                          # the places are kept, the pixel grid of the original is not
    # the original's light and dark is the lit slope of its paper: back to the height, along the light from the upper left
    F=np.fft.fft2(np.pad(f,64,mode='reflect')); ky,kx=[2*np.pi*k for k in np.meshgrid(np.fft.fftfreq(F.shape[0]),np.fft.fftfreq(F.shape[1]),indexing='ij')]; D=1j*(kx+ky); H=np.fft.ifft2(F*np.conj(D)/(np.abs(D)**2+.12)).real[64:-64,64:-64]; H=g(H,.65); H-=g(H,3.2)
    h=ndi.map_coordinates(H,[vv+a-.5,uu+b-.5],order=3,mode='nearest'); h/=h.std(); h=h+.34*n(2.4)+.12*n(1.2)
    for _ in range(5):                                               # each bump gets a rim: a shock filter gathers its slope into an edge
        s_=g(h,.7); gy,gx=np.gradient(s_); lap=ndi.laplace(g(h,1.0)); h=h-.42*np.sign(lap)*np.clip(np.abs(lap)*8,0,1)*np.hypot(gy,gx)
    gy,gx=np.gradient(g(h,.55)); lit=gx+gy; lit/=lit.std(); lit=np.sign(lit)*np.clip(np.abs(lit)-.30,0,2.1); lit*=np.clip(.62+.62*n(4.5),0,1.7); fine=lit/lit.std()       # bright towards the light, dark behind; between the rims the paper is left alone
    coarse=g(np.tanh(h*.7),3); coarse-=g(coarse,9); coarse/=coarse.std()
    q=np.clip((new@L)/np.maximum(tone@L,1),0,1); through=.35+.65*np.clip((q-.45)/.4,0,1); edge=np.clip((cover-.9)*10,0,1)
    ys,xs=np.nonzero(speck); s=np.zeros(uu.shape)
    taken=[]
    for y,x in sorted(zip(ys,xs),key=lambda t:o[t[0],t[1]].sum()):
        if any((y-c)**2+(x-d)**2<20 for c,d in taken): continue
        taken.append((y,x)); el=rng.uniform(.6,1); an=rng.uniform(0,np.pi)
        cy,cx=y+.5+rng.uniform(-.2,.2),x+.5+rng.uniform(-.2,.2); r=rng.choice((.2,.26,.34,.46),p=(.35,.35,.2,.1)); i,j=int(cy*S),int(cx*S); b=np.s_[max(i-5,0):i+6,max(j-5,0):j+6]; s[b]=np.maximum(s[b],np.clip((r-np.hypot((uu[b]-cx)*np.cos(an)+(vv[b]-cy)*np.sin(an),((vv[b]-cy)*np.cos(an)-(uu[b]-cx)*np.sin(an))/el))*S*.8+.5,0,1)*rng.uniform(.2,.75))
    s=s*np.clip((q-.6)/.2,0,1)*edge; return fine,coarse,through*edge,g(s,.35),len(taken)
def laid(new,p,fine,coarse,specks):
    return new*(1+((fine*p[0]+coarse*p[1])*p[2])[...,None])*(1-specks*p[3][...,None]*np.array([.62,.75,.9]))
