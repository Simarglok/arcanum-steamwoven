import sys; sys.path.insert(0,'tools/steamwoven_ui')
import numpy as np, reading_picture as rp, plank as pk
from pathlib import Path
from PIL import Image, ImageFont
from scipy import ndimage as ndi
W,HD=sys.argv[1:3]; KIND=sys.argv[3] if len(sys.argv)>3 else ''; TONE=True; L=rp.LUMA; S=2406/668; OUT=(1440,2406)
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
XC,YC=319.3,157.5
stone=np.clip(p4[577:597,1224:1248]/np.percentile(p4[577:597,1224:1248].reshape(-1,3),70,axis=0),0,1.02)
gone|=((Xp-XC)/11.6)**4+((Yp-YC)/11.4)**4<1
base=clean(base,gone); base=clean(base,disc)
for a_,b_ in ((324.6,157.0),(312.9,166.3),(326.0,166.4)): y_,x_=int(b_*4)-11,int(a_*4)-14; base[y_:y_+20,x_:x_+24]*=1-(1-stone)*np.clip(np.minimum(np.minimum(np.arange(20),19-np.arange(20))[:,None],np.minimum(np.arange(24),23-np.arange(24))[None])/3.,0,1)[...,None]
def strokes(pts,wd,shape,k,jit=0):
    ys,xs=np.mgrid[0:shape[0],0:shape[1]]; best=np.full(shape,1e9)
    for (x0,y0),(x1,y1) in zip(pts,pts[1:]):
        X_,Y_=(xs+.5)/k-x0,(ys+.5)/k-y0; dx_,dy_=x1-x0,y1-y0; t_=np.clip((X_*dx_+Y_*dy_)/(dx_*dx_+dy_*dy_),0,1); best=np.minimum(best,np.hypot(X_-t_*dx_,Y_-t_*dy_))
    return np.clip((wd/2+jit-best)*k+.5,0,1)
RIV=[(313.4,144.5),(313.9,146.4),(315.2,148.6),(317.2,151.0),(319.3,154.4),(320.1,158.0),(320.6,161.5),(321.3,165.6),(321.7,169.6)]; bx=np.s_[540:720,1180:1380]; loc=[(a_-295,b_-135) for a_,b_ in RIV]
for wd,cc in ((2.3,(30,32,20)),(.6,(126,120,84))): m_=g(strokes(loc,wd,(180,200),4),.6)[...,None]; base[bx]=base[bx]*(1-m_)+np.array(cc)*m_
m_=g(strokes([(320.3-295,195.5-185),(319.0-295,199.5-185),(317.9-295,203-185)],2.1,(180,200),4),.6)[...,None]; b2=np.s_[740:920,1180:1380]; base[b2]=base[b2]*(1-m_)+np.array((26,30,22))*m_
src=p4[1262:1312,636:816]; lit=np.percentile(src.reshape(-1,3),70,axis=0); st=np.clip(src/lit,0,1.05); st=1-(1-st)*np.minimum.outer(np.clip(np.minimum(np.arange(50),49-np.arange(50))/5,0,1),np.clip(np.minimum(np.arange(180),179-np.arange(180))/12,0,1))[...,None]
base[1455:1505,1458:1638]*=st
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
UE=np.array([(0,0),(60,0),(61,585.8),(66,589.2),(70,590),(74,590.4),(79.8,590.6),(86,590.1),(142,590),(144,588.5),(148,588.8),(152,589.8),(163,589.7),(166,588.4),(169.5,585.6),(170.5,0),(176,0),(177,585.6),(180,587.2),(187,588),(190,587),(193,585.6),(194,0),(206,0),(207.5,585.6),(211,587),(215,588),(222,588.3),(226,589.8),(230,588.9),(233,587.8),(236,586.3),(237.4,585.6),(238,0),(268,0),(269,585.8),(277,589.5),(355,589.7),(358.5,588.3),(361.8,585.6),(362.5,0),(400,0)],float)
ys_=np.arange(OUT[0])/S; ue=np.interp(ys_,*UE.T)+np.where(np.interp(ys_,*UE.T)>580,wob(OUT[0],(.13,.10),11,1.6),0); me=585.75+wob(OUT[0],(.10,.07),14,2)-1.6*np.clip((ys_-366)/5,0,1)**2
band=((vv>42)&(vv<374)); main=np.clip((me[:,None]-uu)*S+.5,0,1); under=np.clip((ue[:,None]-uu)*S+.5,0,1)*(uu>580)*np.clip((vv-55)/2,0,1)
cover=np.where(band,cover*main,cover); FIX=((291.5,302.5,29.4,40),(413.5,419.6,29.0,39))
for a_,b_,c_,d_ in FIX: cover=np.maximum(cover,((uu>a_)&(uu<b_))*np.clip((vv-c_-.34*np.sin(uu*.83)-.16*np.sin(uu*2.1+1)-.05*np.sin(uu*5.3))*S+.5,0,1)*(vv<d_))
r9=np.random.default_rng(9); w9=lambda k:(lambda q:q/q.std())(ndi.gaussian_filter1d(r9.normal(size=OUT[1]),k)); lowb=np.interp(uu[0],(366,374,383,392,402,412),(371.2,370.8,370.6,370.8,371.0,371.4))+0*wob(OUT[1],(.10,),2.2)+.30*w9(26)+.24*w9(8)+.17*w9(2.6)+.10*w9(1); HB=np.clip(np.minimum(uu-366,412-uu)/2,0,1)*(vv>360); cover=cover*(1-HB)+np.clip((lowb[None]-vv)*S+.5,0,1)*HB; under=under*band*(1-cover)*~((vv>195)&(vv<224)&(uu<585.2)); cover_main=cover.copy(); cover=np.clip(cover+under,0,1)
cu=rp.resized(cover,(668,400),Image.BOX)>.5
f=lambda z,ax:(z.argmax(ax),z.shape[ax]-1-np.flip(z,ax).argmax(ax))
for n,ax,s in (('top/bottom',0,slice(90,575)),('left/right',1,slice(40,360))):
    for i in(0,1): d=f(cu,ax)[i][s].astype(float)-f(mask,ax)[i][s]; print(n,i,'new minus original: median',np.median(d),'p10/90',np.percentile(d,[10,90]),flush=True)
