"""626: the original's own dents, bumps and specks as a light relief on the finished sheet. parts() once, then laid(new, parts, amounts)"""
import numpy as np
from scipy import ndimage as ndi
import os; SIZE=float(os.environ.get('SIZE','.62')); S=2406/668; g=ndi.gaussian_filter; L=np.array([.299,.587,.114])
def field(o,mask,shape,uu,vv,seed=62):
    """the paper's light and dark at the original's places, one number a pixel, ink left out and filled from paper beside it; and the specks"""
    rng=np.random.default_rng(seed); l=o@L; base=ndi.percentile_filter(l,60,size=15); base=g(base,3); ink=(l<g(ndi.percentile_filter(l,70,size=13),2)*.78); sat=np.zeros(l.shape,bool)
    lone=ndi.binary_opening(ink,iterations=1); lb,n=ndi.label(ink,np.ones((3,3))); size=np.bincount(lb.ravel()); drawn=(size>7)[lb]&ink; speck=ink&~drawn&(ndi.distance_transform_edt(~drawn)>3)
    bad=ndi.binary_dilation(drawn,iterations=2)|~ndi.binary_erosion(mask,iterations=3); free=(~bad).astype(float)
    m1=g(l*free,3.2)/(g(free,3.2)+1e-3); d=(l-m1)/np.maximum(m1,30)*free; f=d.copy(); w=free.copy()
    for dy,dx in ((0,17),(0,-17),(15,0),(-15,0),(23,29),(-23,29),(29,-23),(-31,-19),(47,5),(-5,53),(61,-37),(-67,41)):      # paper under ink: the relief of paper near by
        sh=lambda a:np.roll(a,(dy,dx),(0,1)); take=(w<.5)&(sh(free)>.5); f[take]=sh(d)[take]; w[take]=1
    f-=g(f,3.2); field.free=free; return f,speck&(free>.5),m1
STRENGTH={'R1':.0165,'R2':.0285,'R3':.0375}[os.environ.get('RELIEF','R2')]      # the one number of the relief's strength, the same on every map
def parts(new,o,mask,cover,uu,vv,tone,seed=62,spectrum=None):
    f,speck,m1=field(o,mask,new.shape[:2],uu,vv,seed); rng=np.random.default_rng(seed); n=lambda k:(lambda q:q/q.std())(g(rng.normal(size=uu.shape),k))
    # one continuous field of round bumps and hollows side by side: a random field with the original's own spectrum (sizes, direction, light from the upper left), half of it tied to the original's places
    N=48; win=np.outer(np.hanning(N),np.hanning(N)); clean=field.free; P=np.zeros((N,N)); used=0
    for y in range(0,o.shape[0]-N,12):
        for x in range(0,o.shape[1]-N,12):
            if clean[y:y+N,x:x+N].mean()>.93: P+=np.abs(np.fft.fft2(f[y:y+N,x:x+N]*win))**2; used+=1
    P=np.fft.fftshift(P/max(used,1)) if spectrum is None else spectrum; parts.spectrum=P; 
    yy,xx=np.mgrid[0:N,0:N]-N//2; rr=np.hypot(yy,xx); th=np.arctan2(yy,xx); Q=np.zeros((N,N))                # size and leaning of the bumps at each scale, without the peaks of the linen's weave
    for r in range(0,36):
        w=np.exp(-((rr-r)/1.3)**2); m=(w*P).sum()/w.sum(); c2=2*(w*P*np.cos(2*th)).sum()/w.sum()/max(m,1e-9); s2=2*(w*P*np.sin(2*th)).sum()/w.sum()/max(m,1e-9); q=np.hypot(c2,s2); lim2=min(1,.85/max(q,1e-9)); t=np.clip(1-np.abs(rr-r),0,1); Q+=t*m*(1+lim2*(c2*np.cos(2*th)+s2*np.sin(2*th)))
    P=Q; fr=(np.arange(N)-N//2)/N                                             # cycles a unit
    R,C=uu.shape; ky=np.fft.fftfreq(R)*S; kx=np.fft.fftfreq(C)*S; KY,KX=np.meshgrid(ky,kx,indexing='ij'); K=np.hypot(KY,KX); ang=np.maximum(K,1e-9); lim=.40; k_=np.minimum(K,lim)
    pw=ndi.map_coordinates(P,[KY/ang*k_*N+N//2,KX/ang*k_*N+N//2],order=1,mode='nearest'); pw*=np.where(K>lim,np.exp(-((K-lim)/.22)**2*.5),1); pw*=np.exp(-(K/SIZE)**2); pw[0,0]=0      # above the original's own finest size it only fades out
    syn=np.fft.ifft2(np.fft.fft2(rng.normal(size=uu.shape))*np.sqrt(pw)).real; syn/=syn.std()
    own=ndi.map_coordinates(g(f,.8),[vv+.25*n(6)-.5,uu+.25*n(6)-.5],order=3,mode='nearest'); own=g(own,1.3); own/=own.std()
    fine=.42*own+.91*syn; fine/=fine.std(); coarse=np.zeros(uu.shape); print('patches of plain paper',used)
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
