import sys; sys.path.insert(0,'tools/steamwoven_ui')
import numpy as np, reading_picture as rp, plank as pk
from pathlib import Path; from PIL import Image; from scipy import ndimage as ndi
W,HD,KEY=sys.argv[1:4]; import os; TAG=os.environ.get('TAG',''); SIG=float(sys.argv[4]) if len(sys.argv)>4 else 2.6; L=rp.LUMA; S=2406/668; OUT=(1440,2406); g=ndi.gaussian_filter
R=Path(W).parents[1]; pic=next(p for p in rp.PICTURES.values() if p.art==int(KEY)) if hasattr(next(iter(rp.PICTURES.values())),'art') else rp.PICTURES[KEY]
rgb=lambda p:np.asarray(Image.open(p).convert('RGB'),float); o=rgb(f'{W}/in/{KEY}.png')
NAME={'566':'world-map/panels/tarantsewer','763':'world-map/panels/saltysmap','764':'world-map/panels/tollosmap','788':'world-map/panels/tullamural','806':'world-map/panels/musicboxmap','816':'character-sheet/panels/bloodstone','829':'world-map/panels/vorman'}
if KEY not in ('788','829'): b4=rgb(next((R/rp.ENLARGED_IN).glob(KEY+'*x4plus.png')))
else: b4=rgb(f'{HD}/{NAME[KEY]}-f000.png')
wood=rp.wood_of(pic,pk.bare_plank(R)); mask=rp.object_mask(o,wood,pic.near,pic.rough)
if pic.black: mask=ndi.binary_fill_holes(rp.largest(mask|ndi.binary_opening(rp.fitted_shade(o,wood,np.ones(mask.shape),1.)<pic.black,iterations=6))); hh=mask.copy(); hh[270:360,600:]=np.pad(ndi.binary_closing(np.pad(hh[270:360,600:],14),np.hypot(*np.mgrid[-11:12,-11:12])<11),0)[14:-14,14:-14]; 
if pic.black and KEY=='816':
    from PIL import ImageDraw as ID5
    ip=Image.new('L',(2672,1600),0); ID5.Draw(ip).polygon([(a*4,b*4) for a,b in ((600,272),(646,272),(648,281),(650,290),(649.5,300),(647,306),(642,312),(640,319),(642,326),(646.5,333),(649,340),(646,346),(643,352),(637,359),(631,365),(622,371),(600,371))],fill=255); mask=ndi.binary_fill_holes(mask|(np.asarray(ip.resize((668,400),Image.BOX))>127))
if pic.box: x0,y0,x1,y1=pic.box; mask=np.zeros((400,668),bool); mask[y0:y1,x0:x1]=True
# places
def placed(b4):
    pu=rp.resized(b4,(668,400),Image.BOX); nz=lambda a:np.clip(g(a@L,.7)-g(a@L,5),-25,8); A,B=nz(o),nz(pu); num=np.zeros((2,400,668)); wt=np.full((400,668),1e-4); used=0
    for y in range(3,364,14):
        for x in range(3,632,14):
            if mask[y:y+32,x:x+32].mean()<.8: continue
            a=A[y:y+32,x:x+32]; sc=np.array([[np.corrcoef(a.ravel(),B[y+dy:y+dy+32,x+dx:x+dx+32].ravel())[0,1] for dx in range(-3,4)] for dy in range(-3,4)]); j,i=np.unravel_index(sc.argmax(),sc.shape)
            if sc.max()<.6 or not(0<i<6 and 0<j<6): continue
            s=lambda l,c,r:.5*(l-r)/(l-2*c+r); w=sc.max()-.5; num[0,y+16,x+16]+=w*(j-3+s(sc[j-1,i],sc[j,i],sc[j+1,i])); num[1,y+16,x+16]+=w*(i-3+s(sc[j,i-1],sc[j,i],sc[j,i+1])); wt[y+16,x+16]+=w; used+=1
    ww=g(wt,14)+1e-5; dy,dx=g(num[0],14)/ww,g(num[1],14)/ww
    yy,xx=np.mgrid[0:OUT[0],0:OUT[1]].astype(float); uu,vv=(xx+.5)/S,(yy+.5)/S; up=lambda a:ndi.map_coordinates(a,[vv-.5,uu-.5],order=1,mode='nearest')
    at=[(vv+up(dy))*4-.5,(uu+up(dx))*4-.5]; pack=np.dstack([ndi.map_coordinates(b4[...,c],at,order=3,mode='nearest') for c in range(3)]).clip(0,255)
    return pack,at,used,np.abs(num[0]).max()
yy,xx=np.mgrid[0:OUT[0],0:OUT[1]].astype(float); uu,vv=(xx+.5)/S,(yy+.5)/S; up=lambda a:ndi.map_coordinates(a,[vv-.5,uu-.5],order=1,mode='nearest')
pack,at,used,far_=placed(b4)
# rim
if pic.box: cover=np.clip(np.minimum(np.minimum(uu-x0,x1-uu),np.minimum(vv-y0,y1-vv))*S+.5,0,1); cover=np.where((x1==668)&(uu>600),1,cover) if KEY=='788' else cover
elif KEY not in ('788','829'): f=g(up(mask.astype(float)),2.4); cover=np.clip((f-.55)*5+.5,0,1)
else:
    l=g(b4@L,.6); sat=g(b4[...,0]-b4[...,2],1.); lab,_=ndi.label((l<66)&(sat<34)|(l<26)); e=np.unique(np.r_[lab[0],lab[-1],lab[:,0],lab[:,-1]]); far=ndi.binary_erosion(np.pad(mask,8,mode='constant'),iterations=6)[8:-8,8:-8].repeat(4,0).repeat(4,1); body=ndi.binary_fill_holes(rp.largest(~(np.isin(lab,e[e>0])&~far))); cover=ndi.map_coordinates(g(body.astype(float),.7),at,order=1); cover=np.clip((cover-.5)*1.5+.5,0,1)