# 4 broad tone, quarter by quarter
pq=rp.resized(pack,(668,400),Image.BOX); ok=ndi.binary_erosion(mask&cu,iterations=2)
nd=lambda a:~ndi.binary_dilation((a@L)<ndi.percentile_filter(a@L,65,size=13)-20,iterations=1)
cu1=np.hypot(np.arange(668)[None]+.5-CX,np.arange(400)[:,None]+.5-CY); ok&=np.hypot(np.arange(668)[None]+.5-CX,np.arange(400)[:,None]+.5-CY)>30; ok&=((np.arange(668)[None]+.5-XC)/11.5)**4+((np.arange(400)[:,None]+.5-YC)/11.5)**4>1; paper=ok&nd(o)&nd(pq)&(cu1>38)
hl=np.interp(np.arange(OUT[1])/S,*H.T)+wob(OUT[1],(.35,.18),9,2.0); vl=np.interp(np.arange(OUT[0])/S,*V.T)+wob(OUT[0],(.35,.18),9,2.0)
low,right=vv>hl[None],uu>vl[:,None]
lo,ri=(np.arange(400)[:,None]+.5>np.interp(np.arange(668)+.5,*H.T)[None]),(np.arange(668)[None]+.5>np.interp(np.arange(400)+.5,*V.T)[:,None])
hd=np.abs(np.arange(400)[:,None]+.5-np.interp(np.arange(668)+.5,*H.T)[None]+2)<4; vd=np.abs(np.arange(668)[None]+.5-np.interp(np.arange(400)+.5,*V.T)[:,None]+2)<4
new=np.zeros(pack.shape); tone=np.zeros(pack.shape); gains=np.zeros(pack.shape)
def eased(t):                                # beside the strait the shore's green runs over the groove without a step
    w_=(np.clip((vv-146)/5,0,1)*np.clip((236-vv)/8,0,1)*np.clip(1.6-np.abs(uu-vl[:,None])/7,0,1))[...,None]; return t*(1-w_)+np.dstack([g(t[...,c],(3,13)) for c in range(3)])*w_
for a in(0,1):
    for b in(0,1):
        m=(paper&(lo==a)&(ri==b)&~hd&~vd).astype(float)
        def lp(im,s):
            w1,w2=g(m,s),g(m,8); return np.dstack([(g(im[...,c]*m,s)+.02*g(im[...,c]*m,8)+1e-4*g(im[...,c]*m,22)+1e-9*im[...,c])/(w1+.02*w2+1e-4*g(m,22)+1e-9) for c in range(3)])
        to,tp=lp(o,2.6),lp(pq,2.6); here=(low==a)&(right==b)
        gain=np.dstack([up(np.clip(to[...,c]/np.maximum(tp[...,c],1),.3,3)) for c in range(3)]); T=np.dstack([up(to[...,c]) for c in range(3)])
        new[here]=(pack*gain)[here]; gains[here]=gain[here]; tone[here]=T[here]
new=pack*eased(gains); tone=eased(tone)

# paper takes the original's hue; what is drawn keeps its own
ratio=(new@L)/np.maximum(tone@L,1); new*=np.where(ratio<.8,(np.maximum(ratio,.02)/.8)**.25,1)[...,None]; ratio=(new@L)/np.maximum(tone@L,1); green=(new[...,1]/np.maximum(new[...,0],1))/(tone[...,1]/np.maximum(tone[...,0],1)); w=(np.clip((ratio-.55)/.16,0,1)*np.clip((green-1.0)/.03,0,1))[...,None]; new=new*(1-w)+tone*ratio[...,None]*w
now=rp.resized(new,(668,400),Image.BOX); m_=(ok&nd(o)&(cu1>38)).astype(float); gg=lambda a:g(a*m_,7)+1e-3*g(a*m_,25)+1e-9*a
new*=np.dstack([up(np.clip(gg(o[...,c])/np.maximum(gg(now[...,c]),1e-6)**1.0,.7,1.5)) for c in range(3)])
m_=m_;ck=lambda t:print(t,rp.resized(new.clip(0,255),(668,400),Image.BOX)[m_>0].mean(0).round(1),'orig',o[m_>0].mean(0).round(1))
ck('after tone')
ns_=lambda sg:(lambda q:q/q.std())(g(rng.normal(size=OUT),sg))
# 4b the paper as its own layer: the pack gives the ink only
def cl01(v): return np.clip(v,0,1)
def big_of(m,least):
    lb,_=ndi.label(m); q_=np.bincount(lb.ravel())>least; q_[0]=False; return q_[lb]
def small_holes(m,most=350):
    lb,_=ndi.label(~m); return m|(np.bincount(lb.ravel())<most)[lb]
