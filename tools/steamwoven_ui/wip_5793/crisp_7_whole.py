import sys; sys.path.insert(0,'tools/steamwoven_ui')
import numpy as np, reading_picture as rp, plank as pk
from pathlib import Path
from PIL import Image, ImageFont
from scipy import ndimage as ndi
W,HD=sys.argv[1:3]; L=rp.LUMA; S=2406/668; OUT=(1440,2406)
rgb=lambda p:np.asarray(Image.open(p).convert('RGB'),float)
o=rgb(W+'/in/626.png'); p4=rgb(HD+'/world-map/panels/tarantmap-f000.png'); pic=rp.PICTURES['sheet.tarantmap']
face=ImageFont.truetype(str(Path(W).parents[1]/rp.FACE[0]),160)
wood=rp.wood_of(pic,pk.bare_plank(Path(W).parents[1])); mask=np.load(W+'/tmp/m626.npy')
g=ndi.gaussian_filter
H=np.array([(60,187),(80,187.5),(104,187.5),(128,189),(152,189.5),(200,190),(224,189.5),(248,189.5),(272,190),(296,192.5),(320,196),(344,196),(392,196.3),(416,198),(440,199),(464,200),(488,198.5),(512,197.5),(536,194.5),(560,194),(600,193)],float)
V=np.array([(10,319),(40,318),(56,318),(72,319.3),(104,319.5),(120,318),(152,317),(200,316.5),(232,315),(256,315.3),(288,315),(304,314.5),(320,315),(336,316),(352,317.5),(390,319)],float)
rng=np.random.default_rng(5793)
def wob(n,amp,*s): return sum(a*(lambda q:q/q.std())(ndi.gaussian_filter1d(rng.normal(size=n),k)) for a,k in zip(amp,s))
# 1 pack's own letters and wrong things out, at the pack's scale
world=rgb(W+'/tmp/world.png')
def clean(im,ink):
    """ink (bool, whole picture): the paper's tone from round it, the paper's texture from random clean places near"""
    ys,xs=np.nonzero(ink); M=150; q=np.s_[max(ys.min()-M,0):ys.max()+M,max(xs.min()-M,0):xs.max()+M]; part,ink=im[q],ndi.binary_dilation(ink[q],iterations=2)
    drawn=ndi.binary_dilation(rp.ink_mask(part),iterations=2)|ink|((part@L)<75); free=(~drawn).astype(float)
    def sm(s): w=g(free,s); return np.dstack([g(part[...,c]*free,s) for c in range(3)]),w[...,None]
    n1,w1=sm(6); n2,w2=sm(30); tone=(n1+.01*n2+1e-9*part)/(w1+.01*w2+1e-9); fine=(part-tone)*free[...,None]
    C=26; R,K=ink.shape; cnt=np.pad(drawn,((1,0),(1,0))).astype(float).cumsum(0).cumsum(1); Y,X=np.mgrid[0:R-C+1:2,0:K-C+1:2]
    tk=cnt[Y+C,X+C]-cnt[Y,X+C]-cnt[Y+C,X]+cnt[Y,X]; sheet=np.zeros(part.shape); wt=np.zeros(ink.shape); b=np.sin(np.pi*(np.arange(C)+.5)/C)**2; b=np.outer(b,b)
    for y in range(0,R,C//2):
        for x in range(0,K,C//2):
            y0,x0=min(y,R-C),min(x,K-C)
            if not ink[y0:y0+C,x0:x0+C].any(): continue
            c=(tk*3+np.hypot(Y-y0,X-x0)*.25+rng.uniform(0,45,Y.shape)); i=np.unravel_index(c.argmin(),c.shape); sheet[y0:y0+C,x0:x0+C]+=fine[Y[i]:Y[i]+C,X[i]:X[i]+C]*b[...,None]; wt[y0:y0+C,x0:x0+C]+=b**2
    m=np.clip(g(ink.astype(float),1),0,1)[...,None]; out=im.copy(); out[q]=part*(1-m)+(tone+sheet/np.sqrt(np.maximum(wt,.15))[...,None])*m; return out
base=p4.copy(); gone=np.zeros(p4.shape[:2],bool)
for name in rp.TARANT_NAMES:
    if name.letters: xs,ys=zip(*name.letters); e=(min(xs)-name.across,min(ys)-name.across,max(xs)+name.across,max(ys)+name.across)
    else: e=(name.x-3,name.y-name.down*.85,name.x+face.getlength(name.text)/160*name.across+3,name.y+name.down*.4)
    if name.text=='The': e=(488,310,522,330.5)
    if name.text=='World of': continue
    if 'Despair' in name.text: q=np.s_[464:498,1966:2145]; gone[q]|=rp.ink_mask(p4[414:548,1916:2195])[50:-50,50:-50]; continue
    x0,y0,x1,y1=[int(v*4) for v in e]; q=np.s_[y0:y1,x0:x1]
    if name.letters: gone[q]|=rp.stroke_mask(p4[q],rp.cover_of_letters(name,face,(x1-x0,y1-y0),(x0,y0)))
    else:
        big=np.s_[y0-80:y1+80,x0-80:x1+80]; k=rp.ink_mask(p4[big]); lb,n=ndi.label(k,np.ones((3,3))); inside=np.zeros(k.shape); inside[80:-80,80:-80]=1
        sh=ndi.mean(inside,lb,np.arange(n+1)); sh[0]=0; gone[big]|=(sh>.75)[lb]
Yp,Xp=np.mgrid[0:1600,0:2672]/4.
CX,CY=522.4,193.8
disc=np.hypot(Xp-CX,Yp-CY)<29
for ax,ay in ((0,-31),(0,31),(-31,0),(31.5,0),(30,-7)): disc|=np.hypot(Xp-CX-ax,Yp-CY-ay)<6
CACTI=((479,39.2),(486.4,34.8),(504.5,42.6),(469.3,66),(493.4,79))
for cx,cy in CACTI: gone|=(np.abs(Xp-cx)<6)&(np.abs(Yp-cy)<8)
gone|=(np.abs(Xp-264.8)<2.9)&(np.abs(Yp-95)<3.4)
notch=(Xp>381)&(Xp<403.5)&(Yp>365)&(Yp<371.6+.5*np.sin(Xp*1.3)+.3*np.sin(Xp*3.1)); gone|=notch
base=clean(base,gone); base=clean(base,disc)
src=p4[1262:1312,636:816]; lit=np.percentile(src.reshape(-1,3),70,axis=0); st=np.clip(src/lit,0,1.05); st=1-(1-st)*np.minimum.outer(np.clip(np.minimum(np.arange(50),49-np.arange(50))/5,0,1),np.clip(np.minimum(np.arange(180),179-np.arange(180))/12,0,1))[...,None]
base[1459:1509,1458:1638]*=st
# 2 places: smooth shift field
pu=rp.resized(p4,(668,400),Image.BOX)
nz=lambda a:np.minimum(g(a@L,.7)-g(a@L,5),8); A,B=nz(o),nz(pu); num=np.zeros((2,400,668)); wt=np.full((400,668),1e-4)
for y in range(22,344,16):
    for x in range(78,560,16):
        a=A[y:y+32,x:x+32]; sc=np.array([[np.corrcoef(a.ravel(),B[y+dy:y+dy+32,x+dx:x+dx+32].ravel())[0,1] for dx in range(-3,4)] for dy in range(-3,4)])
        j,i=np.unravel_index(sc.argmax(),sc.shape)
        if sc.max()<.75 or not(0<i<6 and 0<j<6): continue
        s=lambda l,c,r:.5*(l-r)/(l-2*c+r)
        w=sc.max()-.7; num[0,y+16,x+16]+=w*(j-3+s(sc[j-1,i],sc[j,i],sc[j+1,i])); num[1,y+16,x+16]+=w*(i-3+s(sc[j,i-1],sc[j,i],sc[j,i+1])); wt[y+16,x+16]+=w
ww=g(wt,14)+1e-5; dy,dx=g(num[0],14)/ww,g(num[1],14)/ww
yy,xx=np.mgrid[0:OUT[0],0:OUT[1]].astype(float); uu,vv=(xx+.5)/S,(yy+.5)/S
up=lambda a:ndi.map_coordinates(a,[vv-.5,uu-.5],order=1,mode='nearest')
Dy,Dx=up(dy),up(dx); at=[(vv+Dy)*4-.5,(uu+Dx)*4-.5]
warp=lambda a:np.dstack([ndi.map_coordinates(a[...,c],at,order=3,mode='nearest') for c in range(3)]).clip(0,255)
pack=warp(base)
# 3 the paper's crisp outline
l=g(p4@L,.6); sat=g(p4[...,0]-p4[...,2],1.0); lab,_=ndi.label((l<66)&(sat<30)|(l<26)); edge=np.unique(np.r_[lab[0],lab[-1],lab[:,0],lab[:,-1]]); far=ndi.binary_erosion(np.pad(mask,8,mode='constant'),iterations=6)[8:-8,8:-8].repeat(4,0).repeat(4,1); out=np.isin(lab,edge[edge>0])&~far; body=ndi.binary_fill_holes(rp.largest(~out|notch)); np.save(W+'/tmp/body.npy',body)
cover=ndi.map_coordinates(g(body.astype(float),.7),at,order=1); cover=np.clip((cover-.5)*1.5+.5,0,1)
cu=rp.resized(cover,(668,400),Image.BOX)>.5
f=lambda z,ax:(z.argmax(ax),z.shape[ax]-1-np.flip(z,ax).argmax(ax))
for n,ax,s in (('top/bottom',0,slice(90,575)),('left/right',1,slice(40,360))):
    for i in(0,1): d=f(cu,ax)[i][s].astype(float)-f(mask,ax)[i][s]; print(n,i,'new minus original: median',np.median(d),'p10/90',np.percentile(d,[10,90]),flush=True)
# 4 broad tone, quarter by quarter
pq=rp.resized(pack,(668,400),Image.BOX); ok=ndi.binary_erosion(mask&cu,iterations=2)
nd=lambda a:~ndi.binary_dilation((a@L)<ndi.percentile_filter(a@L,65,size=13)-20,iterations=1)
cu1=np.hypot(np.arange(668)[None]+.5-CX,np.arange(400)[:,None]+.5-CY); paper=ok&nd(o)&nd(pq)&(cu1>38)
hl=np.interp(np.arange(OUT[1])/S,*H.T)+wob(OUT[1],(.35,.18),9,2.0); vl=np.interp(np.arange(OUT[0])/S,*V.T)+wob(OUT[0],(.35,.18),9,2.0)
low,right=vv>hl[None],uu>vl[:,None]
lo,ri=(np.arange(400)[:,None]+.5>np.interp(np.arange(668)+.5,*H.T)[None]),(np.arange(668)[None]+.5>np.interp(np.arange(400)+.5,*V.T)[:,None])
hd=np.abs(np.arange(400)[:,None]+.5-np.interp(np.arange(668)+.5,*H.T)[None]+2)<4; vd=np.abs(np.arange(668)[None]+.5-np.interp(np.arange(400)+.5,*V.T)[:,None]+2)<4
new=np.zeros(pack.shape); tone=np.zeros(pack.shape)
for a in(0,1):
    for b in(0,1):
        m=(paper&(lo==a)&(ri==b)&~hd&~vd).astype(float)
        def lp(im,s):
            w1,w2=g(m,s),g(m,8); return np.dstack([(g(im[...,c]*m,s)+.02*g(im[...,c]*m,8)+1e-4*g(im[...,c]*m,22)+1e-9*im[...,c])/(w1+.02*w2+1e-4*g(m,22)+1e-9) for c in range(3)])
        to,tp=lp(o,2.6),lp(pq,2.6); here=(low==a)&(right==b)
        gain=np.dstack([up(np.clip(to[...,c]/np.maximum(tp[...,c],1),.3,3)) for c in range(3)]); T=np.dstack([up(to[...,c]) for c in range(3)])
        new[here]=(pack*gain)[here]; tone[here]=T[here]

# paper takes the original's hue; what is drawn keeps its own
ratio=(new@L)/np.maximum(tone@L,1); new*=np.where(ratio<.8,(np.maximum(ratio,.02)/.8)**.25,1)[...,None]; ratio=(new@L)/np.maximum(tone@L,1); green=(new[...,1]/np.maximum(new[...,0],1))/(tone[...,1]/np.maximum(tone[...,0],1)); w=(np.clip((ratio-.55)/.16,0,1)*np.clip((green-1.0)/.03,0,1))[...,None]; new=new*(1-w)+tone*ratio[...,None]*w
now=rp.resized(new,(668,400),Image.BOX); m_=(ok&nd(o)&(cu1>38)).astype(float); gg=lambda a:g(a*m_,7)+1e-3*g(a*m_,25)+1e-9*a
new*=np.dstack([up(np.clip(gg(o[...,c])/np.maximum(gg(now[...,c]),1e-6)**1.0,.7,1.5)) for c in range(3)])
ck=lambda t:print(t,rp.resized(new.clip(0,255),(668,400),Image.BOX)[m_>0].mean(0).round(1),'orig',o[m_>0].mean(0).round(1))
ck('after tone')
# 5 compass and cacti: the original's own drawing at this very scale, from its world map
def printed(cx,cy,wx,wy,hw,hh,k,where,fit=False):
    global new
    x0,x1,y0,y1=[int(v) for v in ((cx-hw)*S,(cx+hw)*S,(cy-hh)*S,(cy+hh)*S)]; q=np.s_[y0:y1,x0:x1]; X,Y=xx[q]+.5-cx*S,yy[q]+.5-cy*S
    soft=g(SMOOTH if fit else world,(.7,.7,0)); sm=np.dstack([ndi.map_coordinates(soft[...,c],[wy+Y*k,wx+X*k],order=3) for c in range(3)]).clip(0,255)
    white=np.percentile(sm.reshape(-1,3),88,axis=0); r_=np.clip(sm/white,0,1); m=where(X/S,Y/S)[...,None]
    d=new[q]*(1-m)+(new[q]*r_**.9)*m; new[q]=d; return q,m
def ring(X,Y): return np.clip((26.9-np.hypot(X+.2,Y-.1))*S/2,0,1)
Yw,Xw=np.mgrid[0:2000,0:2000]; rw=np.hypot(Xw-1756.7,Yw-1116.7); med=ndi.median_filter(world[1000:1240,1630:1890],size=(5,5,1)); SMOOTH=world.copy(); k_=np.clip((rw[1000:1240,1630:1890]-84)/3,0,1)[...,None]; SMOOTH[1000:1240,1630:1890]=world[1000:1240,1630:1890]*(1-k_)+med*k_
q,m=printed(CX,CY,1756.7,1116.7,40,40,1.0,ring,True)
def stroke(px,py,rad,wid,ink,a,b0=-181,b1=181):
    global new
    d=np.abs(np.hypot(uu-px,vv-py)-rad); an=np.degrees(np.arctan2(vv-py,uu-px)); span=np.ones_like(an) if b1-b0>=360 else np.clip(np.minimum((an-b0)%360,(b1-an)%360)/8,0,1)*(((an-b0)%360)<(b1-b0))
    c=(np.clip((wid/2-d)*S+.5,0,1)*a*span)[...,None]; new=new*(1-c)+(np.array(ink)+.25*(new-tone))*c
stroke(CX-1.2,CY+.9,26.2,.75,(38,24,14),.92); stroke(CX+.8,CY-.7,26.9,.4,(96,70,42),.75)
for ax,ay,rr,b0,b1 in ((1.4,-29.6,2.9,-240,75),(-.4,30.0,2.9,-75,240),(-29.6,.8,2.9,30,330),(30.1,-.1,2.9,-140,150),(29.6,-6.0,2.7,-100,70)):
    stroke(CX+ax,CY+ay,rr,1.0,(46,30,18),.9,b0,b1); stroke(CX+ax+.5,CY+ay+.4,rr-1.1,.4,(120,92,58),.6,b0+20,b1-20)
stroke(CX+30.6,CY-7,2.6,.55,(40,26,16),.85,-100,80)
t,n_=[np.dstack([g(a[...,c],9) for c in range(3)]) for a in (np.dstack([up(o[...,c]) for c in range(3)])[q],new[q])]; new[q]=new[q]*(1-m)+new[q]*np.clip(t/n_,.6,1.5)*m
def olive(cx,cy):
    global new
    sh=.30*np.exp(-(((uu-cx-.6)/2.9)**2+((vv-cy-3.7)/.75)**2)); new=new*(1-sh[...,None]*np.array([.75,1,1.15])); near=(np.abs(uu-cx)<4)&(vv-cy>-6)&(vv-cy<4.2); q_=(new@L)/np.maximum(tone@L,1); k=(np.clip((.62-q_)/.15,0,1)*near)[...,None]
    new=new*(1-k)+(new@L)[...,None]*.92*np.array([1.05,1.03,.62])*k
for (cx,cy),(wx,wy) in zip(CACTI,((1547,486),(1658,455),(1753,440),(1710,492),(1517,540))): printed(cx,cy,wx,wy,5,6,1.08,lambda X,Y:g(((np.abs(X)<3.5)&(Y>-5.1)&(Y<3.9)).astype(float),.7)); olive(cx,cy)
ck('after compass')
t_=np.clip((7-np.hypot((uu-320.3)*1.3,vv-223.5))/2,0,1)*np.clip(((new[...,1]/np.maximum(new[...,0],1))-.93)/.05,0,1); new=new*(1-t_[...,None])+(new@L)[...,None]*np.array([1.09,.99,.79])*t_[...,None]
# 6 the two folds
O=o@L; free=(paper).astype(float)
def amount(ax):
    P_=np.interp(np.arange(668 if ax==0 else 400)+.5,*(H if ax==0 else V).T); n=len(P_); a,b,wa,wb=[np.zeros(n) for _ in range(4)]
    for i in range(n):
        j=int(P_[i]); g1=np.arange(j-4,j+1); g2=np.r_[np.arange(j-12,j-5)]
        t=(lambda k:(k,i)) if ax==0 else (lambda k:(i,k)); a[i],wa[i]=(O[t(g1)]*free[t(g1)]).sum(),free[t(g1)].sum(); b[i],wb[i]=(O[t(g2)]*free[t(g2)]).sum(),free[t(g2)].sum()
    f=lambda v:ndi.gaussian_filter1d(v,5); return np.clip(f(a)/np.maximum(f(wa),.3)-f(b)/np.maximum(f(wb),.3),0,45)
ns=lambda sy,sx:(lambda q:q/q.std())(g(rng.normal(size=OUT),(sy,sx)))
def ridge(d,A,along0,much,lose=1.0):   # d: units on the lit side of the crease line, A: how bright
    global new
    a,b=(1.6,.8) if along0 else (.8,1.6)
    patch=ns(4,13) if along0 else ns(13,4); fib=ns(.7,2.2) if along0 else ns(2.2,.7)
    width=1.7+.55*patch+.35*fib; on=np.clip((width-np.abs(d-1.2)*1.25)*1.3,0,1)*(d>-.25)*A
    lum=(1+much*np.clip(.75+.45*fib+.25*patch,0,1.6)*on)
    worn=on*np.clip(.55+.9*fib+.5*patch,0,1)*lose; t=np.clip(tone@L,1,None); dark=np.clip((.8-(new@L)/t)/.25,0,1)*worn
    new=new*(1-dark[...,None])+tone*(1.02+.07*fib[...,None])*dark[...,None]; new=new*lum[...,None]*(1-np.clip(on,0,1)[...,None]*np.array([0,.005,.03]))
    crack=np.exp(-(d/.16)**2)*np.clip(.5+.7*patch+.4*fib,0,1)*np.clip(A+.25,0,1); new=new*(1-.42*crack[...,None])
dh,dv=hl[None]-vv,vl[:,None]-uu; AH=np.interp(np.arange(OUT[1])/S,np.arange(668)+.5,amount(0)); AV=np.interp(np.arange(OUT[0])/S,np.arange(400)+.5,amount(1)); print('ridge',AH[::200].round(),AV[::120].round())
ridge(dh,np.clip(.25+.22*((np.arange(OUT[1])>1250)&(np.arange(OUT[1])<1640))+AH/26,0,1.15)[None],True,.19,.4); below=np.clip((np.arange(OUT[0])/S-np.interp(316,*H.T))/30,0,1)**.7
ridge(dv,(np.clip(.6+AV/22,0,1.5)*below)[:,None],False,.165,np.clip((vv-262)/8,.08,1))
qv=np.clip(.55+.5*ns(14,3),.1,1)*np.clip(1-3*below,0,1)[:,None]; new*=(1-.30*np.exp(-(dv/.17)**2)*qv+.07*np.exp(-((dv-.55)/.35)**2)*qv)[...,None]
new*=(1-.065*np.exp(-np.clip(-dv,0,None)/4.5)*(dv<0)*np.clip((below[:,None]-.55)/.3,0,1))[...,None]
spot=np.hypot(uu-315,vv-194.5)+.5*ns(2,2); sp=np.clip((3.4-spot)/1.2,0,1)[...,None]*.6; new=new*(1-sp)+tone*(1.10+.07*ns(.8,.8)[...,None])*sp
ck('after folds')
# 7 the names, crisp ink on the finished paper
K=rp.PACK_K; rp.PACK_K=S
k7=face.getlength(rp.TARANT_NAMES[6].text)/160*4.21/761
words=[]; ws=rp.TARANT_NAMES[6].text.split(); ln=[face.getbbox(t)[2]/160*4.04 for t in ws]; gap=(face.getlength(rp.TARANT_NAMES[6].text)/160*4.21-sum(ln))/5; x_=472.48
for t,l_ in zip(ws,ln): words.append(rp.Name(t,x_,348.39,4.04,4.18)); x_+=l_+gap
assert gap>.6,gap; assert rp.TARANT_NAMES[6].text.startswith('As ')
for name in (*rp.TARANT_NAMES[:6],*words,*rp.TARANT_NAMES[7:]):
    c=rp.cover_of_letters(name,face,(OUT[1],OUT[0]),(0,0),2); c=np.clip(g(c,.45)*1.55,0,1)[...,None]; new=new*(1-c)+(np.array(rp.INK)+.28*(new-tone))*c
rp.PACK_K=K
np.savez(W+'/tmp/stage.npz',new=new.astype('f4'),tone=tone.astype('f4'),cover=cover.astype('f4'),hl=hl,vl=vl,at=np.array(at,'f4'))
dark=rp.shade_field(o,wood,mask,(OUT[1],OUT[0])); al=cover+(1-cover)*dark; Image.fromarray(np.dstack([(new.clip(0,255)*(cover/np.maximum(al,1e-6))[...,None]),al*255]).astype('uint8'),'RGBA').save(W+'/tmp/stage.png')
desk=Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGBA'); Image.alpha_composite(desk,Image.open(W+'/tmp/stage.png')).convert('RGB').save(W+'/tmp/stage_desk.png')