def outline(k4,at_):
    l=g(k4@L,.6); sat=g(k4[...,0]-k4[...,2],1.); lab,_=ndi.label((l<66)&(sat<34)|(l<26)); e=np.unique(np.r_[lab[0],lab[-1],lab[:,0],lab[:,-1]]); far=ndi.binary_erosion(np.pad(mask,8,mode='constant'),iterations=3)[8:-8,8:-8].repeat(4,0).repeat(4,1); b_=ndi.binary_fill_holes(rp.largest(~(np.isin(lab,e[e>0])&~far))); c_=ndi.map_coordinates(g(b_.astype(float),.7),at_,order=1); return np.clip((c_-.5)*1.5+.5,0,1)
if KEY in('806','816'):
    k4=rgb(f'{HD}/{NAME[KEY]}-f000.png'); pk2,at2,_,_=placed(k4)
    if KEY=='806':
        d_=up(ndi.distance_transform_edt(mask).astype(float)); share=np.clip((10-d_)/6,0,1); f_=g(up(ndi.binary_erosion(mask,iterations=1).astype(float)),2.4); cover=np.maximum(outline(k4,at2),np.clip((f_-.55)*5+.5,0,1))
    else:
        lum=g(o@L,4); share=up(np.clip((lum-52)/16,0,1)*np.clip((ndi.distance_transform_edt(mask)-5)/6,0,1)); q_=pk2@L; soft=g(q_,5); red=np.clip(((pk2[...,0]+4)/(pk2[...,1]+4)-1.9)/.6,0,1); red=np.clip(g(red,2.5)*1.6,0,1); cap=np.minimum(1,(soft*1.12)/np.maximum(q_,1)); pk2=pk2*(1-red*(1-cap))[...,None]
    if KEY=='816':
        bx=lambda a_,b_,c_,d_,q_:g(((uu>a_)&(uu<c_)&(vv>b_)&(vv<d_)).astype(float),q_)
        share=share*(1-bx(294,70,305,93,4))*(1-bx(375,89,386,118,4))*(1-.9*bx(372,136,518,173,9))*(1-.9*bx(72,147,183,181,9))
    twin=(pk2,share)
if KEY=='806':
    from PIL import ImageDraw as ID2
    im=Image.new('L',(OUT[1]*2,OUT[0]*2),255); d=ID2.Draw(im)
    for pl in (((597,337.5),(607.5,344.4),(605,348)),((590.3,343.5),(605.5,353),(601.5,358))): d.polygon([(a_*S*2,b_*S*2) for a_,b_ in pl],fill=0)
    cover=np.minimum(cover,g(np.asarray(im.resize((OUT[1],OUT[0]),Image.BOX),float)/255,.6))
if KEY=='763':
    from PIL import ImageDraw as ID2
    im=Image.new('L',(OUT[1]*2,OUT[0]*2),255); d=ID2.Draw(im)
    for pl in (((378,14),(386,20.4),(399.5,24.4),(393.2,14)),((231.3,374.2),(236.8,386),(255,386),(252,380.6),(242,376.6)),((504.6,374),(503.8,386),(511.5,386),(509.4,378.5))): d.polygon([(a_*S*2,b_*S*2) for a_,b_ in pl],fill=0)
    cover=np.minimum(cover,g(np.asarray(im.resize((OUT[1],OUT[0]),Image.BOX),float)/255,.6))
cu=rp.resized(cover,(668,400),Image.BOX); print(KEY,'windows',used,'shift',round(float(far_),2),'rim: mask not cover',(mask&(cu<.5)).sum(),'cover not mask',(~mask&(cu>.5)).sum(),'of',mask.sum(),flush=True)
# tone: the original's, broad; the pack's drawing on it
pq0=rp.resized(pack,(668,400),Image.BOX)
m=(ndi.binary_erosion(mask,iterations=1,border_value=1)&(cu>.97)).astype(float)
def lp(a,s): w1,w2,w3=g(m,s),g(m,6),g(m,30); return np.dstack([(g(a[...,c]*m,s)+.02*g(a[...,c]*m,6)+1e-5*g(a[...,c]*m,30)+1e-12)/(w1+.02*w2+1e-5*w3+1e-12) for c in range(3)])
def toned(pack):
    pq=rp.resized(pack,(668,400),Image.BOX)
    gain=lp(o,SIG)/np.maximum(lp(pq,SIG),3); new=pack*np.dstack([up(gain[...,c].clip(.3,3.2)) for c in range(3)]); new=new.clip(0,255)
    return new,m
new,m=toned(pack)
if KEY=='816': a_=lp(o,SIG)-lp(pq0,SIG); new=(pack+np.dstack([up(a_[...,c]) for c in range(3)])).clip(0,255)
if KEY in('806','816'): t2,_=toned(twin[0]); new=new*(1-twin[1][...,None])+t2*twin[1][...,None]
if KEY=='566':              # hairlines away from the real creases go softer; the crease lines and the drawing stay
    lum=new@L; soft=np.dstack([g(new[...,c],2.4) for c in range(3)]); crease=up(np.clip((np.abs(g(o@L,1.0)-g(o@L,4))-5)/6,0,1)); drawn=up(np.clip((ndi.gaussian_filter((np.abs(o[...,0]-o[...,2])>38).astype(float),.8)-.15)/.3,0,1)); lines=up(np.clip((g(o@L,3)-g(o@L,.5)-7)/8,0,1)); keep_=np.clip(np.maximum(np.maximum(crease,drawn),lines)+.42,0,1); keep_=g(keep_,1.5)[...,None]; new=soft+(new-soft)*keep_
    rng=np.random.default_rng(566); nn=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg)); new=new*(1+.016*nn(.8)+.014*nn(2.2))[...,None]
    a_=(np.clip(np.minimum(uu-551.3,563-uu)*S+.5,0,1)*np.clip((.75-np.abs(vv-323.3))*S+.5,0,1)*.6)[...,None]; new=new*(1-a_)+np.minimum(new,lp(o,6).mean((0,1))*0+np.array((92,84,66)))*a_
