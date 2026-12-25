"""803: the beaded rings and the dotted axis, places measured on the original, drawn evenly."""
import numpy as np
from scipy import ndimage as ndi
S=2406/668
RINGS=(((440.6,322.02),((26.25,76),(28.25,81),(30.5,87)),(24.7,32.4),((-11,5),(178,4),(-149,4))),
       ((87.46,238.15),((26.5,77),(29.25,85)),(24.9,31.2),((-116,7),(45,6))),
       ((525.33,82.64),((26.75,77),),(25.2,28.4),((-160,6),(22,9))))
CURVES=(((301.5,132.6),(308,130.3),(316,127.4),(323,125.9),(331,125.6)),((381,140.2),(390,145.8),(398,153.2),(405,163),(410,172.5),(412,179)),((279,172),(281,182),(285.5,197),(294,211)),((325,240),(340,251.5),(360,267),(375,278.5),(390,290.2),(410,304)))
def draw(new,o,uu,vv):
    L=np.array([.299,.587,.114]); ol=o@L; rng=np.random.default_rng(803)
    paper=ndi.median_filter(ol,15); ink=np.array([30.,17.,9.])
    for (cx,cy),rings,(r0,r1),keep in RINGS:
        x0,x1=int((cx-36)*S),int((cx+36)*S); y0,y1=int((cy-36)*S),int((cy+36)*S)
        u=uu[y0:y1,x0:x1]-cx; v=vv[y0:y1,x0:x1]-cy; r=np.hypot(u,v); a=np.degrees(np.arctan2(v,u)); box=new[y0:y1,x0:x1]
        keepw=np.zeros_like(r)
        for k,w in keep: keepw=np.maximum(keepw,np.clip((w-np.abs((a-k+180)%360-180))/2+.5,0,1))
        th=np.linspace(-np.pi,np.pi,720,endpoint=False)
        def at(rad): return np.stack([ndi.gaussian_filter1d(ndi.percentile_filter(np.mean([ndi.map_coordinates(new[...,c],[(cy+q*np.sin(th))*S-.5,(cx+q*np.cos(th))*S-.5],order=1) for q in(rad-.25,rad,rad+.25)],0),60,41,mode='wrap'),8,mode='wrap') for c in range(3)],-1)
        A,B=at(r0),at(r1); t=np.clip((r-r0)/(r1-r0),0,1)[...,None]; ai=(np.radians(a)+np.pi)/(2*np.pi)*720
        pick=lambda M:np.stack([ndi.map_coordinates(M[:,c],[ai],order=1,mode='grid-wrap') for c in range(3)],-1)
        clean=(pick(A)*(1-t)+pick(B)*t)*(1+.016*ndi.gaussian_filter(rng.normal(size=r.shape),.8)/.35+.012*ndi.gaussian_filter(rng.normal(size=r.shape),2.2)/.13)[...,None]
        w=np.clip(np.minimum(r-r0,r1-r)*S/2,0,1)*(1-keepw); out=box*(1-w[...,None])+clean*w[...,None]
        cov=np.zeros_like(r)
        for rad,n in rings:
            line=ndi.map_coordinates(ol,[cy+rad*np.sin(th)-.5,cx+rad*np.cos(th)-.5],order=1); f=(np.exp(-1j*n*th)*(255-line)).sum(); ph=np.angle(f)
            # dark where cos(n*theta+ph) peaks
            tone=ndi.gaussian_filter1d(line,40,mode='wrap'); dark=np.clip((185-tone)/105,.55,1.02); dk=ndi.map_coordinates(dark,[ai],order=1,mode='grid-wrap')
            k=(n*np.radians(a)+ph)/(2*np.pi); d=(k-np.round(k))*2*np.pi*rad/n
            ki=np.round(k).astype(int)%n; sz=(.66+.05*rng.normal(size=n).clip(-1.5,1.5))[ki]; of=(.05*rng.normal(size=n).clip(-1.5,1.5))[ki]; bead=np.clip((sz-np.hypot(d*.88,r-rad-of))*S+.5,0,1); thread=np.clip((.36-np.abs(r-rad))*S+.5,0,1)*.72
            cov=np.maximum(cov,np.maximum(bead,thread)*dk*.96)
        cov=ndi.gaussian_filter(cov,.45)*(1-keepw); new[y0:y1,x0:x1]=out*(1-cov[...,None])+ink*cov[...,None]
    # the dotted axis: one step, each dot settled on the original's own
    p=np.array([334.0,159.8]); step=np.array([1.32,4.93]); dots=[]
    def settle(q):
        x,y=int(round(q[0]-.5)),int(round(q[1]-.5))
        if not(4<x<664 and 4<y<396): return None
        c=ol[y-2:y+3,x-2:x+3]; d=np.clip(np.median(ol[y-6:y+7,x-6:x+7])-c-18,0,None)
        if d.max()<22: return None
        yy,xx=np.mgrid[y-2:y+3,x-2:x+3]+.5; z=np.array([(xx*d).sum(),(yy*d).sum()])/d.sum()
        return z if np.hypot(*(z-q))<1.3 else None
    for sg in(1,-1):
        q=p+(0 if sg>0 else -step)
        while (z:=settle(q)) is not None: dots.append(z); q=q+(z-q)*.4+sg*step
    dots=np.array(sorted(dots,key=lambda z:z[1])); print('axis dots',len(dots),dots[0].round(1),dots[-1].round(1))
    k=np.arange(len(dots)); fit=np.stack([np.polyval(np.polyfit(k,dots[:,c],2),k) for c in(0,1)],-1); print('off the line',np.abs(fit-dots).max().round(2))
    for x,y in fit:
        x0,y0=int((x-3)*S),int((y-3)*S); s_=(slice(y0,y0+22),slice(x0,x0+22)); d=np.hypot(uu[s_]-x,vv[s_]-y); b=new[s_].copy()
        far=(d>1.9)&(d<2.9); base=np.median(b[far],0); lig=b@L; hole=np.clip((1.8-d)*2,0,1)*(lig<base@L-14)*((lig[far]<base@L-45).mean()<.05); hole=ndi.gaussian_filter(ndi.binary_dilation(hole>0,iterations=2).astype(float),.7)[...,None]
        b=b*(1-hole)+base*(1+.014*rng.normal(size=d.shape))[...,None]*hole; c=ndi.gaussian_filter(np.clip((.68+.05*rng.normal()-d)*S+.5,0,1),.45)[...,None]*.93; new[s_]=b*(1-c)+ink*c
    for guide in CURVES:                       # the dotted curves: a dot at every dark place along the original's own line
        q=np.array(guide,float); seg=np.r_[0,np.hypot(*np.diff(q,axis=0).T).cumsum()]; k=np.polyfit(seg,q,min(3,len(q)-1)); t=np.arange(0,seg[-1],.1); at=lambda t:np.stack([np.polyval(k[:,c],t) for c in(0,1)],-1); c=at(t); d=np.gradient(c,axis=0); d/=np.hypot(*d.T)[:,None]; nrm=np.stack([-d[:,1],d[:,0]],-1)
        off=np.arange(-2.2,2.21,.2); band=np.stack([ndi.map_coordinates(ol,[c[:,1]+nrm[:,1]*e-.5,c[:,0]+nrm[:,0]*e-.5],order=1) for e in off]); base=np.percentile(band,75); dk=np.clip(base-ndi.gaussian_filter(band,(1,3)),0,None)-12; dk=np.clip(dk,0,None); w=ndi.gaussian_filter1d(dk.sum(0),45)+1e-6; shift=ndi.gaussian_filter1d((dk*off[:,None]).sum(0),45)/w
        prof=ndi.gaussian_filter1d(dk[6:-6].max(0),4); peaks=[i for i in range(4,len(t)-4) if prof[i]==prof[i-4:i+5].max() and prof[i]>10]; pk_=[]
        for i in peaks:
            if not pk_ or t[i]-t[pk_[-1]]>1.6: pk_.append(i)
        print('curve dots',len(pk_),'step',np.diff(t[pk_]).round(1).tolist())
        x0,x1=int((q[:,0].min()-4)*S),int((q[:,0].max()+4)*S); y0,y1=int((q[:,1].min()-6)*S),int((q[:,1].max()+6)*S); b=np.s_[y0:y1,x0:x1]; near=np.full((y1-y0,x1-x0),9.); dots_=near.copy()
        line=c+nrm*shift[:,None]
        for x,y in line[pk_[0]:pk_[-1]+1:4]: near=np.minimum(near,np.hypot(uu[b]-x,vv[b]-y))
        for i in pk_: dots_=np.minimum(dots_,np.hypot(uu[b]-line[i,0],vv[b]-line[i,1])+.05*rng.normal())
        part=new[b]; tone=np.dstack([ndi.gaussian_filter(ndi.percentile_filter(part[::3,::3,c_],60,size=9),1.5).repeat(3,0).repeat(3,1)[:part.shape[0],:part.shape[1]] for c_ in range(3)]); clear=np.clip((1.75-near)*3,0,1); clear=clear*(part@L>95)+0; clear=ndi.gaussian_filter(clear,.6)[...,None]; part=part*(1-clear)+tone*(1+.02*ndi.gaussian_filter(rng.normal(size=near.shape),.8)/.35)[...,None]*clear
        m_=ndi.gaussian_filter(np.clip((.52-dots_)*S+.5,0,1),.45)[...,None]*.85; new[b]=part*(1-m_)+np.array([62.,42.,26.])*m_
    return new