if KIND:
    q=(new@L)/np.maximum(tone@L,1); hue=(new[...,2]/np.maximum(new[...,0],1))/(tone[...,2]/np.maximum(tone[...,0],1)); red=(new[...,1]/np.maximum(new[...,0],1))/(tone[...,1]/np.maximum(tone[...,0],1))
    dark=g(q,.7); core=dark<.50; big=ndi.binary_opening(core,iterations=2)
    line_=ndi.binary_closing(dark<.62,iterations=2); lb,n_=ndi.label(line_,np.ones((3,3))); size=np.bincount(lb.ravel()); hit=np.bincount(lb.ravel(),weights=core.ravel()); good=(size>80)&(hit>25); good[0]=False; ink0=good[lb]; ink_=ink0
    # the sea: what the traced coast lines part from the land
    import coast as CO; lo_=o@L; lo_=np.clip(lo_/np.maximum(g(ndi.percentile_filter(lo_,70,size=17),3),40),0,1.1); DARK0=ndi.map_coordinates(lo_,[vv-.5,uu-.5],order=3,mode='nearest'); COAST,land0,far2=CO.coasts(g(DARK0,1.),cover>.5); far1=far2[::2,::2]; sea=(cover>.5)&~land0; wall=far1<6
    thick=ndi.binary_dilation(ndi.binary_propagation(big&ink_,mask=ndi.binary_dilation(big,iterations=3)&(dark<.8)),iterations=1)
    open_=sea|(cover<=.5)|(uu>566)|(((uu-506)/62)**2+((vv-338)/42)**2<1); shore=ndi.distance_transform_edt(open_)/S; near_=sea&(shore<17)&(uu<569)
    wd=ndi.distance_transform_edt(~(wall&ndi.binary_dilation(sea,iterations=8))); free_=wd>30; ink_=ndi.binary_dilation(ink0,iterations=9,mask=ink0|((dark<.80)&free_))&(free_|thick)
    disk=np.hypot(*np.mgrid[-3:4,-3:4])<2.9; stem=ndi.binary_opening(dark<.62,structure=disk); hair=(ndi.distance_transform_edt(~stem)>1.6)&(wd<26)&(sea|(ndi.distance_transform_edt(~sea)<9)); ink_&=~hair; thick&=~hair
    ink_&=~((uu>304)&(uu<332)&(vv>96)&(vv<152)&(ndi.distance_transform_edt(~ndi.binary_opening(dark<.5,iterations=1))>1.5)&(dark>.40)&(uu<326)&~((uu>318)&(vv>120)))
    worm=near_&~thick; ink_&=~worm; ochre=(hue<.72)&(dark>.40)&~sea&(ndi.distance_transform_edt(~wall)<26)&(((uu>330)&(uu<450)&(vv>310))|((uu>445)&(uu<540)&(vv<90))); ink_&=~ndi.binary_opening(ochre,iterations=1)
    sm2=((dark<.74)&(np.abs(uu-319)<27)&(np.abs(vv-160)<26)&(far1>11)&land0&(g(hue,.7)<.86)&~((np.abs(uu-313.5)<4.5)&(vv<149)))|((dark<.74)&(uu>570)); l2,n2=ndi.label(sm2); ink_|=(np.bincount(l2.ravel())>26)[l2]&sm2&~sea|((np.bincount(l2.ravel())>60)[l2]&sm2&(uu>570))
    gold=(g(hue,.8)<.80)&(dark<.92)&sea; gl,n_=ndi.label(ndi.binary_closing(gold,iterations=2),np.ones((3,3))); sl=ndi.find_objects(gl); ok_=np.zeros(n_+1,bool)
    for i,b in enumerate(sl,1):
        ln=np.hypot(b[0].stop-b[0].start,b[1].stop-b[1].start); ok_[i]=ln>26 and (gl[b]==i).sum()<ln*9
    gold=ok_[gl]
    ink_&=~((sea&((uu<135)|((uu>255)&(uu<330)&(vv>335))))|((uu>560)&(uu<571.4)&(vv<295))|((uu>567.5)&(uu<571.4))|((uu>576.3)&(uu<586)&~((uu>577.4)&(uu<583)&(((vv>149.5)&(vv<158.8))|((vv>286.5)&(vv<296)))))|((uu>275.6)&(uu<281)&(vv>50.5)&(vv<56))|((uu>488)&(uu<525)&(vv>266)&(vv<299.3))|((uu>520)&(uu<533)&(vv>266)&(vv<288))|((np.abs(uu-284)<2.6)&((np.abs(vv-142)<2.6)|(np.abs(vv-180)<2.6)))|((uu>258)&(uu<290)&(vv>268)&(vv<285)))
    riv2,ENDS,FREE=CO.rivers(g(DARK0,1.),cover>.5,np.concatenate(list(COAST.values()))); riv1=riv2[::2,::2]; ink_&=riv1>5.5; l4,_n=ndi.label(ink_); sz=np.bincount(l4.ravel()); nr=np.bincount(l4.ravel(),weights=(riv1<24).ravel()); ink_&=~((sz<1500)&(nr>.7*sz))[l4]; mouth=ndi.binary_dilation(ink0&(riv1<20),iterations=1)&~ink_
    keep=ndi.binary_dilation(small_holes(ndi.binary_closing(ink_,iterations=3)&~(near_&~thick))|ink_,iterations=2); keep|=False
    keep|=(uu>449)&(uu<570)&(vv>300)&(vv<374)&big_of((np.abs(hue-1)+np.abs(red-1)*2>.25)&(dark<.9)&(uu>449)&(vv>300),900)     # the cartouche's coloured scrolls
    K_=g(keep.astype(float),.9)[...,None]
    # tone: nothing of the original below about 4 units; in the sea the shade of the shore is hatching, not tone
    oo=o; sea_u=rp.resized(sea.astype(float),(668,400),Image.BOX)>.6; sh_u=rp.resized(shore,(668,400),Image.BOX); calm=np.zeros(new.shape); shade=np.zeros(new.shape[:2])
    for a_ in(0,1):
        for b_ in(0,1):
            here=(low==a_)&(right==b_); m=(ok&nd(o)&(lo==a_)&(ri==b_)&~hd&~vd)
            def lp2(mm,s1,s2): mm=mm.astype(float); w1,w2,w3=g(mm,s1),g(mm,s2),g(mm,40); return np.dstack([(g(o[...,c]*mm,s1)+.03*g(o[...,c]*mm,s2)+1e-4*g(o[...,c]*mm,40))/(w1+.03*w2+1e-4*w3+1e-12) for c in range(3)])
            wk=((np.arange(668)[None]-421)/27)**2+((np.arange(400)[:,None]-283)/18)**2>1
            land_=lp2(m&~sea_u,2.0,7); far_=lp2(m&sea_u&wk&(sh_u>13),2.4,12); all_=lp2((ok&(lo==a_)&(ri==b_))&sea_u&wk&(sh_u>1.6),2.0,7)
            T1=np.dstack([up(land_[...,c]) for c in range(3)]); T2=np.dstack([up(far_[...,c]) for c in range(3)]); T3=np.dstack([up(all_[...,c]) for c in range(3)]); inshore=np.clip((16-shore)/5,0,1)[...,None]
            sea_t=T3*(1-inshore)+np.maximum(T2,T3)*inshore; T4=np.dstack([up(lp2(m&sea_u&wk&(sh_u>9),9,20)[...,c]) for c in range(3)]); sea_t=np.maximum(sea_t,T4*.965); calm[here]=np.where(sea[...,None],sea_t,T1)[here]; shade[here]=(1-(T3@L)/np.maximum(sea_t@L,1)).clip(0,.7)[here]
    broad=np.dstack([g(calm[...,c],38) for c in range(3)]); calm=np.clip(broad*1.025+(calm-broad)*1.25,0,250)
    # clouds: within a quarter the light changes slowly; what is colour (the wash along the shores, the yellow rims) stays
    for a_ in(0,1):
        for b_ in(0,1):
            for c_ in(0,1):
                here=(low==a_)&(right==b_)&(sea==bool(c_))&(cover>.3); w1=g(here.astype(float)[::3,::3],15)+1e-4*g(here.astype(float)[::3,::3],50)+1e-9; SL=np.dstack([ndi.zoom((g((calm[...,c]*here)[::3,::3],15)+1e-4*g((calm[...,c]*here)[::3,::3],50))/w1,3,order=1)[:OUT[0],:OUT[1]] for c in range(3)])
                gr_=np.abs(calm[...,1]/np.maximum(calm[...,0],1)-SL[...,1]/np.maximum(SL[...,0],1)); bl_=np.abs(calm[...,2]/np.maximum(calm[...,0],1)-SL[...,2]/np.maximum(SL[...,0],1)); kk=np.clip((np.maximum(gr_*1.6,bl_)-.045)/.05,0,1); kk=np.ones(OUT) if TONE else .28+.72*g(kk,5); calm=np.where(here[...,None],SL+(calm-SL)*kk[...,None],calm)
    if TONE:                # the sheet's uneven tone is the sample's; its patches end as stains in paper do, along a broken line
        r7=np.random.default_rng(7); n7=lambda k:(lambda q_:q_/q_.std())(g(r7.normal(size=OUT),k)); wx,wy=[1.3*n7(1.6)+2.6*n7(5)+4*n7(14) for _ in(0,1)]; bent=np.dstack([ndi.map_coordinates(calm[...,c],[yy+wy,xx+wx],order=1,mode='nearest') for c in range(3)]); same=ndi.map_coordinates((sea+2*low+4*right).astype(float),[yy+wy,xx+wx],order=0,mode='nearest')==(sea+2*low+4*right); w7=g(ndi.binary_erosion(same&(cover>.9),iterations=5).astype(float),1.5)[...,None]*np.clip((far1/S-1)/2,0,1)[...,None]; calm=calm*(1-w7)+bent*w7
    calm=eased(calm); sm_=g(sea.astype(float),1.2)
    for (a_,b_,c_,d_),t_ in (((309,321,171,226),(135,129,96)),((106,121,262,318),(146,137,96))):      # the green along the shore where the ink hides it from the average
        w_=((uu>a_)&(uu<b_)&(vv>c_)&(vv<d_)).astype(float); w_=g(w_,9)*np.clip((8.5-far1/S)/6,0,1)*g(land0.astype(float),1); w_=w_[...,None]*.85; calm=calm*(1-w_)+np.array(t_)*1.02*w_
    w_=g(((uu>499)&(uu<519)&(vv>114.5)&(vv<127)).astype(float),6); calm=calm*(1-w_[...,None])+np.dstack([g(calm[...,c],10) for c in range(3)])*w_[...,None]; sm_=sm_*(1-w_)+g(sm_,10)*w_
    # grain
    if KIND=='A':
        jx,jy=[(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),s_))*.95 for s_ in ((26,5),(5,26))]; gx=np.sin(2*np.pi*(xx+jx)/3.4); gy=np.sin(2*np.pi*(yy+jy)/3.4); cloth=.5*(gx+gy)+.55*gx*gy; 
        nz_=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg)); grain=.020*cloth*np.clip(1+.55*nz_(6),.1,2.2)+.011*nz_(.6)
    else:
        nz_=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg)); from PIL import ImageDraw as ID
        def fibres(n_f,a_):
            im=Image.new('L',(OUT[1]*2,OUT[0]*2),0); d=ID.Draw(im)
            for _ in range(n_f):
                x,y,t,l_,c_=rng.uniform(0,OUT[1]*2),rng.uniform(0,OUT[0]*2),rng.uniform(0,2*np.pi),rng.uniform(14,52),rng.normal(0,.012); pts=[]
                for _ in range(8): pts.append((x,y)); x+=l_/8*np.cos(t); y+=l_/8*np.sin(t); t+=c_*l_/8
                d.line(pts,fill=int(rng.uniform(90,255)),width=1 if rng.random()<.75 else 2)
            return np.asarray(im.resize((OUT[1],OUT[0]),Image.BOX),float)/255
        grain=.050*fibres(8000,1)-.050*fibres(8000,1)+.0105*nz_(.55)+.003*nz_(3.2)
    spots=np.zeros(OUT)
    for _ in range(150):
        cx,cy,rr,a_=rng.uniform(76,592),rng.uniform(22,372),rng.uniform(.22,.75),rng.uniform(.05,.22); b=np.s_[max(int((cy-3)*S),0):int((cy+3)*S),max(int((cx-3)*S),0):int((cx+3)*S)]; spots[b]=np.maximum(spots[b],a_*np.exp(-(((uu[b]-cx)**2+(vv[b]-cy)**2)/rr**2)**1.5))
    pz=np.load(W+'/tmp/paper13.npz')         # the very paper of the sample the owner chose: its tone, its fibres, its specks
    good13=(pz['sea']==sea)&(pz['cover']>.98)&(cover>.98); near13=ndi.distance_transform_edt(good13); ii=ndi.distance_transform_edt(~ndi.binary_erosion(good13,iterations=2),return_distances=False,return_indices=True); c13=pz['calm'].astype(float); fill=c13[ii[0],ii[1]]; wf=g((near13<2).astype(float),1.2)[...,None]; ok13=((pz['sea'][ii[0],ii[1]]==sea))[...,None]; calm=np.where(ok13,c13*(1-wf)+fill*wf,calm); grain=pz['grain'].astype(float); spots=pz['spots'].astype(float)
    flat=calm*(1+grain-grain.mean())[...,None]*(1-spots[...,None]*np.array([.8,1.,1.25]))
    isle=np.zeros(OUT,bool)
    for k_ in('despair','islet','left'): c_=COAST[k_]; isle|=(uu>c_[:,0].min()/S-1)&(uu<c_[:,0].max()/S+1)&(vv>c_[:,1].min()/S-1)&(vv<c_[:,1].max()/S+1)
    och=(isle&land0)*np.exp(-far1/S/2.6)*.8; och=g(och,1)[...,None]; flat=flat*(1-och*np.array([.06,.24,.52]))
    # the shore: fine horizontal strokes that fade out from the coast
    row=np.floor(vv*S/2.9).astype(int); pos=(vv*S/2.9)%1; per=rng.uniform(0,1,(row.max()+2,400)); brk=ndi.gaussian_filter1d(rng.normal(size=(row.max()+2,OUT[1])),7,axis=1); brk/=brk.std(); lift=ndi.gaussian_filter1d(rng.normal(size=(row.max()+2,OUT[1])),16,axis=1); lift=lift/lift.std()*.07
    ix=np.minimum(xx.astype(int),OUT[1]-1); endj=ndi.gaussian_filter1d(rng.normal(size=(row.max()+2,OUT[1])),30,axis=1); endj/=endj.std(); want=np.clip((shade*1.55+.05+.35*np.exp(-shore/1.3))*np.clip((13+3*endj[row,ix]-shore)/9,0,1),0,.6)*sm_; wide=np.clip(want+.10*brk[row,ix]*(want>.04),0,.62)
    hatch=np.clip((wide/2-np.abs(pos-.5-lift[row,ix]))*2.9+.5,0,1)*(want>.045)*np.clip(wide*8,0,1)*(uu<569)
    flat=flat*(1-hatch[...,None])+flat*np.array([.56,.49,.41])*hatch[...,None]
    # the torn rim keeps its relief
    rim_=np.clip((4.5-ndi.distance_transform_edt(cover>.5)/S)/3,0,1)[...,None]
    r2=(new@L)/np.maximum(tone@L,1); obj=ndi.binary_erosion(ndi.binary_closing(ink_&(wd>24),iterations=4),iterations=3)|(keep&(uu>449)&(vv>300)&(np.abs(hue-1)+np.abs(red-1)*2>.25)); l3,n3=ndi.label(obj); obj=(np.bincount(l3.ravel())>150)[l3]&obj; obj=g(obj.astype(float),1)[...,None]; toP=np.clip((r2-.70)/.20,0,1)[...,None]; lit_=new*(calm/np.maximum(tone,1)).clip(.8,1.25); 
    # the chart's rhumb lines as fine strokes, each laid on the pack's own line
    sig=g(np.clip(1-hue,0,1)*(dark<.95),.8); RAY=((1468,920,1638,1074),(1420,1155,1808,781),(1952,779,2060,877),(1953,627,2060,520),(1808,627,1650,462),(1881,240,1881,572),(1796,332,1846,598),(1625,701,1772,701),(1884,822,1884,943),(2008,701,2060,701),(1735,358,1762,408),(1098,938,1200,1078),(905,1228,937,1312))
    lines_=np.zeros(OUT)
    for x0_,y0_,x1_,y1_ in RAY:
        ln=np.hypot(x1_-x0_,y1_-y0_); nx,ny=-(y1_-y0_)/ln,(x1_-x0_)/ln; t_=np.linspace(0,1,int(ln)); best=(-1,)
        for a_ in range(-9,10):
            for b_ in range(-9,10):
                v_=ndi.map_coordinates(sig,[y0_+ny*a_+t_*(y1_-y0_+ny*(b_-a_)),x0_+nx*a_+t_*(x1_-x0_+nx*(b_-a_))],order=1).mean()
                if v_>best[0]: best=(v_,a_,b_)
        v_,a_,b_=best; p0,p1=(x0_+nx*a_,y0_+ny*a_),(x1_+nx*b_,y1_+ny*b_); lines_=np.maximum(lines_,strokes([p0,p1],1.5,OUT,1.))
    for q_ in ((91.8,308,92.2,367),(96,366,118,344),(100,86,119,76),(114,60,119.5,102),(451,162,483,177),(346,325,358,344),(265,340,260,347.5)): lines_=np.maximum(lines_,strokes([(q_[0]*S,q_[1]*S),(q_[2]*S,q_[3]*S)],1.5,OUT,1.))
    lines_*=~land0
    lines_*=np.clip(.72+.22*nz_(3),0,1)*(~wall); flat=flat*(1-lines_[...,None])+flat*np.array([.70,.60,.30])*lines_[...,None]; drawn_=lit_*(1-toP)+flat*toP; inky=lit_*obj+drawn_*(1-obj)
    # the coast as one clean pen line, from its own core; beside it nothing of the pack is left
    core2=far1<1.5; half=(2.15+.42*nz_(16)+.30*nz_(5)).clip(1.25,3.4)*np.where((uu>480)&(uu<521)&(vv>105)&(vv<142),.72,1); pen=np.clip((half.repeat(2,0).repeat(2,1)-far2)*2+.5,0,1).reshape(OUT[0],2,OUT[1],2).mean((1,3)); beside=np.clip((13-ndi.distance_transform_edt(~core2))/2,0,1)*(1-g((obj[...,0]>.5).astype(float),1))
    K_=K_*(1-beside[...,None]*(1-g(good[lb].astype(float)*(~ndi.binary_dilation(core2,iterations=12)),1)[...,None])); K_=K_*np.clip((riv1-6.5)/2,0,1)[...,None]*(1-g((((uu>443)&(uu<456)&(vv>43)&(vv<97)&land0&(far1>3))|(((uu>569)&(uu<571.3))|((uu>576)&(uu<579)))&(vv>60)&(vv<85)).astype(float),.8))[...,None]; K_=K_*(1-.5*((uu>345)&(uu<395)&(vv>280)&(vv<310)))[...,None]; new=flat*(1-K_)+inky*K_; hr=(4.0+.34*nz_(12)+.24*nz_(4)).repeat(2,0).repeat(2,1)*np.clip(.34+FREE/40,0,1); dn=lambda a_:np.clip(a_*2+.5,0,1).reshape(OUT[0],2,OUT[1],2).mean((1,3)); body=dn(hr-riv2)*(1-pen)*(land0|((far1<3)&~((uu>279)&(uu<287)&(np.abs(vv-278.6)<3)))); core_=dn((1.7+.40*nz_(7)).clip(.7,2.4).repeat(2,0).repeat(2,1)*np.clip((FREE-5)/26,0,1)-riv2-1.*(FREE<9))*np.clip(.80+.26*nz_(10),.25,1); core_=g(core_.astype(float),.35); at_mouth=(uu>275.5)&(uu<285.5)&(np.abs(vv-278.7)<2.2); far_=(far1>3)|at_mouth; wash=np.exp(-(riv1/13)**2)*land0*np.clip(FREE[::2,::2]/30,.25,1); new=new*(1-wash[...,None]*np.array([.19,.09,.13])); core_=core_*far_
    mid_=(riv1<1.6).astype(float); oo_=np.dstack([ndi.map_coordinates(o[...,c],[vv-.5,uu-.5],order=1,mode='nearest') for c in range(3)]); d_=g(mid_,5)+1e-4; WATER=np.dstack([g(oo_[...,c]*mid_,5)/d_ for c in range(3)]); wl_=(WATER@L)[...,None]; WATER=WATER*np.clip(wl_*1.3+10,64,104)/np.maximum(wl_,1)*np.array([.97,1.03,1.02]); print('river water',np.percentile((WATER@L)[riv1<1],(5,50,95)).round()); new=new*(1-body[...,None]*.97)+(np.array((8,9,4))*(1-core_[...,None])+WATER*core_[...,None])*body[...,None]*.97; pen=pen*(1-core_*at_mouth); pt=(pen*np.clip(.965+.03*nz_(4),0,1))[...,None]; new=new*(1-pt)+np.array((6,6,2))*(1+.4*grain[...,None])*pt; new=new*(1-rim_)+old_rim*rim_ if False else new*(1-rim_)+(tone*q[...,None])*rim_; tone=calm
    # places where the pack lost or cut a tree or a pebble: another one of the same drawing
    e_=1-ndi.distance_transform_edt(cover>.5)/S/1.1
    for a_,b_,c_,d_ in FIX: w_=g(((uu>a_-.5)&(uu<b_+.5)&(vv<d_-1)).astype(float),3)[...,None]; new=new*(1-w_)+flat*(1+.22*np.clip(e_,0,1)[...,None])*w_
    for a_ in (94.2,159.9,230.2,297.6): c_=strokes([(575.8,a_),(583.4,a_+.1)],.95,OUT,S)[...,None]*.92; new=new*(1-c_)+np.array((46,30,20))*c_
    c_=strokes([(575.8,366.4),(582,366.4)],.95,OUT,S)[...,None]*.92; new=new*(1-c_)+np.array((46,30,20))*c_
    was=new.copy(); w_=g(((uu>366)&(uu<412)&(vv>364.2)).astype(float),2)[...,None]; new=new*(1-w_)+flat*(1+.30*np.clip(1-ndi.distance_transform_edt(cover>.5)/S/1.3,0,1)[...,None]*np.clip(.6+.5*nz_(1.6),0,1.4)[...,None])*w_
    for sx,sy,hw,hh,tx,ty,wipe in ((431,37.2,3.4,6,417.8,33.5,1),(247,36,4,5.4,298,33.4,1),(431,37.2,3.4,6,233.6,28.9,0),(247,36,4,5.4,217.2,26.6,0),(239.6,328.6,4,5.4,226.2,330.8,1),(392.5,347.1,10.5,2.9,391,369.4,0),(337.6,153,2.7,2,331,160,1),(337.6,153,2.7,2,326,166.2,1),(337.6,153,2.7,2,328.6,175.7,1),(337.6,153,2.7,2,308.8,147,1)):
        n_=lambda v:int(round(v*S)); h_,k_=n_(hh),n_(hw); A_=np.s_[n_(sy)-h_:n_(sy)+h_,n_(sx)-k_:n_(sx)+k_]; B_=np.s_[n_(ty)-h_:n_(ty)+h_,n_(tx)-k_:n_(tx)+k_]
        f_=np.minimum.outer(np.minimum(np.arange(2*h_),2*h_-1-np.arange(2*h_)),np.minimum(np.arange(2*k_),2*k_-1-np.arange(2*k_))); f_=np.clip(f_/3,0,1)[...,None]
        r_=was[A_]/np.maximum(flat[A_],1); r_=1-(1-r_)*f_; ground=new[B_]*(1-f_)+flat[B_]*f_ if wipe else new[B_]; new[B_]=ground*np.minimum(r_,1.6)
