"""566: the plan of the passages, read from the original's own pixels: every passage is olive, at least three pixels wide, with one dark pixel all round"""
import numpy as np
from scipy import ndimage as ndi
def plan(o):
    sat=o[...,0]-o[...,2]; l=o@np.array([.299,.587,.114]); s=ndi.uniform_filter(sat,3); k=(sat>30)&(l<128)&(l>48); k[300:,434:]=False; k[:,:82]=False; k[:,586:]=False
    k=ndi.binary_closing(np.pad(k,4),np.ones((3,3)))[4:-4,4:-4]; k=ndi.binary_opening(k,np.ones((3,3)))
    lab,_=ndi.label(k); n=np.bincount(lab.ravel()); keep=n>40; keep[0]=False; return corners(tidy(keep[lab]))
def tidy(k,run=8):
    """a bump or a notch one pixel deep on a straight edge that goes on both sides is a flaw of the reading"""
    k=k.copy()
    for v in (1,0,1,0):
        for t in (0,1):
            q=(k if v else ~k); q=(q.T if t else q).copy()
            for side in (1,-1):
                full=np.roll(q,side,0); f=~q&full; l,n=ndi.label(f,np.array([[0,0,0],[1,1,1],[0,0,0]]))
                for (r,c) in ndi.find_objects(l):
                    a,b,y=c.start,c.stop,r.start
                    if b-a<=run and a>3 and b+3<q.shape[1] and 1<y<q.shape[0]-2 and q[y,a-3:a].all() and q[y,b:b+3].all() and not q[y+side,a-3:b+3].any() and full[y,a-3:b+3].all(): q[y,a:b]=True
            q=q.T if t else q; k=q if v else ~q
    return k
def corners(k):
    """a step one pixel high beside a corner is taken back to the corner"""
    k=k.copy()
    for turn in range(8):
        for flip in (0,1):
            q=np.rot90(k,turn%4).copy(); q=q[:,::-1].copy() if flip else q
            l,n=ndi.label(q&~np.roll(q,1,0),np.array([[0,0,0],[1,1,1],[0,0,0]]))
            for r,c in ndi.find_objects(l):
                a,b,y=c.start,c.stop,r.start
                if a<3 or b+4>q.shape[1] or y<3 or y+4>q.shape[0] or not (q[y,a-1] and q[y-1,a-1]) or q[y,b]: continue
                if b-a<=4 and q[y+1,a-1:b+3].all() and not q[y,b:b+3].any(): q[y,a:b]=False
                elif b-a<=9 and not q[y-2,a-3:a].any() and q[y-1,a-3:a].all() and not q[y:y+3,b].any(): q[y-1,a:b]=True
            q=q[:,::-1] if flip else q; k=np.rot90(q,-(turn%4)).copy()
    return k
if __name__=='__main__':
    import sys;from PIL import Image
    W=sys.argv[1]; a=Image.open(W+'/in/566.png').convert('RGB'); o=np.asarray(a,float); k=plan(o); edge=ndi.binary_dilation(k,np.ones((3,3)))&~k
    v=o.copy(); v[k]=(255,60,60); v[edge]=(40,60,255); im=Image.fromarray(v.astype('uint8')).crop((88,45,590,355)); im.resize((2008,1240),0).save(W+'/tmp/plan566.png'); l=o@np.array([.299,.587,.114]); print(k.sum(),'edge lum',np.percentile(l[edge],[10,50,75,90]).round())
