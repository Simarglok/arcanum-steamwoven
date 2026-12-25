"""816 stone and 788 plaster laid anew: the drawn samples of quilt.py on the original's own light and dark, nothing of the pack's texture"""
import numpy as np, sys
from scipy import ndimage as ndi
from PIL import Image, ImageDraw
import quilt as Q
S=2406/668; g=ndi.gaussian_filter; L=np.array([.299,.587,.114])
down=lambda a:np.asarray(Image.fromarray(a.astype('f4')).resize((668,400),Image.BOX),float)
sample=lambda W,n:np.asarray(Image.open(f'{W}/../../outbox/ARC-UI-5793-surface/{n}.png').convert('RGB'),float)@L
def lay(want,wt,W,name,scales,uu,vv,fine=(1.05,.85),tame=None,**kw):
    """want: the original's relief as a share of its tone; wt: where it can be read. The new relief, brought to the original's strength and places"""
    up=lambda a,n=1:ndi.map_coordinates(a,[vv-.5,uu-.5],order=n,mode='nearest')
    sd=np.sqrt(g(want**2*wt,7)/(g(wt,7)+1e-3)+1e-6); G=up(want/np.maximum(sd,.02),3); r=Q.laid(G*.8,sample(W,name),scales,**kw); r-=g(r,14*S/2); r=tame(r) if tame else r
    d=down(r); k=sd/np.sqrt(g(d**2,7)+1e-6); r=r*up(g(k,2)); miss=(want-down(r))*wt; r=r+up(g(miss,fine[0]),3)*fine[1]; k=sd/np.sqrt(g(down(r)**2*wt,7)/(g(wt,7)+1e-3)+1e-6); return r*up(g(k.clip(.6,1.5),3))