# 5 compass and cacti: the original's own drawing at this very scale, from its world map
def printed(cx,cy,wx,wy,hw,hh,k,where,fit=False):
    global new
    x0,x1,y0,y1=[int(v) for v in ((cx-hw)*S,(cx+hw)*S,(cy-hh)*S,(cy+hh)*S)]; q=np.s_[y0:y1,x0:x1]; X,Y=xx[q]+.5-cx*S,yy[q]+.5-cy*S
    soft=g(SMOOTH if fit else world,(.7,.7,0)); sm=np.dstack([ndi.map_coordinates(soft[...,c],[wy+Y*k,wx+X*k],order=3) for c in range(3)]).clip(0,255)
    white=np.percentile(sm.reshape(-1,3),88,axis=0); r_=np.clip(sm/white,0,1); m=where(X/S,Y/S)[...,None]
    d=new[q]*(1-m)+(new[q]*r_**.9)*m; new[q]=d; return q,m
def ring(X,Y): return np.clip((26.9-np.hypot(X+.2,Y-.1))*S/2,0,1)
# the compass, drawn as ink at four times the sheet's scale: rings, ticks and hooks at the original's places, the small signs traced from the original's own larger drawing
CX2,CY2=522.0,194.4
# drawn by Codex from the original's world map (batch ARC-UI-5793-wheel): only its ink, as a factor of the paper
E_=rgb(W+'/../../outbox/ARC-UI-5793-wheel/wheel.png'); yy_,xx_=np.mgrid[0:1254,0:1254]; wc=(616.5,627.0)
inside=np.hypot(xx_-wc[0],yy_-wc[1])<482
for cx_,cy_,rr_ in ((636,118,90),(612,1129,82),(116,607,80),(1129,618,82),(1137,500,45)): inside|=np.hypot(xx_-cx_,yy_-cy_)<rr_
wh=np.clip(E_/np.array([254,248,236]),0,1)**.70; mi=g(inside.astype(float),1.2)[...,None]; lp_=np.dstack([g(wh[...,c],14) for c in range(3)]); WR=[]; rad=np.hypot(*(np.mgrid[0:wh.shape[0],0:wh.shape[1]]-np.array(wh.shape[:2])[:,None,None]/2))/(wh.shape[0]/2); wood_=np.clip((.40-rad)/.03,0,1)[...,None]; wh=np.clip(lp_**1.45*(wh/lp_)**1.9,0,1.0); wh=wh*(1-wood_*(1-np.array([.92,.82,.62]))); band_=np.clip((rad-.635)/.02,0,1)*np.clip((.80-rad)/.02,0,1); WR.append((rad,band_)); wh=1-(1-wh)*mi
kk=1254/264; SZ=300; oy_,ox_=np.mgrid[0:SZ*4,0:SZ*4]; fx,fy=((ox_+.5)/4-SZ/2)*kk+wc[0],((oy_+.5)/4-SZ/2)*kk+wc[1]
WH=np.dstack([ndi.map_coordinates(wh[...,c],[fy-.5,fx-.5],order=1,mode='constant',cval=1) for c in range(3)]).reshape(SZ,4,SZ,4,3).mean((1,3))
x0,y0=int(round(CX2*S))-SZ//2,int(round(CY2*S))-SZ//2; new[y0:y0+SZ,x0:x0+SZ]*=np.clip(WH,0,1)
rw=np.hypot(uu-CX2,vv-CY2); aw=np.arctan2(vv-CY2,uu-CX2); ringb=np.clip((rw-19.6)/.5,0,1)*np.clip((24.5-rw)/.5,0,1); q_=np.clip((new@L)/np.maximum(tone@L,1),0,1); dk=(ringb*np.clip((1.02-q_)/.45,.25,1))[...,None]; new=new*(1-dk*np.array([.38,.50,.68]))
def rim_line(rr,wd,al): return (np.clip((wd/2-np.abs(rw-rr))*S+.5,0,1)*al)[...,None]
sh1=np.clip(.62+.38*np.cos(aw-2.36+np.pi),.25,1); sh2=np.clip(.62+.38*np.cos(aw-.78),.3,1)
for l_ in (rim_line(24.75,.75,.55+.40*sh1),rim_line(27.65,.85,(.45+.50*sh2)*np.clip((np.abs((aw+np.pi/4)%(np.pi/2)-np.pi/4)-.13)/.06,0,1))): new=new*(1-l_)+np.array((26,19,12))*l_
def olive(cx,cy):
    global new
    sh=.30*np.exp(-(((uu-cx-.6)/2.9)**2+((vv-cy-3.7)/.75)**2)); new=new*(1-sh[...,None]*np.array([.75,1,1.15])); near=(np.abs(uu-cx)<4)&(vv-cy>-6)&(vv-cy<4.2); q_=(new@L)/np.maximum(tone@L,1); k=(np.clip((.62-q_)/.15,0,1)*near)[...,None]
    new=new*(1-k)+(new@L)[...,None]*.92*np.array([1.05,1.03,.62])*k