if KEY=='788':
    rng=np.random.default_rng(788); nn=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg)); lum=new@L; low=np.dstack([g(new[...,c],3.5) for c in range(3)]); green=np.clip((g(new[...,1]-new[...,0],3)-8)/14,0,1); hi=np.clip((lum/np.maximum(low@L,1)-1.08)/.10,0,1)*green; new=new*(1-hi[...,None]*.8)+low*hi[...,None]*.8
    ed=np.minimum(np.minimum(vv,400-vv),668-uu); bl=np.clip((5.6-ed)/1.2,0,1)*(uu>14); tx_=new/np.maximum(low,1); v2=np.where(vv<200,11.6-vv,5.8+(400-vv)).clip(5.8,11.5); u2=np.where(uu>662,2*662-uu,uu); side=(vv>5.6)&(vv<394.4); iy=np.where(side,vv,v2)*S-.5; tx=np.dstack([ndi.map_coordinates(tx_[...,c],[iy,u2*S-.5],order=1) for c in range(3)]).clip(.72,1.35)
    big=np.dstack([ndi.map_coordinates(o[...,c],[vv-.5,uu-.5],order=3,mode='nearest') for c in range(3)]); big=np.dstack([g(big[...,c],1.0) for c in range(3)]); big=(big+.45*(big-np.dstack([g(big[...,c],2.4) for c in range(3)]))).clip(0,255); new=new*(1-bl[...,None])+big*(1+.8*(tx-1))*bl[...,None]