def stone(o,mask,cover,uu,vv,W):
    up=lambda a,n=1:ndi.map_coordinates(a,[vv-.5,uu-.5],order=n,mode='nearest'); l=o@L; m=ndi.binary_erosion(mask,iterations=1).astype(float)
    rr=(o[...,0]+4)/(o[...,1]+o[...,2]+8); warm=o[...,0]-1.25*o[...,1]; red=np.clip((g(rr,.6)-.74)/.36,0,1)*(g(l,1.2)<95)*np.clip(g(warm,.7)/9,0,1); red*=(ndi.gaussian_filter((red>.35).astype(float),2.2)>.10); red=np.maximum(red,(g(ndi.grey_closing(red,size=5),.8)>.55)*(g(l,.8)<34)*1.)      # its black clots belong to it
    warmth=ndi.gaussian_filter(np.clip(rr/np.maximum(ndi.percentile_filter(rr,45,size=(5,13)),.3)-1.12,0,1),(2.6,.45)); drip=np.clip((warmth-.09)/.16,0,1)*(l<120)*mask; lb,n=ndi.label(drip>.3,np.ones((3,3))); sl=ndi.find_objects(lb); ok=np.array([False]+[a[0].stop-a[0].start>=7 and (a[1].stop-a[1].start)<=1.3*(a[0].stop-a[0].start) for a in sl]); near=np.zeros(l.shape,bool); near[45:372,185:485]=True; drip*=ok[lb]*near; front=np.arange(400)[:,None]>326; hollow=np.zeros(l.shape,bool); hollow[143:173,438:492]=True; red=red*~(front|hollow); drip=drip*~(front|hollow)*np.where(np.arange(400)[:,None]>318,.6,1); shut=ndi.grey_closing(red,size=(9,3)); shut=shut*np.clip(g(red,1.2)*3-.5,0,1); red=np.where((np.arange(400)[:,None]>148)&(np.arange(400)[:,None]<197)&(np.arange(668)[None]>398)&(np.arange(668)[None]<424),np.maximum(red,shut),red); runs=g(l,(3.,.3))-g(l,(3.,2.6)); red[193:246,396:432]*=np.clip((3-runs)/7,0,1)[193:246,396:432]
    lb,n=ndi.label(red>.3,np.ones((3,3))); big=np.bincount(lb.ravel())>14; big[0]=False; red*=ndi.binary_dilation(big[lb],iterations=1)
    X,Y=np.arange(668)[None],np.arange(400)[:,None]; inside=(X>185)&(X<485)&(Y>18)&(Y<372); red=red*inside; hol=ndi.binary_fill_holes(red>.3)&~(red>.3); lb,_=ndi.label(hol); red=np.where((np.bincount(lb.ravel())<45)[lb]&hol&(Y<200),1.,red)
    for a_,b_,c_,d_ in ((282,245,291,250),(282,258,291,262),(313,259,322,263)): drip[b_:d_,a_:c_]=0; red[b_:d_,a_:c_]*=.3 if d_>255 else 0
    dark=((red>.35)|(drip>.6))&mask; free=m*(1-ndi.binary_dilation(dark,iterations=1)); mean=lambda a,w,s:(g(a*w,s)+.02*g(a*w,8)+1e-4*g(a*w,30))/(g(w,s)+.02*g(w,8)+1e-4*g(w,30)+1e-9)
    T=np.dstack([mean(o[...,c],free,4.) for c in range(3)]); chroma=np.dstack([mean(o[...,c],free,1.3) for c in range(3)]); chroma/=(chroma@L)[...,None]; T=chroma*(T@L)[...,None]*1.03
    bl=dark.astype(float); B=np.dstack([mean(o[...,c],bl,2.5) for c in range(3)]); want=np.where(dark,(l/np.maximum(B@L,8)-1)*.55,l/np.maximum(T@L,8)-1).clip(-.95,1.6)*mask
    r=lay(want,m,W,'stone',(.24,.30),uu,vv,seed=816,fine=(.7,1.05)); field=up(g(red,.35),3); a=np.clip((field-.44-.08*(vv>236)-.20*np.clip(r,-1,1))/.20,0,1)*np.clip(up(g(red,.5))*3.2-.25,0,1); a=g(a,.6); thin=up(ndi.gaussian_filter(drip,(1.,.25)),3); thin=np.clip((thin-.30-.16*np.clip(r,-1,1))/.30,0,1)*.86; a=np.maximum(a,g(thin,.5))
    q=np.exp(np.clip(r,-1,1.4)*1.0)/1.03; q=np.where(r<0,1+r*.92,1+r).clip(.06,2.3); new=np.dstack([up(T[...,c]) for c in range(3)])*q[...,None]
    ck=np.clip((.60-up(g(l/np.maximum(T@L,8),.45),3))/.25,0,1)*((uu>74)&(uu<137)&(vv>215)&(vv<277)); new=new*(1-.72*g(ck,.6)[...,None])
    Bu=np.dstack([up(B[...,c]) for c in range(3)]); Bu=Bu*np.minimum(1,15.5/np.maximum(Bu@L,1))[...,None]; Bu=(Bu@L)[...,None]*(.35*Bu/np.maximum(Bu@L,1)[...,None]+.65*np.array([2.45,.42,.30])); wet=Bu*(1+.8*r)[...,None].clip(.2,1.9); hot=np.clip((r-.62)/.4,0,1)[...,None]; wet=wet+hot*np.array([46.,19.,6.]); return new*(1-a[...,None])+wet*a[...,None],a