import wheeltone as WT; new=WT.toned(new,tone,o,uu,vv,CX2,CY2)
for (cx,cy),(wx,wy) in zip(CACTI,((1547,486),(1658,455),(1753,440),(1710,492),(1517,540))): printed(cx,cy,wx,wy,5,6,1.08,lambda X,Y:g(((np.abs(X)<3.5)&(Y>-5.1)&(Y<3.9)).astype(float),.7)); olive(cx,cy)
bare=new.copy(); printed(505.5,283,1693.8,1438.6,26,19.5,1.0,lambda X,Y:g((((X>-19)&(X<24))&((Y<15)|((np.abs(X+.5)<4)&(Y<18.6)))).astype(float),1.))      # the figure on the title frame
r_=(new@L)/np.maximum(bare@L,1); r_=r_*(1-np.clip((r_-.80)/.1,0,1))+np.clip((r_-.80)/.1,0,1); new=bare*np.maximum(r_,.05)[...,None]**np.array([.80,1.08,1.6])
hx,hy=(382,385.5,388,390,392.5,394.5,396.5,399,401.5,404),(372,370,368.6,367,366.1,366.2,367.2,368.6,370,372); r8=np.random.default_rng(8); w8=lambda k:(lambda q:q/q.std())(ndi.gaussian_filter1d(r8.normal(size=OUT[1]),k)); top=np.interp(uu[0],hx,hy)+.12*w8(3)+.10*w8(8); hm=np.clip((vv-top[None])*S*.8+.5,0,1)*(uu>382)*(uu<404)*(vv>360); hl_=np.clip(1-(vv-top[None])/1.6,0,1)*np.clip((391-uu)/5,0,1); hm=(hm*(.90-.35*hl_)*np.clip(1+.10*ns_(1.1),0,1.1))[...,None]; new=new*(1-hm)+np.array((38,25,14))*hm      # the hill the paper's edge cuts
r6=np.random.default_rng(6); n6=lambda *k:(lambda q:q/q.std())(g(r6.normal(size=OUT),k if len(k)>1 else k[0])); up_=lowb[None]-vv; deep=.95+.45*n6(3)+.35*n6(1.6,.7); fr=np.clip((deep-up_)*1.6,0,1)*np.clip(np.minimum(uu-368,411-uu)/3,0,1)*(up_>-1); fr=(fr*np.clip(.72+.22*n6(1.4,.6),0,1))[...,None]; fc=np.array((216,192,146))*(1+.10*n6(1.5,.6)[...,None])*(.72+.28*np.clip(up_/.55,0,1))[...,None]; new=new*(1-fr)+fc*fr      # the torn fringe under it, as on the edge beside
sm_b=g(((uu>349)&(uu<390)&(vv>281)&(vv<310)).astype(float),5)[...,None]; sm_t=np.dstack([g(tone[...,c],1) for c in range(3)]); r5=np.clip(new/np.maximum(sm_t,1),.02,1.1); new=new*(1-sm_b)+sm_t*r5*np.clip(r5/.90,0,1)**1.9*sm_b
for a_,b_,c_,d_ in ((576.2,157.3,579.2,159.1),(580.2,157.6,583.6,159.1),(569.4,143,570.3,170),(575.9,161,577,171)): e9=g(((uu>a_)&(uu<c_)&(vv>b_)&(vv<d_)).astype(float),.8)[...,None]; new=new*(1-e9)+tone*(1+.02*ns_(.8)[...,None])*e9
ck('after compass')
t_=np.clip((7-np.hypot((uu-320.3)*1.3,vv-223.5))/2,0,1)*np.clip(((new[...,1]/np.maximum(new[...,0],1))-.93)/.05,0,1); new=new*(1-t_[...,None])+(new@L)[...,None]*np.array([1.09,.99,.79])*t_[...,None]
gr=ns_(1.2); fib_=ns_((1.0,.6)) if False else gr
uo=np.array([np.median(o[int(a):int(b),587:589].reshape(-1,3),axis=0) for a,b in ((66,140),(275,356))]).mean(0); print('under-paper colour',uo.round())
sh_=np.clip((uu-585.6)/2.2,0,1)**.8; edge_=np.clip(1-np.abs(ue[:,None]-uu-.35)/.35,0,1)
strip=uo*1.12*(1+.10*gr[...,None])*(.42+.58*sh_[...,None])*(1+.30*edge_[...,None])
z=np.where(cover>0,under/np.maximum(cover,1e-6),0)[...,None]; new=new*(1-z)+strip*z
burn=np.exp(-np.clip(me[:,None]-uu,0,None)/.55)*band*(cover_main>.3)*(uu>583); new=new*(1-.55*burn[...,None]*(1-z))
w1=lambda k:(lambda q:q/q.std())(ndi.gaussian_filter1d(np.random.default_rng(k).normal(size=OUT[0]),k)); bn=np.median(o[66:350,584:586].reshape(-1,3),axis=0); print('brown of the right edge',bn.round())
br_=(np.clip((uu-583.4-.12*w1(9)[:,None]-.08*w1(3)[:,None])/.8,0,1)*np.clip(.94+.05*gr,0,1)*band*(cover_main>.3))[...,None]*(1-z); new=new*(1-br_)+bn*(1+.09*gr[...,None])*br_
lip=((np.clip((uu-290)/2,0,1)*np.clip((304-uu)/2,0,1)+np.clip((uu-412)/2,0,1)*np.clip((421-uu)/2,0,1))*np.clip(e_*1.5,0,1)*(vv<32)*np.clip(.65+.35*gr,0,1.3))[...,None]; new=new*(1+.34*lip)
# the cross: two strokes of a broad brush in the original's red, ink in this paper
n_l=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg)); jit=.13*n_l(3)+.10*n_l(1.2); BX=np.s_[int(140*S):int(176*S),int(300*S):int(340*S)]; k0=(300,140); 
def brush(p0,p1,wd): return strokes([(p0[0]-k0[0],p0[1]-k0[1]),((p0[0]+p1[0])/2-k0[0]+.12,(p0[1]+p1[1])/2-k0[1]-.1),(p1[0]-k0[0],p1[1]-k0[1])],wd,new[BX].shape[:2],S,jit[BX])
s1_=brush((314.4,151.5),(324.6,164.0),2.9); s2_=brush((324.0,151.3),(313.7,164.1),2.75); 
def dry(p0,p1,s_,seed_):      # the brush lifts: the last fifth of a stroke breaks into bristle streaks
    ux,uy=p1[0]-p0[0],p1[1]-p0[1]; ln_=np.hypot(ux,uy); al_=((uu[BX]-p0[0])*ux+(vv[BX]-p0[1])*uy)/ln_; ac_=((uu[BX]-p0[0])*-uy+(vv[BX]-p0[1])*ux)/ln_
    q_=np.random.default_rng(seed_); ln1=ndi.gaussian_filter1d(q_.normal(size=400),2.2); ln1/=ln1.std(); br_=ln1[np.clip(((ac_+4)*40).astype(int),0,399)]; u_=al_/ln_
    return s_*np.clip(1.0-np.clip((u_-.85)/.24,0,1)*(1.0+.9*br_)-np.clip((.05-u_)/.16,0,1)*(.6+.5*br_),0,1)
