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
    red[312:321,374:404]*=(np.abs(np.arange(374,404)-383)<3)[None]; red[32:36,286:291]=1; 
    drip[311:322,374:404]*=(np.abs(np.arange(374,404)-383)<2)[None]
    dark=((red>.35)|(drip>.6))&mask; free=m*(1-ndi.binary_dilation(dark,iterations=1)); mean=lambda a,w,s:(g(a*w,s)+.02*g(a*w,8)+1e-4*g(a*w,30))/(g(w,s)+.02*g(w,8)+1e-4*g(w,30)+1e-9)
    lf=mean(l,free,1.1); low_=ndi.binary_opening(lf<50,iterations=1)&mask; lbk,_=ndi.label(low_,np.ones((3,3))); low_=(np.bincount(lbk.ravel())>220)[lbk]&low_; low_=ndi.binary_fill_holes(low_); ta,tb=[np.dstack([mean(o[...,c],free*k_+1e-7*free,4.) for c in range(3)]) for k_ in(~low_,low_)]; T=np.where(low_[...,None],tb,ta); chroma=np.dstack([mean(o[...,c],free,1.3) for c in range(3)]); chroma/=(chroma@L)[...,None]; T=chroma*(T@L)[...,None]*1.03; Ta,Tb=[chroma*(t_@L)[...,None]*1.03 for t_ in(ta,tb)]
    bl=dark.astype(float); B=np.dstack([mean(o[...,c],bl,2.5) for c in range(3)]); want=np.where(dark,(l/np.maximum(B@L,8)-1)*.55,l/np.maximum(T@L,8)-1).clip(-.95,1.6)*mask
    import hewn as H; X_,Y_=np.arange(668)[None]+.5,np.arange(400)[:,None]+.5; zone=lambda *q:g(np.any([((X_>x0)&(X_<x1)&(Y_>y0)&(Y_<y1)) for x0,y0,x1,y1 in q],0).astype(float),3.)
    carved=zone((70,146,186,184),(368,136,524,176),(180,14,372,54),(372,18,470,48))      # where the original's meander runs
    w1=g(want,.45); hb=lambda k:np.min([np.mean([ndi.shift(w1,(-t*j,-j) if k else (-j,-t*j),order=1,mode='nearest') for j in range(-4,5)],0) for t in(-.12,0,.12)],0); cut=np.minimum(hb(1),hb(0)); rise=np.maximum(-np.minimum(0,0),0)
    hl=lambda k:np.max([np.mean([ndi.shift(w1,(-t*j,-j) if k else (-j,-t*j),order=1,mode='nearest') for j in range(-4,5)],0) for t in(-.12,0,.12)],0); lit=np.maximum(hl(1),hl(0)); mean_=g(want,5.); cut=np.clip(-(cut-np.minimum(mean_,0)*.6)-.13,0,.75)*carved; lit=np.clip(lit-np.maximum(mean_,0)*.6-.16,0,.6)*carved
    sd=np.sqrt(g(want**2*m,8)/(g(m,8)+1e-3)+1e-6); chip,grit,pores,lip=H.stone(uu.shape); near_=up(ndi.binary_dilation(low_,iterations=2).astype(float))>.5; night=np.clip((50-up(lf,3)+3.*chip+2*grit)/7+.5,0,1)*near_; night=np.maximum(night,(up(ndi.binary_erosion(low_,iterations=3).astype(float))>.5)*1.); night=g(night,.7); cz=up(carved); own=up(g(want,.75),3)
    r=own*(.55+.2*cz)+up(sd).clip(.16,.42)*(1.12*chip*(1-.5*cz)+.36*grit)*(1+.75*night)+.2*lip-.60*pores*(1-.6*cz); r=r-g(r,40)*.3; cu3=up(cut,3)+.012*chip; groove=np.clip((cu3-.075)/.075,0,1)*np.clip(.45+2.2*g(np.maximum(cu3,0),2),0,1); li3=up(lit,3)+.012*chip; edge_=np.clip((li3-.07)/.12,0,1)*np.clip(.3+1.6*g(np.maximum(li3,0),2),0,.8); sm=np.clip((cu3-.055)/.07,0,1); sm=g(sm*sm*(3-2*sm),.8); wall_=-(np.gradient(sm,axis=0)*.78+np.gradient(sm,axis=1)*.62); deep_=np.clip(.35+2.4*g(np.maximum(cu3,0),3),0,1); r=r+deep_*(np.clip(wall_*4.2,-1.3,1.)-.34*sm)+.16*edge_
    q=np.where(r<0,np.exp(1.25*r),1+r*.95).clip(.05,2.2); Tu=np.dstack([up(Ta[...,c])*(1-night)+up(Tb[...,c])*night for c in range(3)]); lp_=-(np.gradient(g(night,1.2),axis=0)); q=q*(1+np.clip(-lp_*2.2,0,.45)-0*lp_)*(1-.55*np.clip(g(np.roll(np.clip(-lp_,0,1),5,0),1.2)*3.2,0,1)); Tu[...,1]=np.minimum(Tu[...,1],Tu[...,0]*1.0); Tu[...,2]=np.minimum(Tu[...,2],Tu[...,0]*.93); dk_=np.clip((34-Tu@L)/22,0,1)[...,None]; Tu=Tu*(1-dk_)+dk_*(Tu@L)[...,None]*np.array([1.04,1.,.90]); lev=up(g(l*m*(1-dark),5)/(g(m*(1-dark),5)+1e-3)); new=Tu*q[...,None]; nl_=down(new@L); lv=g(nl_*m*(1-dark),5)/(g(m*(1-dark),5)+1e-3); new=new*(lev/np.maximum(up(lv),5)).clip(.7,1.6)[...,None]
    ck=np.clip((.70-up(g(l/np.maximum(T@L,8),.45),3))/.25,0,1)*((uu>74)&(uu<137)&(vv>215)&(vv<277)); new=new*(1-.86*g(ck,.6)[...,None])
    # blood soaked in: it takes the stone's own relief and has no shine; the runs keep the original's number and width
    grain=np.clip(.5*chip+.4*grit,-1.5,1.5); body=up(g(red,(.5,.4)),3); a=np.clip((body-.50-.07*grain)/.22,0,1); a=a*np.clip(up(g(red,.5))*3.2-.25,0,1)
    st=ndi.gaussian_filter(np.clip(rr/np.maximum(ndi.percentile_filter(rr,40,size=(5,15)),.3)-1.10,0,1),(2.2,.28)); st=st*(ndi.binary_dilation(drip>.05,np.ones((3,1)))|(red>.2))*(1-(red>.75)); st=st-.55*ndi.gaussian_filter(st,(2.2,1.8)); st[52:78,374:381]*=.62; run=np.clip((up(st,3)-.085-.02*grain)/.10,0,1)*(1-.18*np.clip(-grain,0,1)); import finish as FN; run=np.maximum(run,.8*FN.pen([(((424.4,169),(424.6,176),(424.5,183)),(.8,.9,.5)),(((427.6,170),(427.7,177),(427.5,186)),(.8,.9,.4))],uu.shape,3)[...,0]); a=np.maximum(a,.88*run)
    Bu=np.dstack([up(B[...,c]) for c in range(3)]); lb_=(Bu@L).clip(9,17); wet=lb_[...,None]*(.45*Bu/np.maximum(Bu@L,1)[...,None]+.55*np.array([2.55,.40,.28]))*np.where(r<0,np.exp(1.5*r),1+1.15*r).clip(.2,1.9)[...,None]; return new*(1-.95*a[...,None])+wet*.95*a[...,None],a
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
        n=len(x); taper=np.clip(np.minimum(np.arange(n),np.arange(n)[::-1])/min(7,n/4),0,1); f=np.clip((d-.045)/.10,.12,1); wob=ndi.gaussian_filter1d(rng.normal(size=n),1.2)*.75; wd=(.28+.62*f)*(.35+.65*taper)*np.clip(1+.5*ndi.gaussian_filter1d(rng.normal(size=n),2.)*2,.5,1.5); pts=list(zip(x,y+wob)); a=float(np.median(f)); m=pen(pts,wd,2)
        dark=np.maximum(dark,m*(.42+.5*a)); lip=np.maximum(lip,pen([(u,v+.85) for u,v in pts],wd*1.3,2)*(.4+.6*a))
    tone=1+.25*g(rng.normal(size=shape),6)/.047+.38*(lambda q:q/q.std())(g(rng.normal(size=shape),(1.2,3.2))); return np.maximum(g(dark,.7),.55*g(dark,3.))*tone.clip(.05,1.35),g(lip,1.6)