def painted(new,uu,vv,keep):
    """the paint without the plaster's marks: thin strokes out, colour edges kept"""
    a=np.dstack([ndi.median_filter(new[...,c],size=9) for c in range(3)]); lum=g(a@L,1.6); ch=np.dstack([g(a[...,c],1.6) for c in range(3)]); ch=ch/np.maximum(ch.sum(2),12)[...,None]
    num=np.zeros(new.shape); den=np.zeros(lum.shape); R=10
    for dy in range(-R,R+1,3):
        for dx in range(-R,R+1,3):
            sh=lambda z:np.roll(z,(dy,dx),(0,1)); w=np.exp(-(dy*dy+dx*dx)/(2*5.5**2)-((sh(lum)-lum)/17)**2/2-((sh(ch)-ch)**2).sum(2)/(2*.022**2)); num+=w[...,None]*sh(a); den+=w
    a=num/den[...,None]; return new*keep[...,None]+a*(1-keep[...,None])
def marks(want):
    """the plaster's real ridges: the original's own long dark marks, each with its places, length and depth; what is short is only grain"""
    a=g(want,.55); bars=np.min([np.mean([ndi.shift(a,(-t*k,-k),order=1,mode='nearest') for k in range(-6,7)],0) for t in(-.7,-.45,-.22,0,.22,.45,.7)],0); full=np.arange(668)>14
    lb,_=ndi.label(ndi.binary_propagation((bars<np.percentile(bars,3))&full,mask=(bars<np.percentile(bars,9))&full),np.ones((3,3))); out=[]
    for k,b in enumerate(ndi.find_objects(lb),1):
        at=((b[1].start+b[1].stop)/2,(b[0].start+b[0].stop)/2)
        if b[1].stop-b[1].start<=19 or (448<at[0]<540 and 238<at[1]<315) or (636<at[0] and 170<at[1]<186): continue      # the castle's masonry is laid apart, below
        v=np.where(lb[b]==k,bars[b],0); xs=np.arange(b[1].start,b[1].stop)+.5; w_=-np.minimum(v,0)**3+1e-12*0; w_=np.maximum(-v,0)**3+1e-12; ys=(w_*(np.arange(b[0].start,b[0].stop)+.5)[:,None]).sum(0)/w_.sum(0); out.append((xs,ndi.gaussian_filter1d(ys,1.6,mode='nearest'),ndi.gaussian_filter1d(-v.min(0),2.5,mode='nearest')))
    out.sort(key=lambda l:l[0][0]); joined=True
    while joined:                       # a ridge the paint interrupts goes on behind it
        joined=False
        for i in range(len(out)):
            for j in range(len(out)):
                if i==j: continue
                A,B=out[i],out[j]; gap=B[0][0]-A[0][-1]
                if 0<gap<17 and not(445<A[0][-1]<542 and 236<A[1][-1]<316) and abs(B[1][0]-A[1][-1])<1.2+gap*.22 and len(A[0])+len(B[0])<330:
                    x=np.arange(A[0][-1]+1,B[0][0]); t=(x-A[0][-1])/gap; mid=(x,A[1][-1]*(1-t)+B[1][0]*t,(A[2][-1]*(1-t)+B[2][0]*t)*.55); out[i]=tuple(ndi.gaussian_filter1d(np.concatenate(q),1.2,mode='nearest') if n else np.concatenate(q) for n,q in enumerate(zip(A,mid,B))); del out[j]; joined=True; break
            if joined: break
    return out
def strokes(lines,shape):
    import finish as FN
    big=(shape[0]+80,shape[1]+80); q=40/S; pen=lambda pts,w,k:FN.pen([([(u+q,v+q) for u,v in pts],w)],big,k)[40:-40,40:-40,0]      # a ridge may run out over the edge
    rng=np.random.default_rng(7); print('ridges',len(lines),'lengths',sorted((int(np.ptp(l[0])) for l in lines),reverse=True)[:12]); dark=np.zeros(shape); lip=np.zeros(shape)
    for x,y,d in lines:
        n=len(x); taper=np.clip(np.minimum(np.arange(n),np.arange(n)[::-1])/min(7,n/4),0,1); f=np.clip((d-.045)/.10,.12,1); wob=ndi.gaussian_filter1d(rng.normal(size=n),1.2)*.35; wd=(.28+.62*f)*(.35+.65*taper)*np.clip(1+.5*ndi.gaussian_filter1d(rng.normal(size=n),2.)*2,.5,1.5); pts=list(zip(x,y+wob)); a=float(np.median(f)); m=pen(pts,wd,2)
        dark=np.maximum(dark,m*(.42+.5*a)); lip=np.maximum(lip,pen([(u,v+.85) for u,v in pts],wd*1.3,2)*(.4+.6*a))
    tone=1+.25*g(rng.normal(size=shape),6)/.047; return np.maximum(g(dark,.7),.55*g(dark,3.))*tone.clip(.4,1.3),g(lip,1.6)
