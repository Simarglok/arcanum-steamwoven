"""last local repairs of a sheet after the look review, each at its place (units of the sheet)"""
import numpy as np
from scipy import ndimage as ndi
from PIL import Image, ImageDraw
S=2406/668; g=ndi.gaussian_filter; L=np.array([.299,.587,.114])
def pen(lines,shape,smooth=4):
    """strokes [(points, width)] in units, drawn at four times the sheet"""
    pts=np.concatenate([np.array(p,float) for p,_ in lines]); x0,y0=np.floor((pts.min(0)-3)*S).astype(int); x1,y1=np.ceil((pts.max(0)+3)*S).astype(int); im=Image.new('L',((x1-x0)*4,(y1-y0)*4),0); d=ImageDraw.Draw(im)
    for p,w in lines:
        p=np.array(p,float); w=np.broadcast_to(np.asarray(w,float),len(p)); t=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; q=np.linspace(0,t[-1],max(int(t[-1]*30),2)); xs,ys,ws=[ndi.gaussian_filter1d(np.interp(q,t,v),smooth,mode='nearest') for v in(p[:,0],p[:,1],w)]
        for x,y,r in zip((xs*S-x0)*4,(ys*S-y0)*4,ws*S*2): d.ellipse((x-r,y-r,x+r,y+r),fill=255)
    out=np.zeros(shape); out[y0:y1,x0:x1]=np.asarray(im.resize((x1-x0,y1-y0),Image.BOX),float)/255; return out[...,None]
def box(uu,vv,a,b,c,d,soft=1.2): return g(((uu>a)&(uu<c)&(vv>b)&(vv<d)).astype(float),soft)[...,None]
def level(new,o,cover,uu,vv,where,sg,lim=(.8,1.25)):
    """the slow light and colour of the original inside a zone"""
    small=np.dstack([np.asarray(Image.fromarray(new[...,c].astype('f4')).resize((668,400),Image.BOX),float) for c in range(3)]); w=np.asarray(Image.fromarray((where*(cover>.98)).astype('f4')).resize((668,400),Image.BOX),float); lo=o@L; w=w*(w>.6)
    f=np.dstack([(g(o[...,c]*w,sg)+1e-3)/(g(small[...,c]*w,sg)+1e-3) for c in range(3)]).clip(*lim); return np.dstack([ndi.map_coordinates(f[...,c],[vv-.5,uu-.5],order=1,mode='nearest') for c in range(3)])
def salty(new,T,o,cover,uu,vv):
    grain=(new@L)/np.maximum(g(new@L,3),1); clean=T*(1+.02*(np.random.default_rng(1).normal(size=uu.shape)))[...,None]
    q=(new@L)/np.maximum(T@L,1)
    m=box(uu,vv,400.5,313,413.6,328.4)*(g(ndi.binary_dilation(ndi.binary_opening(q<.42,iterations=1)|((q<.55)&(uu<405.5)),iterations=3).astype(float),.7)[...,None]); new=new*(1-m)+clean*m      # the last letter: thin, as the letters beside it
    f=pen([(((407.5,326.4),(407.4,321),(407.5,317.2),(408.3,315.1),(410.1,314.1),(411.7,314.5)),(1.5,1.45,1.4,1.2,.85,.9)),(((411.9,315.2),(412.0,315.3)),1.5),(((404.9,319),(410.2,318.8)),.55),(((405.4,326.7),(409.8,326.7)),.6)],uu.shape); new=new*(1-f)+T*np.array([.17,.13,.11])*f
    e=ndi.distance_transform_edt(cover>.5)/S; m=box(uu,vv,566.6,115,579,143)*np.clip((e-.5)/.6,0,1)[...,None]; k=int(34*S); q_=np.roll(new/np.maximum(T,1),-k,0); new=new*(1-m)+T*np.clip(q_,.8,1.15)*m          # the arc the sheet's edge cuts
    f=pen([(((565,132.7),(569.6,132.7)),.32)],uu.shape); new=new*(1-f)+T*np.array([.70,.55,.28])*f
    f=pen([(((569.3,130.6),(570.1,133.8),(572.6,137.3),(576.6,139.6),(578,140)),(.8,1.1,1.25,1.3,1.3)),(((573.9,128.2),(574.9,126.9),(577.5,126.2)),(.6,1.1,1.2))],uu.shape,22)*(cover>.4)[...,None]; new=new*(1-f)+T*np.array([.15,.09,.07])*f
    b=np.s_[int(170*S):int(214*S),int(305*S):int(352*S)]; n_,t_=new[b],T[b]; r_=n_/np.maximum(t_,1); ok=np.clip(((n_@L)/np.maximum(t_@L,1)-.72)/.12,0,1); ok=np.clip(g(ndi.grey_erosion(ok,size=5),1.),0,1)[...,None]; w9=ok[...,0]; av=np.dstack([g(r_[...,c]*w9,7)/(g(w9,7)+1e-3) for c in range(3)]); tb=np.dstack([g(t_[...,c],(9,14)) for c in range(3)]); m=box(uu[b],vv[b],323,181,334.5,202,5.)*ok; new[b]=n_*(1-m)+tb*(r_/np.maximum(av,.3)).clip(.7,1.2)*m
    m=box(uu,vv,255.6,89.4,258.4,92.8,.6); new=new*(1-m)+clean*m; lq_=(new@L)/np.maximum(T@L,1); s=g(np.clip((.55-lq_)/.2,0,1),.5)[...,None]*box(uu,vv,340,75.6,354.5,93.4); new=new*(1-s)+(new@L)[...,None]*np.array([1.22,.95,.80])*.8*s
    f=pen([(((525,267),(497,295.2),(468.4,323.9)),(.35,.6,.72)),(((463.4,43.8),(473,48.1),(483,52.6)),(.75,.62,.35))],uu.shape,20)*.85; new=new*(1-f)+T*np.array([.20,.15,.11])*f
    hot=np.clip((new[...,0]/np.maximum(new[...,2],1)-2.1)/.8,0,1)*box(uu,vv,138,358,206,388)[...,0]; hot=g(hot,.8)[...,None]; return new*(1-hot)+((new@L)*np.clip(38/np.maximum(g(new@L,2),1),.2,.9))[...,None]*np.array([1.35,.92,.62])*hot
