"""a surface laid from a drawn sample: every piece of it is chosen so that, made small, it is the original's own light and dark at that place"""
import numpy as np
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
from PIL import Image
S=2406/668; g=ndi.gaussian_filter
def flat(l,sg): b=g(l,sg); return (l-b)/np.maximum(b,20)
def laid(guide,sample,scales,step=9,size=18,seed=1,blur=1.7,sg=30.,free=None,near=6,jump=.12):
    """guide: relief wanted, one number a sheet pixel, soft; sample: grey picture; scales: its sizes on the sheet. Returns the relief, crisp"""
    rng=np.random.default_rng(seed); feats=[]; src=[]; pics=[]; half=size//2; q=np.arange(-half,half+1,3); dy,dx=[a.ravel() for a in np.meshgrid(q,q,indexing='ij')]
    for z in scales:
        im=Image.fromarray(sample.astype('f4')); a=np.asarray(im.resize((round(im.width*z),round(im.height*z)),Image.LANCZOS),float); a=flat(a,sg); a/=a.std(); low=g(a,blur); m=half+step+1
        ys,xs=np.mgrid[m:a.shape[0]-m,m:a.shape[1]-m]; pick=rng.random(ys.shape)<min(1,160000/ys.size/len(scales)*1.0); ys,xs=ys[pick],xs[pick]; feats.append(low[ys[:,None]+dy,xs[:,None]+dx].astype('f4')); src.append(np.c_[np.full(len(ys),len(pics)),ys,xs]); pics.append(a)
    F=np.concatenate(feats); src=np.concatenate(src); mean=F.mean(0); U,sv,Vt=np.linalg.svd(F[rng.permutation(len(F))[:20000]]-mean,full_matrices=False); V=Vt[:10].T; tree=cKDTree((F-mean)@V)
    H,Wd=guide.shape; pad=size+step; G=np.pad(guide,pad,mode='reflect'); cy=np.arange(pad,H+pad+step,step); cx=np.arange(pad,Wd+pad+step,step); cy=cy[cy<H+2*pad-half-1]; cx=cx[cx<Wd+2*pad-half-1]; Y,X=np.meshgrid(cy,cx,indexing='ij'); f=(G[Y.ravel()[:,None]+dy,X.ravel()[:,None]+dx]-mean)@V
    dist,idx=tree.query(f,k=near,workers=6); idx=idx.reshape(len(cy),len(cx),near); dist=dist.reshape(idx.shape)
    out=np.zeros(G.shape); wt=np.zeros(G.shape); r=step/2+3.; yy,xx=np.mgrid[-step:step+1,-step:step+1]; win=np.clip((r-np.abs(yy))/5,0,1)*np.clip((r-np.abs(xx))/5,0,1)
    chosen=np.zeros((len(cy),len(cx)),int)
    for i in range(len(cy)):
        for j in range(len(cx)):                       # among the best few the one that goes on from its neighbours
            c=idx[i,j]; cost=dist[i,j]**2; o_=out[cy[i]-step:cy[i]+step+1,cx[j]-step:cx[j]+step+1]; w_=wt[cy[i]-step:cy[i]+step+1,cx[j]-step:cx[j]+step+1]; have=(w_>0)&(win>0); best=None
            for k,n in enumerate(c):
                p,y,x=src[n]; t=pics[p][y-step:y+step+1,x-step:x+step+1]; e=cost[k]*jump+(((t-o_/np.maximum(w_,1e-6))**2)[have].mean()*3 if have.any() else 0)
                if best is None or e<best[0]: best=(e,t)
            o_+=best[1]*win; w_+=win
    rel=(out/np.maximum(wt,1e-6))[pad:pad+H,pad:pad+Wd]; m=np.sqrt(ndi.uniform_filter(wt*0+1.,3))[pad:pad+H,pad:pad+Wd]; return rel*m
if __name__=='__main__':
    import sys,time; W,key,sam=sys.argv[1:4]; sc=[float(v) for v in sys.argv[4].split(',')]; L=np.array([.299,.587,.114]); o=np.asarray(Image.open(f'{W}/in/{key}.png').convert('RGB'),float)@L; b=np.asarray(Image.open(sam).convert('RGB'),float)@L
    x,y=[int(v) for v in sys.argv[5].split(',')]; w,h=160,100; c=flat(o,9.)[y:y+h,x:x+w]; c/=c.std(); H,Wd=int(h*S),int(w*S); v,u=(np.mgrid[0:H,0:Wd]+.5)/S; G=ndi.map_coordinates(c,[v-.5,u-.5],order=3,mode='nearest'); t=time.time(); r=laid(G/G.std()*.8,b,sc); print(round(time.time()-t,1),'s'); pic=lambda a:Image.fromarray((118+38*a).clip(0,255).astype('uint8')); out=Image.new('L',(Wd*2,H*2)); out.paste(pic(G),(0,0)); out.paste(pic(r),(Wd,0)); out.paste(pic(r).crop((100,60,100+Wd//2,60+H//2)).resize((Wd,H),3),(0,H)); a=np.asarray(Image.fromarray(b.astype('f4')).resize((round(b.shape[1]*sc[0]),)*2,Image.LANCZOS)); out.paste(pic((a-a.mean())/a.std()),(Wd,H)); out.save(W+'/tmp/quilt.png')