if KEY in('763','806'):      # cut from the original's world map: its ink on paper A
    rng=np.random.default_rng(int(KEY)); nz_=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg))
    O_=o@L; dk=ndi.binary_dilation(g(O_,.6)<ndi.percentile_filter(g(O_,.6),70,size=15)-26,iterations=1); mp=m*(~dk)
    def lq(s1): w1,w2,w3=g(mp,s1),g(mp,6),g(mp,24); return np.dstack([(g(o[...,c]*mp,s1)+.03*g(o[...,c]*mp,6)+1e-4*g(o[...,c]*mp,24)+1e-12)/(w1+.03*w2+1e-4*w3+1e-12) for c in range(3)])
    T=lq(4.2); T=np.dstack([up(T[...,c]) for c in range(3)])
    if KEY=='763':            # folded twice: each quarter keeps its own tone up to the crease
        FX,FY=324.5,215.5; mp0=mp; Q=np.zeros(T.shape); vx=FX+.5*ndi.gaussian_filter1d(rng.normal(size=OUT[0]),30)*7+.12*nz_(3)[:,900]; hy=FY+.5*ndi.gaussian_filter1d(rng.normal(size=OUT[1]),30)*7+.12*nz_(3)[700]
        for a_ in(0,1):
            for b_ in(0,1):
                X_,Y_=np.arange(668)[None]+.5,np.arange(400)[:,None]+.5; mp=mp0*((X_>FX)==b_)*((Y_>FY)==a_)*(np.abs(X_-FX)>2)*(np.abs(Y_-FY)>2); t_=lq(4.2); h_=((uu>vx[:,None])==b_)&((vv>hy[None])==a_); Q[h_]=np.dstack([up(t_[...,c]) for c in range(3)])[h_]
        mp=mp0; T=Q
    WP={'763':((1.3267,1.3268,878.547,942.016),(960,930)),'806':((.9449,.9458,435.944,706.777),(490,700))}[KEY]; (ax,ay,bx,by),(cx,cy)=WP
    w4=rgb(f'{W}/tmp/wl{KEY}x4.png'); base=np.dstack([np.asarray(Image.fromarray(c_.astype('f4')).resize((w4.shape[1],w4.shape[0]),3),float) for c_ in np.moveaxis(rgb(f'{W}/tmp/wp{KEY}.png'),2,0)])
    w_=np.clip(w4/base,0,1.02); lo_=np.clip((.96-g(w_.min(2),1.))/.12,0,1)[...,None]; w_=1-(1-w_)*lo_
    wat=[((vv)*ay+by-cy)*4-.5,((uu)*ax+bx-cx)*4-.5]; w_=np.dstack([ndi.map_coordinates(w_[...,c],wat,order=1,mode='constant',cval=1.) for c in range(3)])
    # the drawings from the HD pack's own pen work, put to the original's places; the lettering stays the world map's
    pw,_,_,_=placed(rgb(f'{HD}/{NAME[KEY]}-f000.png')); small=pw[::4,::4]; bg=np.dstack([ndi.zoom(g(ndi.percentile_filter(small[...,c],72,size=27),4),(4,OUT[1]/small.shape[1]),order=1)[:OUT[0],:OUT[1]] for c in range(3)]); pq_=pw/np.maximum(bg,1); dq=g(pq_@L,.8)
    core=dq<.52; grown=ndi.binary_propagation(core,mask=(dq<.80)|core); lb,_=ndi.label(grown,np.ones((3,3))); hit=np.bincount(lb.ravel(),weights=core.ravel()); size=np.bincount(lb.ravel()); ok_=(hit>40)&(size>140); ok_[0]=False; body_=ndi.binary_dilation(ndi.binary_closing(ok_[lb],iterations=4),iterations=2); kp=g(body_.astype(float),1.1); near_=ndi.distance_transform_edt(~ndi.binary_opening(g(w_@L,1.2)<.74,iterations=1)); kp=kp*np.clip((11-near_)/5,0,1)
    toP=np.clip(((pq_@L)-.72)/.20,0,1)[...,None]; wp_=1-(1-(pq_.clip(.02,1)*(1-toP)+toP))*kp[...,None]
    if KEY=='806':          # the pack drew a stone for this tree: another tree of its own hand, set on the original's trunk
        n_=lambda v:int(round(v*S)); B_=np.s_[n_(82):n_(110),n_(576):n_(609)]; at_=[((vv[B_]-104.4)*1.28+304.2)*S-.5,((uu[B_]-592.6)*1.28+427.8)*S-.5]; f_=(np.clip((608-uu[B_])/2,0,1)*np.clip((uu[B_]-577)/2,0,1))[...,None]; wp_[B_]=1-(1-np.dstack([ndi.map_coordinates(wp_[...,c],at_,order=3).clip(.02,1) for c in range(3)])**1.9)*f_
    use=np.ones(OUT)
    for a_,b_,c_,d_ in {'763':((190,26,372,98),(311,290,335,312),(256,308,415,353),(88,10,150,72)),'806':((284,96,545,202),(244,116,277,149))}[KEY]: use=np.minimum(use,1-((uu>a_)&(uu<c_)&(vv>b_)&(vv<d_)))
    if KEY=='806': use=np.maximum(use,((uu>500)&(vv<172)).astype(float)); use=np.maximum(use,((uu>380)&(uu<470)&(vv>153)&(vv<168)).astype(float))
    use=g(use,1.5)[...,None]; w_=wp_*use+w_*(1-use)
    ws=1-rp.resized(w_,(668,400),Image.BOX); To=np.dstack([ndi.zoom(T[...,c],(400/OUT[0],668/OUT[1]),order=1) for c in range(3)]); do=(1-o/np.maximum(To,1)); M_=(m>0).astype(float)
    q=(new@L)/np.maximum(T@L,1)
    if KEY=='763': PK=placed(rgb(f'{HD}/{NAME[KEY]}-f000.png'))[0]@L; PACKQ=g(PK,.8)/np.maximum(g(ndi.percentile_filter(PK[::4,::4],65,size=15).repeat(4,0).repeat(4,1)[:OUT[0],:OUT[1]] if False else ndi.zoom(ndi.percentile_filter(PK[::4,::4],65,size=15),(4,OUT[1]/PK[::4,::4].shape[1]),order=1)[:OUT[0],:OUT[1]],4),1)
    if KEY=='806':
        bw=(uu>286)&(uu<543)&(vv>96)&(vv<202)&~((uu>500)&(vv<165)); lt=ndi.binary_opening((g(q,1.5)<.5)&bw,iterations=1); lo_=rp.resized(ndi.binary_dilation(lt,iterations=7).astype(float),(668,400),Image.BOX)>.05; M_*=~lo_
    st=np.dstack([np.clip((g(do[...,c]*ws[...,c]*M_,7)+2e-4*.8)/(g(ws[...,c]**2*M_,7)+2e-4),0,1.25) for c in range(3)]); print('ink strength',np.percentile(st[ws.max(2)>.3],[5,50,95]).round(2))
    if KEY=='763':            # the shore's shading as fine strokes, as on 626
        line_=g(w_@L,.9)<.62; lb,_=ndi.label(ndi.binary_closing(line_|(cover<.5),iterations=4)); wall=(np.bincount(lb.ravel())>2500)[lb]&(lb>0); cost=(255*(wall|(cover<.5))).astype('uint8')[::2,::2]; mk=np.zeros(cost.shape,'int32')
        for tag,pts in((1,((112,170),(113,200),(108,240),(150,340),(300,360),(500,370),(540,100),(540,170),(530,260),(370,308))),(2,((160,100),(300,150),(420,80),(420,250),(200,290),(240,310),(440,300),(480,300),(97,60),(96,85),(95,110)))):
            for a_,b_ in pts: mk[int(b_*S/2),int(a_*S/2)]=tag
        ws_=ndi.watershed_ift(cost,mk).repeat(2,0).repeat(2,1); sea=(cover>.5); land_=ndi.binary_opening((ws_==2)&(cover>.5),iterations=4); lb,_=ndi.label(land_); sz=np.bincount(lb.ravel()); sz[0]=0; good_=sz>60000; good_[lb[int(85*S),int(96*S)]]=True; good_[0]=False; land_=good_[lb]; ip=Image.new('L',(OUT[1],OUT[0]),0); from PIL import ImageDraw as ID4; ID4.Draw(ip).polygon([(a_*S,b_*S) for a_,b_ in ((113,66),(110,72),(107,84),(106,120),(97,157),(95,185),(93,225),(92,262),(138,262),(137,245),(131,213),(133,191),(126,160),(121,120),(122,88),(116,72))],fill=255); land_&=np.asarray(ip)<128; land_&=~(((uu>334)&(uu<366)&(vv>300.3+np.clip((341-uu)*.35,0,3))&(vv<316))|((uu>466.5)&(uu<478)&(vv>126)&(vv<140))|((uu>184)&(uu<196)&(vv>306)&(vv<316))); print('land parts',sz[good_]); shore=ndi.distance_transform_edt(~land_)/S; shore=np.where(sea,shore,0)
        thick_=ndi.binary_dilation(ndi.binary_opening(g(w_@L,.9)<.45,iterations=2),iterations=3); seg=lambda p,q_:(lambda t:np.hypot(uu-p[0]-t*(q_[0]-p[0]),vv-p[1]-t*(q_[1]-p[1])))(np.clip(((uu-p[0])*(q_[0]-p[0])+(vv-p[1])*(q_[1]-p[1]))/((q_[0]-p[0])**2+(q_[1]-p[1])**2),0,1)); diag=np.minimum(seg((96,191),(129,181)),seg((132,221),(106,264)))<1.1
        westland=np.zeros(OUT,bool); ip=Image.new('L',(OUT[1],OUT[0]),0); ID4.Draw(ip).polygon([(a_*S,b_*S) for a_,b_ in ((60,10),(97.4,18),(105,40),(110.5,62),(110,72),(107,84),(106,120),(97,157),(95,185),(93,225),(92,238),(60,238))],fill=255); westland=np.asarray(ip)>127; river=(uu<141+np.clip(vv-268,0,40)*1.3)&(vv<294)&~land_&~westland; sea=sea&~land_&~westland; keep_=g((~sea|(shore<1.9)|(shore>20)&(uu>140)|diag).astype(float),.8); far_line=g(((uu>470)&(((w_[...,0]/np.maximum(w_[...,2],.05))>1.25)|(shore>14))|((vv>318)&(uu>170)&(uu<258))).astype(float),1.); keep_=np.maximum(keep_,far_line)[...,None]; W0=w_.copy(); w_=1-(1-w_)*keep_
        EASTC=[(466.5,20),(462.5,44),(450.5,62),(453.5,109),(463,131),(452,152),(460,198),(470,216),(478,240),(491.5,261),(486,283),(478,310),(444,329),(425,317),(400,305),(381,292),(343,297),(325,302),(255,309),(226.5,320),(215,305),(195,299),(174,304),(160,288),(139,272),(137,245),(131,213),(133,191),(126,160),(121,120),(122,88),(117.5,72,1),(115.5,66,1),(113.8,58,1),(112,50,1),(110,40,1),(106.5,30,1),(103,20,1),(101.6,16,1)]; WESTC=[(95.6,16,1),(97.4,20,1),(101.5,30,1),(105.3,40,1),(108.5,50,1),(110.3,58,1),(110.8,66,1),(110,72),(107,84),(106,120),(97,157),(95,185),(93,225),(92.4,236)]
        sys.path.insert(0,W+'/tmp'); import coast as CO; im_=Image.new('L',(OUT[1]*2,OUT[0]*2),0); from PIL import ImageDraw as ID3; d3=ID3.Draw(im_)
        for c_ in (EASTC,WESTC): d3.line([tuple(x) for x in CO.trace(g(W0@L,1.),c_,cover>.5)*2],fill=255,width=1)
        farc=ndi.distance_transform_edt(np.asarray(im_)<128)/2; EAST_=np.clip((uu-322)/25,0,1); hw=(3.35-.95*EAST_+.5*nz_(9)+.5*np.clip((215-vv)/110,0,1)*(uu<140)).repeat(2,0).repeat(2,1); PENC=np.clip((hw-farc)*2+.5,0,1).reshape(OUT[0],2,OUT[1],2).mean((1,3)); fc=farc[::2,::2]
        body=ndi.binary_opening(g(w_@L,1.0)<.60,iterations=2); lb,_=ndi.label(body); sz=np.bincount(lb.ravel()); big=sz>1500; big[0]=False; body=big[lb]; edge=np.where(land_,ndi.distance_transform_edt(land_),0)/S; cross=(np.abs(uu-321)<8.5)&(np.abs(vv-302)<8); strait=(uu<140)&(vv<275)&~land_; nearc=(((shore<3.0)&~land_|(edge>0)&(edge<np.where((uu>440)&(vv>262)&(vv<292)&(uu<466),7.5,12))|(fc<9)|(uu>248)&(uu<318)&(shore<6)&~land_)&(cover>.5))|((uu<121)&(vv<72)); pen=np.clip((g((body&nearc).astype(float),2.3)-.42)*3.2+.5,0,1); wipe=g((nearc|diag|(np.hypot(uu-396.5,vv-350.3)<4)|(np.hypot(uu-355,vv-309)<2.5)).astype(float),1.); wipe=np.maximum(wipe,(strait).astype(float)); wipe=np.maximum(wipe,((uu>100)&(uu<140)&(vv>220)&(vv<270)&~land_).astype(float)); w_=1-(1-w_)*(1-wipe[...,None]); PEN=PENC
        SEG=lambda p,q_:(lambda t:(t,np.hypot(uu-p[0]-t*(q_[0]-p[0]),vv-p[1]-t*(q_[1]-p[1]))))(np.clip(((uu-p[0])*(q_[0]-p[0])+(vv-p[1])*(q_[1]-p[1]))/((q_[0]-p[0])**2+(q_[1]-p[1])**2),0,1)); RAYS=[]
        for p,q_,fade in (((463,43.6),(554.4,84.7),.35),((459.5,54),(499,88.3),.5),((463,132.4),(570.5,132.7),0),((471,207.7),(541.4,176.9),.3),((469,215.7),(518.6,213.8),.4),((576.4,215.2),(409.5,383),0),((344.3,298.5),(356.5,310.7),-1),((377,331.3),(428,382.5),0),((320.6,308),(309.6,361),1.),((209.6,304),(162.4,322),.5),((547,17.2),(571.4,41),0),((94.4,361),(106.5,383),0),((129,181.3),(96.5,191.5),-1),((132,221),(106,264),-1)):
            t,d_=SEG(p,q_); clear=np.clip((2.8-d_)/.4,0,1)*(shore>1.2)*~land_; w_=1-(1-w_)*(1-clear[...,None]); ln=np.hypot(q_[0]-p[0],q_[1]-p[1]); RAYS.append((np.clip(((.29 if fade>=0 else .42)-d_)*S+.5,0,1)*(1-max(fade,0)*t)*~land_,(np.clip(1-t*ln/16,0,1)*(p[0]<475)*(p[1]<310) if fade>=0 else np.ones(OUT))))
        n1=lambda sg,sh:(lambda q_:q_/q_.std())(ndi.gaussian_filter1d(rng.normal(size=sh),sg,axis=1)); row=np.floor(vv*S/2.9).astype(int); pos=(vv*S/2.9)%1; sh_=(row.max()+2,OUT[1]); brk,lift,endj=n1(7,sh_),n1(16,sh_)*.07,n1(30,sh_); ix=np.minimum(xx.astype(int),OUT[1]-1)
        def bank(c_,*more):
            ip=Image.new('L',(OUT[1],OUT[0]),0); ID4.Draw(ip).polygon([tuple(x) for x in CO.trace(g(W0@L,1.),c_,cover>.5)]+[(a_*S,b_*S) for a_,b_ in more],fill=255); return np.asarray(ip)>127
        eastland=bank(EASTC); westbank=bank(WESTC,(40,236),(40,16)); sea=(cover>.5)&~eastland&~westbank; shore=np.where(river,shore,fc/S); INNER=g((sea&(uu<125)&(vv<74)).astype(float),.7)*np.clip((70-vv)/12,0,1)*np.clip(.84+.10*nz_(1.6),.5,1)
        want=np.clip((.30+.35*np.exp(-shore/1.3))*np.clip((11+3*endj[row,ix]-shore)/9,0,1)+.06+river*np.clip((293-vv)/22,0,1)*(.40+.10*np.clip((vv-205)/30,0,1)),0,.66)*np.clip(np.where(river,1,(17-shore)/3),0,1)*g(sea.astype(float),1.2); wide=np.clip(want+.10*brk[row,ix]*(want>.04),0,.62); hatch=np.clip((wide/2-np.abs(pos-.5-lift[row,ix]))*2.9+.5,0,1)*(want>.045)*np.clip(wide*8,0,1)
        import importlib; sys.path.insert(0,W+'/tmp'); hatch=1.45*importlib.import_module('dashes').draw(want,uu,vv); wt_=CO.trace(g(W0@L,1.),WESTC,cover>.5); ip=Image.new('L',(OUT[1],OUT[0]),0); ID4.Draw(ip).polygon([(40*S,16*S)]+[tuple(x) for x in wt_]+[(40*S,wt_[-1][1])],fill=255); hatch=hatch*(1-g(np.asarray(ip)/255.,.7))      # none over the west bank
    else: hatch=np.zeros(OUT)
    if KEY=='806':
        for a_,b_,c_,d_ in ((316,88,346,110),(350,126,442,142),(328,160,388,196),(530,176,549,206)): st*=(1-g(((np.arange(668)[None]>a_)&(np.arange(668)[None]<c_)&(np.arange(400)[:,None]>b_)&(np.arange(400)[:,None]<d_)).astype(float),1.2))[...,None]
        st*=(1-.35*g(((np.arange(668)[None]>385)&(np.arange(668)[None]<585)&(np.arange(400)[:,None]>150)&(np.arange(400)[:,None]<212)).astype(float),2))[...,None]
    if KEY=='763':
        for a_,b_,c_,d_ in ((478,231,489,237),(137,222,147,252),(362,318,379,333),(332,22,341,28),(311,300,318.5,312),(317,308,323,313)): st*=(1-g(((np.arange(668)[None]>a_)&(np.arange(668)[None]<c_)&(np.arange(400)[:,None]>b_)&(np.arange(400)[:,None]<d_)).astype(float),.7))[...,None]
    l_=(w_@L)[...,None]; w_=l_+(w_-l_)*.62
    fac=1-w_; fac=np.clip(1-fac*np.dstack([up(st[...,c]) for c in range(3)]),.03,1.05)
    if KEY=='763':
        for ry,dk in RAYS: a_=(ry*np.clip(.85+.15*nz_(3),0,1))[...,None]; col=np.array([.70,.55,.28])*(1-dk[...,None])+np.array([.27,.21,.16])*dk[...,None]; fac=fac*(1-a_)+col*a_
        ip=Image.new('L',(OUT[1],OUT[0]),0); from PIL import ImageDraw as ID6; ID6.Draw(ip).polygon([(a_*S,b_*S) for a_,b_ in ((95.6,14),(97.4,20),(101.5,30),(105.3,40),(108.5,50),(110.3,58),(110.8,66),(112.8,78),(115.5,66),(113.8,58),(112,50),(110,40),(106.5,30),(103,20),(101.6,14))],fill=255); a_=(g(np.asarray(ip)/255.,1.5)*np.clip((80-vv)/22,0,1)*np.clip(.74+.14*nz_((5,2)),0,1))[...,None]; fac=fac*(1-a_)+np.array([.25,.17,.13])*a_; fac=fac*(1-INNER[...,None])+np.array([.24,.15,.12])*INNER[...,None]; BR=np.clip((uu-150)/30,0,1); fr=np.clip((hw[::2,::2]+1.25*S-fc)/(1.*S),0,1)*np.where(sea,.80,.22)*BR*np.clip(.85+.13*nz_(3),0,1); fac=fac*(1-g(fr,.7)[...,None]*(1-np.array([.50,.25,.13]))); a_=(PEN*np.clip(.94+.04*nz_(4),0,1)*(1-.12*BR))[...,None]; burnt=(EAST_*np.clip((fc-.4)/1.6,0,1))[...,None]; fac=fac*(1-a_)+((np.array([.035,.03,.015])+BR[...,None]*np.array([.045,.003,-.004]))*(1-burnt)+np.array([.33,.185,.09])*burnt)*a_
    # what is not on the world map: the lettering and the cross, from the art enlarged
    for x0_,y0_,x1_,y1_,kind in {'763':((256,308,415,353,'t'),(317.4,292,330,308.6,'c')),'806':((286,96,543,202,'t'),(247,119,274,146,'c'))}[KEY]:
        bw=((uu>x0_)&(uu<x1_)&(vv>y0_)&(vv<y1_)&~((KEY=='806')&(uu>500)&(vv<165))) if KEY=='806' or kind=='c' else ((uu>x0_)&(uu<x1_)&(vv>y0_)&(vv<y1_)&(vv>311.8)&~((uu>366)&(vv>331))&~((uu>397)&(vv<312.8))&~((uu>399)&(uu<405.6)&(vv>320.2))&~((uu>397)&(uu<405)&(vv<317.5)))
        if kind=='t':
            z=g(q,1.5) if KEY=='806' else np.where(uu>397.5,g(q,1.2),PACKQ); al_=(np.clip((.62-z)/.16,0,1) if KEY=='806' else np.clip((.66-z)/.16,0,1))*bw; lb,_=ndi.label(al_>.3); sz=np.bincount(lb.ravel()); dp=ndi.minimum(z,lb,np.arange(len(sz))); keep=(sz>(170 if KEY=='806' else 45))&(dp<(.42 if KEY=='806' else .34)); keep[0]=False; al_*=ndi.binary_dilation(keep[lb],iterations=2); fac=fac*(1-al_[...,None])+np.array([.17,.13,.11])*al_[...,None]
        else:
            red=(new[...,0]/np.maximum(new[...,1],1)); z=g(red,1.5); reg=ndi.binary_fill_holes(ndi.binary_closing((z>1.45)&bw,iterations=5)); lb,_=ndi.label(reg); reg=lb==(np.bincount(lb.ravel())[1:].argmax()+1) if lb.max() else reg; al_=g(reg.astype(float),1.)[...,None]; fac=fac*(1-al_)+np.clip(new/np.maximum(T,1),0,1.1)*al_
    if KEY=='763':            # the lettering's guide lines: thin and faint as on the original, no thorns
        for x0_,x1_,ly in ((235.5,363.5,44.6),(235.5,363.5,59.1),(263,353.5,77.3),(263,353.5,92.)):
            z_=g(((uu>x0_-3)&(uu<x1_+3)&(np.abs(vv-ly)<1.7)).astype(float),.8); lf=g(fac@L,.6); ik=np.clip((.54-lf)/.18,0,1); lb,_=ndi.label(ik>.4); ik*=ndi.binary_dilation((np.bincount(lb.ravel())>260)[lb]&(lb>0),iterations=1); fac=fac*(1-z_[...,None])+(1-(1-fac)*ik[...,None])*z_[...,None]
            a_=np.clip((.24+.05*nz_((3,9))-np.abs(vv-ly-.12*nz_((40,60))))*S+.5,0,1)*np.clip(np.minimum(uu-x0_,x1_-uu)/3,0,1)*np.clip(.62+.13*nz_((3,12)),.2,.9)*(1-ik); fac=fac*(1-a_[...,None])+np.array([.60,.40,.25])*a_[...,None]
        for x0_,x1_,ly in ((264,413,326.3),(290,352,347.2)):
            ik=np.clip((.54-g(fac@L,.6))/.18,0,1); a_=np.clip((.24+.05*nz_((3,9))-np.abs(vv-ly-.12*nz_((40,60))))*S+.5,0,1)*np.clip(np.minimum(uu-x0_,x1_-uu)/3,0,1)*np.clip(.62+.13*nz_((3,12)),.2,.9)*(1-ik); fac=fac*(1-a_[...,None])+np.array([.60,.40,.25])*a_[...,None]
    from PIL import ImageDraw as ID
    def fibres(n_f):
        im=Image.new('L',(OUT[1]*2,OUT[0]*2),0); d=ID.Draw(im)
        for _ in range(n_f):
            x,y,t,l_,c_=rng.uniform(0,OUT[1]*2),rng.uniform(0,OUT[0]*2),rng.uniform(0,2*np.pi),rng.uniform(14,52),rng.normal(0,.012); pts=[]
            for _ in range(8): pts.append((x,y)); x+=l_/8*np.cos(t); y+=l_/8*np.sin(t); t+=c_*l_/8
            d.line(pts,fill=int(rng.uniform(90,255)),width=1 if rng.random()<.75 else 2)
        return np.asarray(im.resize((OUT[1],OUT[0]),Image.BOX),float)/255
    pz=np.load(W+'/tmp/paper13.npz'); grain=pz['grain'].astype(float); spots=pz['spots'].astype(float); grain-=grain.mean()      # the paper of the sample the owner chose, as on 626
    zones=[((uu>vx[:,None])==b_)&((vv>hy[None])==a_)&(land_==c_) for a_ in(0,1) for b_ in(0,1) for c_ in(False,True)] if KEY=='763' else [np.ones(OUT,bool)]; calm=T.copy()
    for here in zones:
        here=here&(cover>.3); w1=g(here.astype(float)[::3,::3],15)+1e-4*g(here.astype(float)[::3,::3],50)+1e-9; SL=np.dstack([ndi.zoom((g((T[...,c]*here)[::3,::3],15)+1e-4*g((T[...,c]*here)[::3,::3],50))/w1,3,order=1)[:OUT[0],:OUT[1]] for c in range(3)])
        gr_=np.abs(T[...,1]/np.maximum(T[...,0],1)-SL[...,1]/np.maximum(SL[...,0],1)); bl_=np.abs(T[...,2]/np.maximum(T[...,0],1)-SL[...,2]/np.maximum(SL[...,0],1)); kk=np.clip((np.maximum(gr_*1.6,bl_)-.045)/.05,0,1); kk=(.28+.72*g(kk,5))[...,None]; calm=np.where(here[...,None],SL+(T-SL)*kk,calm)
    T=calm
    rim=np.clip((3.2-ndi.distance_transform_edt(cover>.5)/S)/2.4,0,1)[...,None]
    now=rp.resized(T*fac,(668,400),Image.BOX); lev=np.array([o[...,c][m>0].mean()/now[...,c][m>0].mean() for c in range(3)]); print('level',lev.round(3)); T=T*lev**.8
    if KEY=='806': e_=ndi.distance_transform_edt(cover>.5)/S; new=np.minimum(new,T*(.62+.33*np.clip(e_/2.6,0,1))[...,None])
    flat=T*(1+grain)[...,None]*(1-spots[...,None]*np.array([.8,1.,1.25])); new=(flat*fac*(1-hatch[...,None]*np.array([.44,.51,.59])))*(1-rim)+new*rim
    sys.path.insert(0,W+'/tmp')
    if KEY=='806':
        import streams; bridge=g(((uu>560)&(uu<602)&(vv>143.5)&(vv<173)).astype(float),2); new=streams.draw(new,o,flat,cover,uu,vv,bridge)*(1-rim*.6)+new*rim*.6
    import ragpaper as RG; KD=RG.KINDS['V1']; q_=np.clip((new@L)/np.maximum(T@L,1),0,1); ed_=np.clip((cover-.9)*10,0,1); f_=RG.flecks(OUT,int(KEY))*np.clip((q_-.6)/.2,0,1)*ed_; new=new*(1+.044*RG.paper(OUT,seed=int(KEY),**KD)*(.35+.65*np.clip((q_-.45)/.4,0,1))*ed_)[...,None]*(1-f_[...,None]*np.array([.75,.9,1.]))
    if KEY=='763': s_=g(((uu>94)&(uu<108)&(vv<25)).astype(float),2)*np.clip((new[...,0]/np.maximum(new[...,2],1)-2.2)/.5,0,1); new=new*(1-s_[...,None])+(new@L)[...,None]*np.array([.75,.62,.45])*s_[...,None]      # no orange spark in the strait's ink
    if KEY=='763':
        O_=(o@L)*mp; 
        for d_,ax_ in((vv-hy[None],0),(uu-vx[:,None],1)):
            p_=int(FY if ax_==0 else FX); tk=lambda i:(O_[i] if ax_==0 else O_[:,i],mp[i] if ax_==0 else mp[:,i]); av=lambda I:(lambda A,B:ndi.gaussian_filter1d(A,9)/np.maximum(ndi.gaussian_filter1d(B,9),.2))(sum(tk(i)[0] for i in I),sum(tk(i)[1] for i in I))
            up_=av(range(p_-2,p_+2)); si=(av(range(p_-9,p_-4))+av(range(p_+5,p_+10)))/2; amp=np.clip(up_-si,-14,26); print('fold',KEY,ax_,amp[::60].round()); n_=OUT[1] if ax_==0 else OUT[0]; am=np.interp((np.arange(n_)+.5)/S,np.arange(len(amp))+.5,amp); am=am[None] if ax_==0 else am[:,None]
            fb=nz_((.8,2.4) if ax_==0 else (2.4,.8)); pt=nz_((4,14) if ax_==0 else (14,4)); band_=np.clip((1.3+.35*pt+.25*fb-np.abs(d_))*1.6,0,1); new=new*(1+band_*am/150*np.clip(.8+.35*fb,0,1.6))[...,None]; new=new*(1-.07*np.exp(-(d_/.3)**2)*np.clip(.55+.5*pt+.3*fb,0,1))[...,None]
