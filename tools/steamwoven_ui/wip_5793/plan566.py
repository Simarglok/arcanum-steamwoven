"""566: the plan of the passages, read from the original's own pixels: every passage is olive, at least three pixels wide, with one dark pixel all round"""
import numpy as np
from scipy import ndimage as ndi
def plan(o):
    sat=o[...,0]-o[...,2]; l=o@np.array([.299,.587,.114]); s=ndi.uniform_filter(sat,3); k=(sat>30)&(l<128)&(l>48); k[300:,434:]=False; k[:,:82]=False; k[:,582:]=False; k[:36]=False; k[365:]=False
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
def outlines(k):
    """the plan's outlines as corners (x, y) in pixels; a step of one pixel in a wall is taken out, the longer part keeps its place"""
    k=np.pad(k,1); go={}
    for y,x in zip(*np.nonzero(k)):
        for (dy,dx),a,b in (((-1,0),(x,y),(x+1,y)),((0,1),(x+1,y),(x+1,y+1)),((1,0),(x+1,y+1),(x,y+1)),((0,-1),(x,y+1),(x,y))):
            if not k[y+dy,x+dx]: go.setdefault(a,[]).append(b)
    out=[]
    while go:
        a=next(iter(go)); path=[a]; d=None
        while True:
            n=go[a]; b=n[0] if len(n)==1 or d is None else min(n,key=lambda q:(d[0]*(q[1]-a[1])-d[1]*(q[0]-a[0]))*-1); n.remove(b)
            if not n: del go[a]
            d=(b[0]-a[0],b[1]-a[1]); a=b
            if a==path[0]: break
            path.append(a)
        c=[q for i,q in enumerate(path) if (path[i-1][0]-q[0])*(path[(i+1)%len(path)][1]-q[1])!=(path[i-1][1]-q[1])*(path[(i+1)%len(path)][0]-q[0])]
        while len(c)>6:
            best=None
            for i in range(len(c)):
                p0,p1,p2,p3=[c[(i+j)%len(c)] for j in range(-1,3)]; e=(p2[0]-p1[0],p2[1]-p1[1]); f=(p1[0]-p0[0],p1[1]-p0[1]); h=(p3[0]-p2[0],p3[1]-p2[1])
                if abs(e[0])+abs(e[1])==1 and f[0]*h[0]+f[1]*h[1]>0: best=(i,f,h); break
            if best is None: break
            i,f,h=best; n=len(c); ax=1 if f[0] else 0; keep=c[i][ax] if abs(f[0]+f[1])>=abs(h[0]+h[1]) else c[(i+1)%n][ax]; c=[list(q) for q in c]; c[(i-1)%n][ax]=keep; c[(i+2)%n][ax]=keep; c=[tuple(q) for j,q in enumerate(c) if j not in (i,(i+1)%n)]
        out.append([(x-1,y-1) for x,y in c])
    return out
def drawn(k,shape=(1440,2406),S=2406/668):
    from PIL import Image,ImageDraw,ImageChops
    im=Image.new('1',(shape[1]*2,shape[0]*2))
    for c in outlines(k): one=Image.new('1',im.size); ImageDraw.Draw(one).polygon([(x*S*2-.5,y*S*2-.5) for x,y in c],fill=1); im=ImageChops.logical_xor(im,one)
    return np.asarray(im.convert('L').resize((shape[1],shape[0]),Image.BOX),float)/255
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