def wall(new,o,cover,uu,vv,W):
    up=lambda a,n=1:ndi.map_coordinates(a,[vv-.5,uu-.5],order=n,mode='nearest'); box=lambda a,b,c,d,s=2.:g(((uu>a)&(uu<c)&(vv>b)&(vv<d)).astype(float),s*S)
    keep=np.zeros(uu.shape)
    for z in ((328,184,398,334),(112,97,206,182),(410,100,570,190),(178,196,258,254)): keep=np.maximum(keep,box(*z))
    nl0=new@L; green=(g(nl0,4)<72)&(g(new[...,0]-new[...,1],4)<5)&(uu>366); keep*=1-g(ndi.binary_opening(green,iterations=4).astype(float),1.5); keep*=1-.75*box(337,281,369,307)
    P=painted(new,uu,vv,keep); pl=P@L; c_=P/np.maximum(P.sum(2),12)[...,None]; gr=lambda a:np.hypot(g(a,1.6,order=(0,1)),g(a,1.6,order=(1,0))); ed_=np.maximum(gr(pl)/5.5,np.maximum(gr(c_[...,0]),gr(c_[...,2]))/.009)      # the paint's own edges stay as crisp as they were drawn
    nl=g(new@L,1.); brown=(new[...,0]/np.maximum(new[...,1],1)>1.32)&(nl<125)&(nl<g(new@L,14)-22); brown=ndi.binary_opening(brown,iterations=1); lb,_=ndi.label(brown); brown=(np.bincount(lb.ravel())>220)[lb]&brown
    crisp=np.clip(g(ndi.binary_dilation((ed_>1)|brown,iterations=4).astype(float),1.5)*1.3,0,1)*(1-keep); clear=np.dstack([ndi.median_filter(new[...,c],size=3) for c in range(3)]); own=ndi.binary_dilation(brown,iterations=5); cap=np.minimum(1,(P@L)*1.07/np.maximum(clear@L,1)); clear=clear*np.where(own,1,cap)[...,None]; o3=[up(g(o[...,c],1.)) for c in range(3)]; fleck=g(((o3[2]>o3[0]+6)&(clear[...,0]>clear[...,2]-4)&~own).astype(float),1.)[...,None]; clear=clear*(1-fleck)+P*fleck; P=P*(1-crisp[...,None])+clear*crisp[...,None]; pd=np.dstack([down(P[...,c]) for c in range(3)]); f=np.dstack([g(o[...,c],3.)/np.maximum(g(pd[...,c],3.),4) for c in range(3)]).clip(.7,1.4); P=P*np.dstack([up(f[...,c]) for c in range(3)]); pd=np.dstack([down(P[...,c]) for c in range(3)])
    l=o@L; p=pd@L; ed=np.hypot(ndi.sobel(p,0),ndi.sobel(p,1))/np.maximum(p,20); wt=np.clip(1.2-ed*1.6,.05,1)*(1-.75*down(keep)); want=(l/np.maximum(p,12)-1); want-=g(want*wt,8)/(g(wt,8)+1e-3); want=want.clip(-.5,.45)*wt
    rng=np.random.default_rng(788); nz=lambda k:(lambda q:q/q.std())(g(rng.normal(size=uu.shape),k)); lines=marks(want*(1-down(keep)*.8)); ink_,lip=strokes(lines,uu.shape)
    jw=(uu>453)&(uu<537)&(vv>238)&(vv<314); jt=up(g(want,(3.,.45))-g(want,(3.,3.)),3); P=P*(1+(np.clip(jt*4.2-.05,0,.28)*g(jw.astype(float),6))[...,None])      # the light upright joints of the wall
    tame=lambda r:(lambda r:(lambda r:r-.85*g(r,(2.2,9)))(r-np.minimum(r+.70,0)*.97-np.maximum(r-.75,0)*.85-.6*np.clip(g(r,(1.2,14)),.25,9)+.15+.10*nz(2.2)+.2*nz(1.1)))(r/r.std())
    jz=g(jw.astype(float),4); course=np.clip((-up(g(want,(.38,1.)),3)-.075)/.17,0,1)**1.15*(1-np.clip(jt*9-.1,0,1)); ink_=ink_*(1-jz)+course*jz*.80; lip=lip*(1-jz)      # the castle's masonry: the original's own short courses, cut by the light joints
    wt=wt*np.where((np.arange(668)[None]<31)&(np.arange(400)[:,None]>209)&(np.arange(400)[:,None]<227),.25,1)
    r=lay(want,wt,W,'plaster',(.36,.5),uu,vv,seed=788,tame=tame,fine=(1.5,.36),step=12,size=30,blur=2.,sg=22.); r=r*.67*(1-.85*keep); quiet=1-.7*keep; out=P*np.clip(1+r,.25,1.6)[...,None]
    return out*(1-(ink_*quiet)[...,None]*np.array([.50,.60,.70]))*(1+.13*(lip*quiet)[...,None]),P,want
