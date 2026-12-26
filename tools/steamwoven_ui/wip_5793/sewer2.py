"""566: the paper anew: the original's tone, its creases as soft light and shade at their own places, the grain of R3, the grid wide and pale; passages, label, frame and letters stay where they are"""
import sys,numpy as np
from PIL import Image
from scipy import ndimage as ndi
W=sys.argv[1];sys.path.insert(0,W+'/tmp');import ragpaper as RP,plan566 as PL
CREASE=float(sys.argv[2]) if len(sys.argv)>2 else .85;GRAIN=float(sys.argv[3]) if len(sys.argv)>3 else .044;OUT=sys.argv[4] if len(sys.argv)>4 else 'p566';KEEP=float(sys.argv[5]) if len(sys.argv)>5 else .3
S=2406/668;g=ndi.gaussian_filter;L=np.array([.299,.587,.114]);z=np.load(W+'/tmp/in566.npz');o,b4,hd=[z[k].astype(float) for k in('o','b4','hd')];cover=z['cover'].astype(float);mask=z['mask']
yy,xx=np.mgrid[0:1440,0:2406];uu,vv=(xx+.5)/S,(yy+.5)/S;up=lambda a,k=1:ndi.map_coordinates(a,[vv-.5,uu-.5],order=k,mode='nearest');clip=lambda a:np.clip(a,0,1)
GX=np.arange(110,590,32.);GY=np.arange(60,372,32.);X,Y=np.arange(668)+.5,np.arange(400)+.5
near=lambda q,at:np.abs(q[...,None]-at).min(-1)
LET=.60
# what is drawn, on the original and on the sheet
sat=(o[...,0]-o[...,2]);ol=o@L;b4l=b4@L;hdl=hd@L
PLAN=PL.plan(o); wb=lambda sd:(lambda q:q/q.std())(g(np.random.default_rng(sd).normal(size=uu.shape),14)); q=PL.drawn(PLAN)>.5; PASS=q.copy()
lbl=clip((g(b4[...,0]-b4[...,2],1.)-34)/14)*((uu>434)&(vv>304)&(uu<580)&(vv<370)); q=q|(ndi.binary_opening(lbl>.5,np.ones((9,9)))); olive=clip((g(q.astype(float),.7)-.5)*1.4+.5)*cover
ob=np.asarray(Image.fromarray(olive.astype('f4')).resize((668,400),Image.BOX),float)
ys,xs=np.nonzero(ob[300:]>.5);box=(438,309,576,366);ly,lx=np.nonzero((ob>.5)&(np.arange(668)[None]>435)&(np.arange(400)[:,None]>305));x0,x1,y0,y1=lx.min(),lx.max()+1,ly.min(),ly.max()+1;print('label',x0,y0,x1,y1)
ed=lambda a,lo,hi:lo+np.argmax(a[lo:hi]>.5); cx=slice(int((x0+20)*S),int((x1-20)*S)); cy_=slice(int((y0+15)*S),int((y1-15)*S)); pr=q.astype(float); py=pr[:,cx].mean(1); px=pr[cy_].mean(0); m_=int((y0+y1)/2*S); n_=int((x0+x1)/2*S)
run=lambda a,lo,hi:(lambda w_:(lo+w_[0],lo+w_[-1]+1))(np.nonzero(a[lo:hi]>.5)[0]); t0,t1=run(py,int((y0-3)*S),m_); b0,b1=run(py,m_,int((y1+3)*S)); l0,l1=run(px,int((x0-3)*S),n_); r0,r1=run(px,n_,int((x1+3)*S)); print('label frame',t0,t1,b0,b1,l0,l1,r0,r1)
rec=lambda x_,y_,X_,Y_:((xx>=x_)&(xx<X_)&(yy>=y_)&(yy<Y_)); fz=rec(l0-9,t0-9,r1+9,b1+9); fq=rec(l0,t0,r1,b1)&~rec(l1,t1,r0,b0); olive=np.where(fz,clip((g(fq.astype(float),.7)-.5)*1.6+.5),olive); ob=np.asarray(Image.fromarray(olive.astype('f4')).resize((668,400),Image.BOX),float)
inl=(X[None]>x0+6)&(X[None]<x1-6)&(Y[:,None]>y0+6)&(Y[:,None]<y1-6);INL=(uu>x0+3)&(uu<x1-3)&(vv>y0+3)&(vv<y1-3)
border=(np.minimum(np.abs(X-85),np.abs(X-582.5))[None]<1.6)|(np.minimum(np.abs(Y-34.5),np.abs(Y-366.5))[:,None]<1.6)
grid=((near(X,GX)<1.6)[None]|(near(Y,GY)<1.6)[:,None])&~inl
letter=inl&(ol<g(ndi.percentile_filter(ol,70,size=15),2)*.80);letter=ndi.binary_dilation(letter)
outl=ndi.binary_dilation(PLAN,np.ones((7,7)))|ndi.binary_dilation(ob>.05,iterations=2)
def low(sel,s):
    w=sel.astype(float);return np.dstack([(g(o[...,c]*w,s)+.02*g(o[...,c]*w,8)+1e-5*g(o[...,c]*w,40))/(g(w,s)+.02*g(w,8)+1e-5*g(w,40)+1e-12) for c in range(3)])