if KEY=='816':          # no gold hairs in the shade, no orange sparks in the blood
    lum=(new@L)[...,None]; lw=g(new@L,4)[...,None]; ch=new-lum; darkp=np.clip((58-lw)/20,0,1); redp=np.clip(((g(new[...,0],3)+3)/(g(new[...,1],3)+3)-1.9)/.7,0,1)[...,None]; lum2=np.where(lum>lw,lw+(lum-lw)*(1-.45*darkp*(1-redp)-.55*redp),lum); new=np.clip(lum2+ch*(1-.6*darkp*(1-redp))*np.where(redp>0,np.clip(lum2/np.maximum(lum,1),.3,1),1),0,255); spark=np.clip((new[...,1]-g(new[...,1],4)-6)/14,0,1)*redp[...,0]; new[...,1]-=spark*(new[...,1]-g(new[...,1],4))*.8; new[...,2]-=spark*np.maximum(new[...,2]-g(new[...,2],4),0)*.8
if KEY=='803':
    sys.path.insert(0,W+'/tmp'); import beads; new=beads.draw(new,o,uu,vv)
if KEY in('803','764'):      # one even fine grain: where the enlargement left the paper smooth, the paper's own grain is made up
    rng=np.random.default_rng(int(KEY)); nn=lambda sg:(lambda q_:q_/q_.std())(g(rng.normal(size=OUT),sg)); l_=new@L; hi=l_-g(l_,2.2); plain=((np.abs(hi)<16)&(cover>.9)).astype(float); loc=np.sqrt(g(hi**2*plain,16)/(g(plain,16)+1e-3)); want=np.percentile(loc[cover>.9],70)*(.8 if KEY=='803' else 1); add=np.sqrt(np.clip(want**2-loc**2,0,None))*np.clip((l_-70)/50,0,1)*cover; tx=.75*nn(.75)+.65*nn(1.5); print('grain',loc[cover>.9].min().round(1),want.round(1)); new=np.clip(new*(1+(add*tx/np.maximum(l_,40)))[...,None],0,255)