s1_=dry((314.7,151.9),(324.1,163.4),s1_,1); s2_=dry((323.7,151.7),(314.2,163.5),s2_,2); red_=np.maximum(s1_,s2_); inner=g(red_,2.2); edge_=np.clip((.97-inner)*1.6,0,1)*red_
dens=(.97+.08*edge_+.10*np.minimum(s1_,s2_)+.05*n_l(5)[BX]); dens*=1-.16*np.clip(n_l(.8)[BX]-.9,0,1.5)
under_=new[BX]; pap=tone[BX]; fac=np.array([120,40,18])/pap; faint=np.clip((under_@L)/np.maximum(pap@L,1),0,1.1); faint=1-(1-faint)*.30
inkd=pap*fac*faint[...,None]; m_c=(red_*np.clip(dens,0,1))[...,None]; new[BX]=under_*(1-m_c)+inkd*(1+.0*m_c)*m_c
# 6 the two folds
O=o@L; free=(ok&nd(o)).astype(float)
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
    width=(1.7 if not along0 else 1.05+1.25*np.clip(A,0,1.3))+.5*patch+.35*fib; on=np.clip((width-np.abs(d-1.2)*1.25)*1.3,0,1)*(d>-.25)*A
    lum=(1+much*np.clip(.75+.45*fib+.25*patch,0,1.6)*on)
    worn=on*np.clip(.55+.9*fib+.5*patch,0,1)*lose; t=np.clip(tone@L,1,None); dark=np.clip((.8-(new@L)/t)/.25,0,1)*worn
    new=new*(1-dark[...,None])+tone*(1.02+.07*fib[...,None])*dark[...,None]; new=new*lum[...,None]*(1-np.clip(on,0,1)[...,None]*np.array([0,.005,.03]))
    crack=np.exp(-(d/.16)**2)*np.clip(.5+.7*patch+.4*fib,0,1)*np.clip(A+.25,0,1); new=new*(1-.42*crack[...,None])