def music(new,T,o,cover,uu,vv):
    red=g(new[...,0]/np.maximum(new[...,1],1),1.)>1.42; cross=ndi.binary_dilation(ndi.binary_fill_holes(ndi.binary_closing(red&(uu>246)&(uu<273)&(vv>117)&(vv<146),iterations=4)),iterations=1); free=g((~cross).astype(float),.6)[...,None]
    clean=T*(1+.02*(np.random.default_rng(2).normal(size=uu.shape)))[...,None]; m=np.maximum(np.maximum(box(uu,vv,264.6,136,278,144.5,.8),box(uu,vv,260.5,115.8,276,119.4,.8)),box(uu,vv,244.6,142.2,253,147.6,.8))*free; new=new*(1-m)+clean*m
    k=int(5.4*S); m=box(uu,vv,243.6,117.5,250.6,141.6,1.5)*free; ratio=np.roll(new/np.maximum(T,1),k,1); fade=np.clip((vv-137)/5,0,1)[...,None]; new=new*(1-m)+T*(ratio*(1-fade)+fade)*m
    m=np.maximum(np.maximum(box(uu,vv,389.5,141.2,392.4,145,.5),np.maximum(box(uu,vv,374.9,151.3,379.6,155.4,.6),box(uu,vv,379,152,382,156.6,.6))),box(uu,vv,127.9,350.6,137.4,357.4,.8)); new=new*(1-m)+clean*m
    f=pen([(((133.8,352.9),(134.9,352.1),(136.1,351.8)),(.5,1.2,.4)),(((134.6,352.6),(135.2,353.3)),.5),(((125.2,356.4),(126.2,355.4),(127.6,354.8)),(.4,1.1,.4)),(((130.6,354.4),(131.2,354.2)),.5)],uu.shape); new=new*(1-f)+T*np.array([.24,.16,.12])*f
    lf=new@L; sd=np.sqrt(np.maximum(g(lf**2,3)-g(lf,3)**2,0)); fl=g(ndi.binary_dilation((sd<3.2)&(uu>69)&(uu<90)&(vv>44)&(vv<68)&(g(lf,3)<75),iterations=5).astype(float),1.2)[...,None]; sp=g(np.random.default_rng(6).normal(size=uu.shape),1.7); sp=np.clip(sp/sp.std(),-1.1,1.5)[...,None]; new=new*(1+(.42*sp-.22)*fl)      # leaves where the enlargement left flat patches
    import streams; im=Image.new('L',(uu.shape[1],uu.shape[0]),0); ImageDraw.Draw(im).polygon([(a*S,b*S) for a,b in streams.BRIDGE],fill=255); w=(g(np.asarray(im)/255.,.8)*np.clip((597-uu)/22,0,1))[...,None]; q=np.clip(new/np.maximum(T,1),.02,1.05); dark=np.clip((1-q.mean(2,keepdims=True)-.12)/.2,0,1); new=new*(1-w*dark)+T*q**2.3*w*dark; return new