inside=ndi.binary_erosion(mask,iterations=1);plain=inside&~outl&~border&~grid&~inl;T1=low(plain,3.);T2=low(inl&~letter&(ob<.02),3.);T3=low(ob>.97,2.2)
U=lambda t:np.dstack([up(t[...,c]) for c in range(3)]);T=np.where(INL[...,None],U(T2),U(T1));TO=U(T3)
# creases: light and shade of the paper, its finest ripple left behind, without the grid and the drawing
drawn=(ndi.distance_transform_cdt(~PASS,'chessboard')<13)|ndi.binary_dilation(olive>.1,iterations=5)|(INL&(up(letter.astype(float))>.1))|(near(uu,np.array([85,582.5]))<1.5)|(near(vv,np.array([34.5,366.5]))<1.5)|(ndi.distance_transform_edt(np.pad(cover>.5,1))[1:-1,1:-1]<12)
w=(~drawn).astype(float);h=g(hdl,1.1)
def rat(a,s):q=g(a*w,s)/(g(w,s)+1e-3);return np.where(drawn,0,a/np.maximum(q,8)-1)
c=rat(h,11.)
for ax,q,at in((0,uu,GX),(1,vv,GY)):                 # the grid of that picture is taken off along each line
    band=clip((2.6-near(q,at))*3);sg=(30,.6) if ax==0 else (.6,30);line=g(c*w,sg)/(g(w,sg)+1e-3);c=c-band*line
fill=c.copy();ww=w.copy()
for dy,dx in((41,17),(-41,-17),(23,-57),(-31,63),(83,29),(-77,-45),(120,-90),(-130,70),(190,30),(-190,-30),(60,240),(-60,-240),(40,360),(-40,-360),(150,-420)):      # under the drawing: paper of near by
    t=(ww<.5)&(np.roll(ww,(dy,dx),(0,1))>.5);fill[t]=np.roll(c,(dy,dx),(0,1))[t];ww[t]=1
soft=ndi.distance_transform_edt(~drawn);ownc=up(np.where(plain,ol/np.maximum(low(plain,3.)@L,1)-1,0),3)
own0=np.where(ww>0,up(np.where(plain,ol/np.maximum(low(plain,3.)@L,1)-1,0),3),0); hv=up(plain.astype(float)); c=fill/fill.std()+.8*hv*own0/own0[~drawn].std(); os_=(ol/np.maximum(T1@L,1)-1)[plain].std();cs=np.asarray(Image.fromarray(c.astype('f4')).resize((668,400),Image.BOX),float)[plain].std();print('crease spread original',os_.round(3),'laid',cs.round(3))
r=np.corrcoef((ol/np.maximum(T1@L,1)-1)[plain],np.asarray(Image.fromarray(c.astype('f4')).resize((668,400),Image.BOX),float)[plain])[0,1];print('likeness to the original creases',r.round(3))
def line(k,an,n): r=n//2; y,x=np.mgrid[-r:r+1,-r:r+1].astype(float); u=x*np.cos(an)+y*np.sin(an); v=-x*np.sin(an)+y*np.cos(an); w_=np.clip(1.1-np.abs(v),0,1)*np.exp(-(u/(n/4.5))**2); return ndi.convolve(k,w_/w_.sum(),mode='nearest') if n<8 else __import__('scipy.signal',fromlist=['x']).fftconvolve(k,w_/w_.sum(),'same')
R=np.stack([line(c.astype('f4'),np.pi*a_/18,37) for a_ in range(18)]); b_=np.abs(R).argmax(0)[None]; R=np.take_along_axis(R,b_,0)[0]; th=.55*R.std(); R=np.sign(R)*np.maximum(np.abs(R)-th,0); print('crease lines',R.std())
c=(R/R.std()+KEEP*c/c.std()); c=c/c.std()*CREASE*os_
grain=RP.paper(uu.shape,seed=566,**RP.KINDS['V1']); FL=RP.flecks(uu.shape,566)
c=np.where(c>0,.20*np.tanh(c/.20),.135*np.tanh(c/.135)); rel=c+GRAIN*grain
# grid
a=np.zeros(uu.shape);rng=np.random.default_rng(566);wob=lambda n:(lambda q:q/q.std())(ndi.gaussian_filter1d(rng.normal(size=n),25))
for ax,at in((0,GX),(1,GY)):
    for k in at:
        q=(uu if ax==0 else vv);e=.05*(wob(1440)[:,None] if ax==0 else wob(2406)[None]);p=clip((1.05-np.abs(q-k-e))*S/1.8+.5);i=int(k);seg=(ol/np.maximum(T1@L,1));v=seg[:,i-1:i+1].mean(1) if ax==0 else seg[i-1:i+1].mean(0)
        ok=(plain[:,i-3:i-1].all(1)|plain[:,i+1:i+3].all(1)) if ax==0 else (plain[i-3:i-1].all(0)|plain[i+1:i+3].all(0));dep=(g((1-v)*ok,7.)+.13*.02)/(g(ok.astype(float),7.)+.02);dep=np.clip(.95*dep,.10,.165);f=np.interp((np.arange(1440 if ax==0 else 2406)+.5)/S-.5,np.arange(len(dep)),dep);a=np.maximum(a,p*(f[:,None] if ax==0 else f[None]))