dh,dv=hl[None]-vv,vl[:,None]-uu; AH=np.interp(np.arange(OUT[1])/S,np.arange(668)+.5,amount(0)); AV=np.interp(np.arange(OUT[0])/S,np.arange(400)+.5,amount(1)); print('ridge',AH[::200].round(),AV[::120].round())
ridge(dh,np.clip(.25+.22*((np.arange(OUT[1])>1250)&(np.arange(OUT[1])<1640))+AH/19,0,1.45)[None]*(1-.6*(np.hypot(uu-CX2,vv-CY2)<24.5)),True,.18,.15); below=np.clip((np.arange(OUT[0])/S-np.interp(316,*H.T))/30,0,1)**.7
ridge(dv,(np.clip(.6+AV/22,0,1.5)*below)[:,None],False,.075,np.clip((vv-262)/8,.08,1))
qv=np.clip(.55+.5*ns(14,3),.1,1)*np.clip(1-3*below,0,1)[:,None]; new*=(1-.30*np.exp(-(dv/.17)**2)*qv+.07*np.exp(-((dv-.55)/.35)**2)*qv)[...,None]
new*=(1-.065*np.exp(-np.clip(-dv,0,None)/4.5)*(dv<0)*np.clip((below[:,None]-.55)/.3,0,1))[...,None]
spot=np.hypot(uu-315,vv-194.5)+.5*ns(2,2); sp=np.clip((3.4-spot)/1.2,0,1)[...,None]*.6; new=new*(1-sp)+tone*(1.10+.07*ns(.8,.8)[...,None])*sp
foot=((uu>311)&(uu<322)&(vv>366))[...,None]; new=np.where(foot,np.minimum(new,tone*1.16),new); f2=g(((uu>312.4)&(uu<317.9)&(vv>367.6)).astype(float),1.2)[...,None]; k2=int(7.2*S); lip2=np.roll(new/np.maximum(tone,1),k2,1); new=new*(1-f2)+tone*lip2.clip(.3,1.35)*f2
ck('after folds')
# 7 the names, crisp ink on the finished paper
K=rp.PACK_K; rp.PACK_K=S
k7=face.getlength(rp.TARANT_NAMES[6].text)/160*4.21/761
words=[]; ws=rp.TARANT_NAMES[6].text.split(); ln=[face.getbbox(t)[2]/160*4.04 for t in ws]; gap=(face.getlength(rp.TARANT_NAMES[6].text)/160*4.21-sum(ln))/5; x_=472.48
for t,l_ in zip(ws,ln): words.append(rp.Name(t,x_-(.55 if t=='by' else 0),348.39,4.04,4.18)); x_+=l_+gap
assert gap>.6,gap; assert rp.TARANT_NAMES[6].text.startswith('As ')
for name in (*rp.TARANT_NAMES[:6],*words,*rp.TARANT_NAMES[7:]):
    c=rp.cover_of_letters(name,face,(OUT[1],OUT[0]),(0,0),2); c=np.clip(g(c,.45)*1.55,0,1)[...,None]; new=new*(1-c)+(np.array(rp.INK)+.28*(new-tone))*c
rp.PACK_K=K
import finish; np.savez(W+'/tmp/pre626.npz',new=new.astype('f4'),tone=tone.astype('f4'),cover=cover.astype('f4')); new=finish.done('626',new,tone,o,cover,uu,vv); cover=finish.edge(cover,uu,vv)
np.savez(W+'/tmp/stage'+KIND+'.npz',new=new.astype('f4'),tone=tone.astype('f4'),cover=cover.astype('f4'),hl=hl,vl=vl,at=np.array(at,'f4'))
dark=rp.shade_field(o,wood,mask,(OUT[1],OUT[0])); al=cover+(1-cover)*dark; Image.fromarray(np.dstack([(new.clip(0,255)*(cover/np.maximum(al,1e-6))[...,None]),al*255]).astype('uint8'),'RGBA').save(W+'/tmp/stage'+KIND+'.png')
desk=Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGBA'); Image.alpha_composite(desk,Image.open(W+'/tmp/stage'+KIND+'.png')).convert('RGB').save(W+'/tmp/stage'+KIND+'_desk.png')
