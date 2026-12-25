"""626: the wheel is ink on the map's own paper: each belt of it brought to the original's mean colour, the drawing kept"""
import numpy as np
from scipy import ndimage as ndi
S=2406/668; g=ndi.gaussian_filter
BELTS=((0,10.6),(12,20),(21,24.4),(24.6,27.2))
def toned(new,tone,o,uu,vv,cx,cy,signs=.55):
    b=np.s_[int((cy-38)*S):int((cy+38)*S),int((cx-38)*S):int((cx+38)*S)]; n=new[b]; r=np.hypot(uu[b]-cx,vv[b]-cy); out_=(r>36.5).astype(float); small=lambda a:ndi.zoom(g(a[::3,::3],14),(b[0].stop-b[0].start and r.shape[0]/len(r[::3]),r.shape[1]/len(r[0][::3])),order=1); d_=small(out_); t=np.dstack([small(tone[b][...,c]*out_)/np.maximum(d_,1e-4) for c in range(3)]); k_=np.clip((r-33)/3.5,0,1)[...,None]; t=np.maximum(t*(1-k_)+tone[b]*k_,1); grain=(tone[b]/np.dstack([g(tone[b][...,c],2) for c in range(3)])).clip(.9,1.1); t=t*grain; q=np.clip(n/t,.01,1.05)
    yy,xx=np.mgrid[0:o.shape[0],0:o.shape[1]]; ro=np.hypot(xx+.5-cx,yy+.5-cy); soft=np.dstack([g(q[...,c],2.2) for c in range(3)]); e_=(np.clip((q.mean(2)/soft.mean(2)-.72)/.12,0,1)*np.clip((10.2-r)*2,0,1)*.75)[...,None]; q=q*(1-e_)+soft*e_; lum=q.mean(2); sharp=np.clip(lum/np.maximum(g(lum,3.5),.05),.2,1.6)[...,None]     # the signs and lines against the ground round them
    gam=[]; mid=[]
    for a,z in BELTS:
        want=o[(ro>=a)&(ro<z)].mean(0); m=(r>=a)&(r<z); G=np.ones(3)
        for c in range(3):
            lo,hi=.02,3.
            for _ in range(30):
                k=(lo+hi)/2; v=(np.clip(q[m][:,c]**k*np.minimum(sharp[m][:,0],1)**signs,0,1.05)*t[m][:,c]).mean(); lo,hi=(k,hi) if v>want[c] else (lo,k)
            G[c]=k
        gam.append(G); mid.append((a+z)/2); print('belt',a,z,'want',want.round(),'power',G.round(2))
    gam.append(gam[-1]); mid.append(40); K=np.dstack([np.interp(r,mid,[G[c] for G in gam]) for c in range(3)])
    lo=np.stack([np.where((r>=a-.4)&(r<z+.8),1.,0) for a,z in BELTS]); w=np.stack([g(x,2.) for x in lo]); w/=np.maximum(w.sum(0),1e-3); K2=np.tensordot(w,np.array(gam[:4]),(0,0)); near=(r<27.6)[...,None]; K=np.where(near&(w.sum(0)[...,None]>.5),K2,K)
    out=np.clip(q**K*np.minimum(sharp,1)**signs,0,1.05); drawn=np.clip((1-g(q.min(2),.5))/.10,0,1); drawn=np.where(r<27.4,1,drawn)[...,None]; res=new.copy(); res[b]=n*(1-drawn)+out*t*drawn; return res
if __name__=='__main__':
    import sys; from PIL import Image; W=sys.argv[1]; z=np.load(W+'/tmp/stageB.npz'); new,tone=[z[k].astype(float) for k in('new','tone')]; o=np.asarray(Image.open(W+'/in/626.png').convert('RGB'),float)
    yy,xx=np.mgrid[0:1440,0:2406]; Image.fromarray(toned(new,tone,o,(xx+.5)/S,(yy+.5)/S,522.,194.4,float(sys.argv[2])).clip(0,255).astype('uint8')).save(W+'/tmp/wt.png')