if KEY=='803': new=new
np.savez(f'{W}/tmp/pre{KEY}{TAG}.npz',new=new.astype('f4'),tone=(T if KEY in('763','806') else pack).astype('f4'),cover=cover.astype('f4'))
import os
if os.path.exists(W+'/tmp/finish.py'): sys.path.insert(0,W+'/tmp'); import finish; new=finish.done(KEY,new,np.load(f'{W}/tmp/pre{KEY}{TAG}.npz')['tone'].astype(float),o,cover,uu,vv)
if KEY in('764','788','816'):
    import surface; cu_=surface.down(cover)>.5; new=surface.stone(o,cu_,cover,uu,vv,W)[0] if KEY=='816' else surface.wall(new,o,cover,uu,vv,W)[0] if KEY=='788' else surface.sheet764(new,o,cu_,cover,uu,vv)
n2=rp.resized(new,(668,400),Image.BOX); pq=rp.resized(pack,(668,400),Image.BOX); q=m>0; hf=lambda a:(a@L-g(a@L,3))[q].std(); print('mean',n2[q].mean(0).round(),'orig',o[q].mean(0).round(),'relief new/orig/pack',hf(n2).round(1),hf(o).round(1),hf(pq).round(1))
shade=rp.shade_field(o,wood,mask,(OUT[1],OUT[0])); al=cover+(1-cover)*shade; sheet=Image.fromarray(np.dstack([new*(cover/np.maximum(al,1e-6))[...,None],al*255]).clip(0,255).astype('uint8'),'RGBA'); sheet.save(f'{W}/tmp/n{KEY}{TAG}.png')
desk=Image.open(R/'masters/backdrop.readingdesk.png').convert('RGBA'); N=Image.alpha_composite(desk,sheet).convert('RGB'); N.save(f'{W}/tmp/n{KEY}{TAG}_desk.png')
Oi=Image.open(f'{W}/in/{KEY}.png').convert('RGB'); K=Image.fromarray(b4.astype('uint8')); V=Image.new('RGB',(2410,1340),'white')
for i,(p,k) in enumerate(((Oi,1),(K,4),(N,S))):
    V.paste(p.resize((800,479),3),(i*805,0)); 
    for j,(x,y) in enumerate({'566':((60,20),(420,300)),'763':((90,10),(270,250)),'764':((230,100),(300,230)),'788':((280,150),(20,0)),'803':((390,20),(60,190)),'806':((250,100),(70,260)),'816':((250,30),(170,230)),'829':((300,20),(280,160))}[KEY]): V.paste(p.resize((800,425),3,box=(x*k,y*k,(x+160)*k,(y+85)*k)),(i*805,484+j*428))
V.save(f'{W}/tmp/v{KEY}{TAG}.png')
