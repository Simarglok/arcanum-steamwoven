"""Rag paper of the early 19th century as real sheets show it: a matte field of short fibres felted in every direction, the finer the stronger; a loose cloud of thicker and thinner pulp;
now and then a dark hair or a speck of rag. wove: no pattern. rough: coarser rag, longer and thicker fibres, a rougher tooth. laid: the print of the mould's wires and chains. One number a sheet pixel, about 1 for the grain"""
import numpy as np
from scipy import ndimage as ndi
g=ndi.gaussian_filter; F,I=np.fft.rfft2,np.fft.irfft2
def lay(field,k): K=np.zeros(field.shape); r=k.shape[0]//2; K[:2*r+1,:2*r+1]=k; return F(field)*F(np.roll(K,(-r,-r),(0,1)))
def arc(rng,long,an,wide):
    r=int(long/2+3); y,x=np.mgrid[-r:r+1,-r:r+1].astype(float); u=x*np.cos(an)+y*np.sin(an); v=-x*np.sin(an)+y*np.cos(an)+rng.uniform(-1,1)*u*u/long*.9; k=np.clip(wide/2+.5-np.abs(v),0,1)*np.clip(long/2+.5-np.abs(u),0,1); k=g(k,.5); return k/np.sqrt((k**2).sum())
def mat(sh,rng,sizes,angles=14,lie=.25):
    H=0
    for long,wide,weight,share in sizes:
        for a in range(angles):
            an=np.pi*(a+rng.random())/angles; f=rng.normal(size=sh)*(rng.random(sh)<share)/np.sqrt(share); H=H+weight*(1+lie*np.cos(2*an))*lay(f,arc(rng,long*rng.uniform(.7,1.3),an,wide))
    m=I(H,sh); return m/m.std()
def paper(sh,kind,seed=626,sizes=((3,1.,1.,1.),(7,1.,.8,.3),(16,1.1,.55,.04)),tooth=.55,cloud=.28,print_=.0,strength=1.):
    rng=np.random.default_rng(seed); m=mat(sh,rng,sizes); d=np.gradient(m,axis=0)*.75+np.gradient(m,axis=1)*.66; x=m*.85+tooth*d/d.std()
    n=lambda s:(lambda q:q/q.std())(g(rng.normal(size=sh),s)); x+=cloud*(.6*n((5,9))+.7*n((11,18)))
    yy,xx=np.mgrid[0:sh[0],0:sh[1]].astype(float)
    if kind=='laid':              # wires lie across, chains stand every inch; both waver a little
        b=yy+2.2*n((60,200)); w=np.sin(2*np.pi*b/6.9+.55*n((3,26)))*np.clip(1+.45*n((12,40)),.1,2); a=xx+1.5*n((160,60)); c=np.exp(-((a%104-52)/2.6)**2)*np.clip(1+.4*n((18,4)),0,2)-.35*np.exp(-((a%104-52)/11)**2); x+=print_*(w/w.std()+1.5*c)
    return x*strength
def flecks(sh,seed,hairs=230,specks=520):
    """dark hairs and rag specks, share of darkening"""
    rng=np.random.default_rng(seed+1); z=np.zeros(sh)
    for k in range(hairs):
        n=rng.integers(10,34); t=rng.uniform(0,2*np.pi)+np.cumsum(rng.normal(0,.07,n)+rng.normal(0,.05)); y=rng.uniform(5,sh[0]-5)+np.cumsum(np.sin(t))*.6; x=rng.uniform(5,sh[1]-5)+np.cumsum(np.cos(t))*.6; a=rng.uniform(.10,.30)
        ok=(y>1)&(y<sh[0]-2)&(x>1)&(x<sh[1]-2); y,x=y[ok],x[ok]; i,j=y.astype(int),x.astype(int); fy,fx=y-i,x-j
        for di,dj,w in((0,0,(1-fy)*(1-fx)),(0,1,(1-fy)*fx),(1,0,fy*(1-fx)),(1,1,fy*fx)): np.maximum.at(z,(i+di,j+dj),w*a)
    for k in range(specks):
        y,x=rng.integers(3,sh[0]-3),rng.integers(3,sh[1]-3); r=rng.choice((.6,.9,1.3),p=(.55,.35,.1)); q=np.mgrid[-2:3,-2:3]; z[y-2:y+3,x-2:x+3]=np.maximum(z[y-2:y+3,x-2:x+3],np.clip(r+.5-np.hypot(*q),0,1)*rng.uniform(.12,.4))
    return z
KINDS={'V1':dict(kind='wove',strength=1.15,tooth=.35),'V2':dict(kind='rough',strength=1.3,cloud=.22,tooth=.35,sizes=((3,1.1,.9,1.),(9,1.3,.8,.22),(24,1.5,.6,.025))),'V3':dict(kind='laid',strength=1.1,tooth=.35,print_=.21)}