def wall(new,o,cover,uu,vv,W):
    up=lambda a,n=1:ndi.map_coordinates(a,[vv-.5,uu-.5],order=n,mode='nearest'); box=lambda a,b,c,d,s=2.:g(((uu>a)&(uu<c)&(vv>b)&(vv<d)).astype(float),s*S)
    keep=np.zeros(uu.shape)
    for z in ((328,184,398,334),(112,97,206,182),(410,100,570,190),(178,196,258,254)): keep=np.maximum(keep,box(*z))
    nl0=new@L; green=(g(nl0,4)<72)&(g(new[...,0]-new[...,1],4)<5)&(uu>366); keep*=1-g(ndi.binary_opening(green,iterations=4).astype(float),1.5); keep*=1-.15*box(337,281,369,307)
    md=np.dstack([ndi.median_filter(new[::2,::2,c],size=13).repeat(2,0).repeat(2,1) for c in range(3)]); bare=(md@L<62)&(md[...,1]>md[...,0]*1.0)&box(318,170,406,340,.5).astype(bool); loose=ndi.binary_opening((md@L<86)&(md[...,0]<md[...,1]*1.16)&(uu>318)&(uu<406)&(vv>170)&(vv<312),iterations=4); bare=ndi.binary_dilation(ndi.binary_propagation(ndi.binary_opening(bare,iterations=5)&loose,mask=loose),iterations=2); keep=keep*(1-g(bare.astype(float),1.2))      # the empty dark ground round the figure has no specks
    P=painted(new,uu,vv,keep); pl=P@L; c_=P/np.maximum(P.sum(2),12)[...,None]; gr=lambda a:np.hypot(g(a,1.6,order=(0,1)),g(a,1.6,order=(1,0))); ed_=np.maximum(gr(pl)/5.5,np.maximum(gr(c_[...,0]),gr(c_[...,2]))/.009)      # the paint's own edges stay as crisp as they were drawn
    nl=g(new@L,1.); brown=(new[...,0]/np.maximum(new[...,1],1)>1.32)&(nl<125)&(nl<g(new@L,14)-22); brown=ndi.binary_opening(brown,iterations=1); lb,_=ndi.label(brown); brown=(np.bincount(lb.ravel())>220)[lb]&brown
    crisp=np.clip(g(ndi.binary_dilation((ed_>1)|brown,iterations=4).astype(float),1.5)*1.3,0,1)*(1-keep); clear=np.dstack([ndi.median_filter(new[...,c],size=3) for c in range(3)]); own=ndi.binary_dilation(brown,iterations=5); cap=np.minimum(1,(P@L)*1.07/np.maximum(clear@L,1)); clear=clear*np.where(own,1,cap)[...,None]; o3=[up(g(o[...,c],1.)) for c in range(3)]; fleck=g(((o3[2]>o3[0]+6)&(clear[...,0]>clear[...,2]-4)&~own).astype(float),1.)[...,None]; clear=clear*(1-fleck)+P*fleck; P=P*(1-crisp[...,None])+clear*crisp[...,None]; pd=np.dstack([down(P[...,c]) for c in range(3)]); f=np.dstack([g(o[...,c],3.)/np.maximum(g(pd[...,c],3.),4) for c in range(3)]).clip(.7,1.4); P=P*np.dstack([up(f[...,c]) for c in range(3)]); pd=np.dstack([down(P[...,c]) for c in range(3)])
    sh_=np.maximum(box(112,226,345,398,3.),box(398,306,558,398,3.))*(1-keep); od=np.dstack([ndi.map_coordinates(g(o[...,c],.55),[vv-.5,uu-.5],order=3,mode='nearest') for c in range(3)]); od=od@L; pl_=P@L; lo_=.45*pl_+.55*g(od,1.6); t_=np.mgrid[0:P.shape[0],0:P.shape[1]].astype(float); rj=np.random.default_rng(9); t_+=np.array([.55*(lambda q:q/q.std())(g(rj.normal(size=P.shape[:2]),k_)) for k_ in(1.6,3.5)]); lo_=ndi.map_coordinates(lo_,t_,order=1,mode='nearest')
    for _ in range(5): b_=g(lo_,3.0); lp=ndi.laplace(b_); w_=np.clip(np.abs(lp)*3,0,1)*.8; lo_=np.where(lp>0,lo_*(1-.6*w_)+ndi.grey_erosion(lo_,size=3)*.6*w_,lo_*(1-.6*w_)+ndi.grey_dilation(lo_,size=3)*.6*w_)
    lo_=.75*g(lo_,.9)+.25*pl_; P=P*(1+sh_*(np.clip(lo_/np.maximum(pl_,6),.35,2.2)-1))[...,None]
    l=o@L; p=pd@L; ed=np.hypot(ndi.sobel(p,0),ndi.sobel(p,1))/np.maximum(p,20); wt=np.clip(1.2-ed*1.6,.05,1)*(1-.75*down(keep)); want=(l/np.maximum(p,12)-1); want-=g(want*wt,8)/(g(wt,8)+1e-3); want=want.clip(-.5,.45)*wt
    rng=np.random.default_rng(788); nz=lambda k:(lambda q:q/q.std())(g(rng.normal(size=uu.shape),k)); lines=marks(want*(1-down(keep)*.8)); ink_,lip=strokes(lines,uu.shape)
    jw=(uu>453)&(uu<537)&(vv>238)&(vv<314); jt=up(g(want,(3.,.45))-g(want,(3.,3.)),3); P=P*(1+(np.clip(jt*4.2-.05,0,.07)*g(jw.astype(float),6))[...,None])      # the light upright joints of the wall
    tame=lambda r:(lambda r:(lambda r:r-.85*g(r,(2.2,9)))(r-np.minimum(r+.70,0)*.97-np.maximum(r-.75,0)*.85-.6*np.clip(g(r,(1.2,14)),.25,9)+.15+.10*nz(2.2)+.2*nz(1.1)))(r/r.std())
    jz=g(jw.astype(float),4); course=np.clip((-up(g(want,(.38,1.)),3)-.075)/.17,0,1)**1.15*(1-np.clip(jt*9-.1,0,1)); ink_=ink_*(1-jz)+course*jz*.80; lip=lip*(1-jz)      # the castle's masonry: the original's own short courses, cut by the light joints
    wt=wt*np.where((np.arange(668)[None]<31)&(np.arange(400)[:,None]>209)&(np.arange(400)[:,None]<227),.25,1)
    import plaster as PL; w2=g(want,(.45,1.5)); w2=w2/np.sqrt(g(w2**2*wt,9)/(g(wt,9)+1e-3)+1e-5); own=up(np.clip(w2,-2.6,2.6),3); quiet=1-.7*keep; bs=g(want,(.8,2.6)); bs=up(np.clip(bs/np.sqrt(g(bs**2*wt,9)/(g(wt,9)+1e-3)+1e-5),-2.4,2.4),3); r=PL.surface(own,bs,(1-.62*keep)*(1-.25*jz)*(1+.25*np.clip((95-g(P@L,3))/30,0,1))); out=P*np.clip(1+r,.3,1.5)[...,None]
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