def blood(new,T,o,cover,uu,vv):
    up=lambda a:ndi.map_coordinates(a,[vv-.5,uu-.5],order=1,mode='nearest'); near=box(uu,vv,186,232,436,336,6)[...,0]; rr=(o[...,0]+4)/(o[...,1]+o[...,2]+8); red=np.clip((up(g(rr,.55))-.72)/.35,0,1)
    small=np.dstack([np.asarray(Image.fromarray(new[...,c].astype('f4')).resize((668,400),Image.BOX),float) for c in range(3)]); f=(g(o@L,1.6)+2)/(g(small@L,1.6)+2); f=up(f.clip(.8,1.9)); l=new@L; veil=near*(1-red); new=new*(1+(np.clip(f,1,1.7)-1)*veil)[...,None]       # the smoke beside the letters
    w=(near*red)[...,None]; col=np.dstack([up(g(o[...,c]*(rr>.9),1.4)/(g((rr>.9).astype(float),1.4)+1e-3)) for c in range(3)]); col=col/np.maximum(col@L,1)[...,None]; lum=(g(l,.5)*np.clip(f,.65,1.08))[...,None]; return new*(1-w*.62)+lum*col.clip(.3,1.85)*w*.62
def tarant(new,T,o,cover,uu,vv):
    e=ndi.distance_transform_edt(cover>.5)/S; q=(new@L)/np.maximum(T@L,1); rim=np.clip((3.4-e)/1.2,0,1)*(((vv<70)|(uu<104))&(uu<583)); k=np.where(q>1.03,(1.03+(q-1.03)*.22)/np.maximum(q,.1),1); new=new*(1+(k-1)*rim)[...,None]            # the torn edge without a light outline
    r=new/np.maximum(T,1)
    for (a,b,c,d),(ax,ay),(bx,by),z,p in (((576.9,150.6,583.2,159),(578.1,158),(578.3,157.9),.72,.85),((577.2,289.4,583.4,297),(580.4,293.4),(580.3,293.5),.80,.85)):      # the two figures at the original's size
        m=box(uu,vv,a,b,c,d,.6); s=np.s_[int(b*S)-3:int(d*S)+4,int(a*S)-3:int(c*S)+4]; at=[((vv[s]-by)/z+ay)*S-.5,((uu[s]-bx)/z+ax)*S-.5]; inside=((at[1]>a*S)&(at[1]<c*S)&(at[0]>b*S)&(at[0]<d*S))[...,None]
        fig=np.dstack([ndi.map_coordinates(r[...,i],at,order=3,mode='nearest') for i in range(3)]).clip(.02,1.02); fig=np.where(inside,fig,1); ink=np.clip((.86-fig.mean(2,keepdims=True))/.2,0,1); new[s]=new[s]*(1-m[s])+T[s]*(1-ink+fig**p*ink)*m[s]
    for z,sg in (((uu>576.4)&(uu<582.8)&(vv>44)&(vv<372)&(np.abs(vv-154.5)>5)&(np.abs(vv-293)>5),9.),((uu<96)&(e>2.5),9.)):
        f=level(new,o,cover,uu,vv,z,sg); m=(g(((uu>575.9)&(uu<583.4)).astype(float),.8)*(vv>42) if z[int(100*S),int(580*S)] else np.clip((99-uu)/9,0,1)*np.clip((vv-60)/20,0,1))[...,None]; new=new*(1+(f-1)*m)
    return new
def edge(cover,uu,vv):
    """626: no thorns on the upper and the left edge"""
    solid=cover>.5; disk=np.hypot(*np.mgrid[-6:7,-6:7])<6.3; op=ndi.binary_opening(solid,structure=disk); gone=g(ndi.binary_dilation(solid&~op,iterations=1).astype(float),.5)*(((vv<60)|(uu<100))&(uu<582)); return cover*(1-np.clip(gone*1.4,0,1))
WORK={'763':salty,'806':music,'626':tarant}
def done(key,new,T,o,cover,uu,vv): return WORK[key](new.copy(),T,o,cover,uu,vv) if key in WORK else new
if __name__=='__main__':
    import sys; W=sys.argv[1]; yy,xx=np.mgrid[0:1440,0:2406]; uu,vv=(xx+.5)/S,(yy+.5)/S; desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float)
    for k in sys.argv[2:]:
        z=np.load(f'{W}/tmp/pre{k}.npz') if k!='626' else np.load(W+'/tmp/stageB.npz'); new,T,c=[z[n].astype(float) for n in('new','tone','cover')]; o=np.asarray(Image.open(f'{W}/in/{k}.png').convert('RGB'),float); new=done(k,new,T,o,c,uu,vv)
        if k=='626': c=edge(c,uu,vv)
        Image.fromarray((new.clip(0,255)*c[...,None]+desk*(1-c[...,None])).clip(0,255).astype('uint8')).save(f'{W}/tmp/f{k}.png')