a=a*~INL;grey=np.array([1.06,1.,.90])
paper=T*(1+rel[...,None])*(1-a[...,None]*grey)*(1-FL[...,None]*np.array([.75,.9,1.]))
pas=TO*(1+1.05*rel[...,None])
new=paper*(1-olive[...,None])+pas*olive[...,None]
# pen: the dark edges of the passages and the thin frame, as they were
oe=(olive>.5); fr=(uu>x0-4)&(uu<x1+4)&(vv>y0-4)&(vv<y1+4); d=ndi.distance_transform_cdt(~PASS,'chessboard').astype(float); pen=np.where(d>0,clip((3.6-d)+.5),0)+.22*np.where(d>0,clip((7.-d)/3.5),0); pen=g(pen.clip(0,1),.6)*(1+.05*wb(3)); pen=pen.clip(0,1)*(d<9)
new_=new; lx=85.5-np.clip((vv-200)/60,0,1); bar=lambda d_:clip((.56-np.abs(d_))*S+.5)
frame=np.maximum(np.maximum(bar(uu-lx)*((vv>33.2)&(vv<367)),bar(uu-582.5)*((vv>34)&(vv<367.6))),np.maximum(bar(vv-34.5)*((uu>85)&(uu<583)),bar(vv-366.5)*((uu>84)&(uu<583))))*(.86+.06*wb(5)).clip(.6,1)
new=new*(1-.92*pen[...,None])+np.array((26,24,16))*.92*pen[...,None]
new=new*(1-frame[...,None])+np.array((60,53,32))*frame[...,None]
# letters
bgh=ndi.percentile_filter(g(hdl,2)[::4,::4],75,size=15).repeat(4,0).repeat(4,1)[:1440,:2406]; hdr=g(hdl,.7)/np.maximum(bgh,1); deep=(uu>x0+9)&(uu<x1-9)&(vv>y0+11)&(vv<y1-11)
body=ndi.binary_closing(hdr<LET,iterations=2)&deep; lb,_=ndi.label(body); sz=np.bincount(lb.ravel()); kk=sz>900; kk[0]=False; body=kk[lb]; body=ndi.binary_fill_holes(body&True) if False else body; lt=clip((g(body.astype(float),1.1)-.5)*2.2+.5)*.93
lt=g(__import__("tarant").letters(),.6)*.88; lcol=np.median(o[ndi.binary_erosion(letter)&(ol<np.percentile(ol[letter],30))],0)*.86;print('letter colour',lcol)
new=new*(1-lt[...,None])+(lcol*(1+.8*rel[...,None]))*lt[...,None]
new=new.clip(0,255);
np.savez(W+f'/tmp/{OUT}.npz',new=new.astype('f4'),olive=olive.astype('f4'),pen=pen.astype('f4'),lt=lt.astype('f4'))
sh=np.asarray(Image.open(W+'/tmp/n566.png').convert('RGBA'),float);A=sh[...,3:]/255
ins=ndi.binary_fill_holes((A[...,0]>.995)&((sh[...,:3]@L)>45)); ins=ndi.binary_closing(np.pad(ins,15),np.ones((13,13)))[15:-15,15:-15]&(A[...,0]>.995)|((yy>=102)&(yy<140)&(xx>=284)&(xx<2122)); ins=ndi.binary_opening(ins,np.hypot(*np.mgrid[-4:5,-4:5])<4.3); lb,_=ndi.label(ins); ins=lb==np.bincount(lb.ravel())[1:].argmax()+1
TOP=101.6+.8*(lambda q_:q_/q_.std())(ndi.gaussian_filter1d(np.random.default_rng(12).normal(size=2406),5))[None]; ins=np.where((xx>=286)&(xx<2120)&(yy<130),yy>=TOP,ins&(yy>=101)); cv=g(ins.astype(float),.7)[...,None]; shade=np.where(yy[...,None]<104,0,A); up_A=np.maximum(cv,np.where((sh[...,:3]@L)[...,None]<45,shade,0)); q=np.where(up_A>0,new*cv/np.maximum(up_A,1e-3),0); sh[...,3]=up_A[...,0]*255
sheet=np.dstack([q.clip(0,255),sh[...,3]]).round().astype('uint8');Image.fromarray(sheet,'RGBA').save(W+f'/tmp/{OUT}.png')
Image.alpha_composite(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGBA'),Image.fromarray(sheet,'RGBA')).convert('RGB').save(W+f'/tmp/{OUT}_desk.png')