def sheet764(new,o,mask,cover,uu,vv):
    """crumpled paper: the original's folds and tones, an even soft grain, only the ink from the enlargement"""
    import relief as RL
    up=lambda a,n=1:ndi.map_coordinates(a,[vv-.5,uu-.5],order=n,mode='nearest'); l=o@L; q=(new@L)/np.maximum(up(g(ndi.percentile_filter(l,65,size=17),3)),30)
    io=l/np.maximum(g(ndi.percentile_filter(l,65,size=17),3),30); lb,_=ndi.label(io<.70,np.ones((3,3))); n=np.bincount(lb.ravel(),weights=((io<.52)).ravel().astype(float)); lb0=lb; near=up(g(ndi.binary_dilation((n>3)[lb]&(lb>0),iterations=1).astype(float),.4))>.35      # ink is where the original has ink
    ink=ndi.binary_propagation((g(q,.8)<.55)&near,mask=(g(q,.8)<.72)&near); lb,_=ndi.label(ink,np.ones((3,3))); ink=(np.bincount(lb.ravel())>60)[lb]&ink; body=ndi.binary_opening(ink,structure=np.hypot(*np.mgrid[-2:3,-2:3])<2.3); sure=up(g(ndi.binary_dilation((io<.60)&((n>9)[lb0]&(lb0>0)),iterations=1).astype(float),.4))>.5; ink=ink&(ndi.binary_dilation(body,iterations=2)|sure); lb,_=ndi.label(ink,np.ones((3,3))); ink=(np.bincount(lb.ravel())>150)[lb]&ink; ink&=~((uu>184)&(uu<196)&(vv>283)&(vv<295)); ink&=~((uu>456.2)&(uu<471)&(vv>84.6+(np.abs(uu-463.5)<2.2)*2.6+(np.abs(uu-467.2)<1.6)*2.4)&(vv<96)); a=np.clip(g(ndi.binary_dilation(ink,iterations=1).astype(float),1.)*1.15,0,1)
    dk=down(a)>.12; far=ndi.binary_dilation(dk,iterations=2); w=(mask&~far).astype(float); inside=ndi.binary_erosion(mask,iterations=1).astype(float); w=np.maximum(w*inside,1e-6)
    fill=lambda s:np.dstack([(g(o[...,c]*w,s)+.05*g(o[...,c]*w,2.5)+1e-3*g(o[...,c]*w,9))/(g(w,s)+.05*g(w,2.5)+1e-3*g(w,9)) for c in range(3)])
    A=fill(.75); B=fill(2.2); T=painted(new,uu,vv,np.zeros(uu.shape)); fd=np.dstack([down(T[...,c]) for c in range(3)]); fd=np.dstack([(g(fd[...,c]*w,1.2)+1e-3*g(fd[...,c]*w,6))/(g(w,1.2)+1e-3*g(w,6)) for c in range(3)]); fo=np.dstack([(g(o[...,c]*w,1.2)+1e-3*g(o[...,c]*w,6))/(g(w,1.2)+1e-3*g(w,6)) for c in range(3)]); T=T*np.dstack([up((fo/np.maximum(fd,10)).clip(.75,1.3)[...,c]) for c in range(3)]); f,_,_=RL.field(o,mask,uu.shape,uu,vv); p=RL.parts(new,o,mask,cover,uu,vv,T); rng=np.random.default_rng(764); nz=lambda k:(lambda z:z/z.std())(g(rng.normal(size=uu.shape),k)); lit=lambda k:(lambda n_:(lambda z:z/z.std())(g(n_,k,order=(1,0))+g(n_,k,order=(0,1))))(rng.normal(size=uu.shape))
    d=(down(T@L)/np.maximum(g(down(T@L),3.2),20)-1)[(w>.5)&(g(w,3.)>.8)].std(); t=(l/np.maximum(g(l,3.2),20)-1)[(w>.5)&(g(w,3.)>.8)].std(); amp=np.sqrt(max(t*t-d*d,1e-4)); print('folds',round(d,4),'original',round(t,4)); paper=T*(1+min(amp,.040)*(.40*p[0]+.62*lit(3.2)+.62*lit(1.7))+.014*nz(.9))[...,None]
    e=np.clip((cover-.9)*10,0,1); rim=ndi.distance_transform_edt(cover>.5)/S; keep=np.clip((1.8-rim)/1.2,0,1)[...,None]; tear=g(((uu>298)&(uu<340)&(vv>255)&(vv<366)&(g(q,2.)<.5)).astype(float),1.)[...,None]; a=np.maximum(np.maximum(a[...,None],keep),tear); import finish as FN; out=paper*(1-a)+new*a; pn=FN.pen([(((214.1,134),(214.2,143),(214.5,152)),(.8,.7,.8)),(((405,101.2),(414,100.9),(424,100.7),(433.6,99.6)),(1.1,.9,.95,.9))],uu.shape,10); return out*(1-pn*.93)+np.array([24.,19.,18.])*pn*.93
if __name__=='__main__':
    import time; W=sys.argv[1]; vv,uu=(np.mgrid[0:1440,0:2406]+.5)/S; desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float)
    for k in sys.argv[2:]:
        t=time.time(); z=np.load(f'{W}/tmp/pre{k}.npz'); new,cover=z['new'].astype(float),z['cover'].astype(float); o=np.asarray(Image.open(f'{W}/in/{k}.png').convert('RGB'),float)
        if k=='816': n,_=stone(o,down(cover)>.5,cover,uu,vv,W)
        elif k=='764': n=sheet764(new,o,down(cover)>.5,cover,uu,vv)
        else: n,P,w=wall(new,o,cover,uu,vv,W); Image.fromarray(P.clip(0,255).astype('uint8')).save(W+'/tmp/paint788.png')
        c=cover[...,None]; Image.fromarray((n.clip(0,255)*c+desk*(1-c)).clip(0,255).astype('uint8')).save(f'{W}/tmp/s{k}.png'); print(k,round(time.time()-t),'s')
