"""Coast lines of 626 as traced paths: least-cost along the ink between placed points (units of the sheet)."""
import numpy as np
from scipy import ndimage as ndi
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from PIL import Image, ImageDraw
S=2406/668
V=lambda *p:[(62+x/2.92,9+y/2.9) for x,y in p]
WEST=[(105,20)]+[(113,57),(119,71),(124.6,88,1),(125,99,1),(124.4,102,1),(121.5,103.6,1),(120,105.5,1),(119,113,1)]+V((125,400))+[(104,176),(98.5,188),(107,200),(109,212),(107,229),(117,240),(123,250),(118,262),(110,270),(108,281),(110,288),(108,300),(107,312),(113,330),(121,337),(131,340),(133,352),(126,360),(127,375)]
SOUTH=[(200,375),(202,357),(212,351),(212,343),(221,336),(230,336),(240,340),(250,341),(253,330)]+[(254,325),(266,323),(268,310),(280,299),(286.5,287),(288,281.2,1),(286,279.5,1),(281.6,279.4,1),(279.4,278.7,1),(281.6,277.5,1),(285,276.1,1),(288.6,274.3,1),(297,264.5),(305,258),(310,254),(313,246),(315,241),(313,235),(317,222),(316,210),(320,200),(321,190),(321,178),(322.5,167),(320,161)]
EAST=[(320,161),(322.5,167),(325.5,176),(326,190),(327,202),(330,215),(331,228),(332,235),(331,241),(338,250)]+[(345,256.5),(353,255),(360,258),(364,263),(372,259),(400,256),(409,253),(420,252.5),(433,259),(444,266),(455,261),(457,252),(460.5,240),(454,228),(449.5,215),(447,203),(449,190),(446.5,172),(451,157),(446,144),(452,135),(457,127),(464,115),(471,110),(472.3,107.6,1),(471.4,103,1),(469.2,99.2,1),(464.2,94.2,1),(460.6,90.6,1),(452,83),(450,70),(447,50),(448,38),(445,20)]
WASTE=[(445,20),(448,38),(447,50),(450,70),(452,83),(460.6,90.6,1),(466.8,93,1),(472.8,99,1),(476.3,103.2),(482,98),(492,95),(502,89),(512,85)]+V((1340,212),(1338,180),(1360,120),(1372,62))+[(533,18)]
DESPAIR=[(502.8,124),(502.6,126.5),(500.5,128),(493,129),(489,124),(490,117),(495,112),(507,109),(516,111),(518,113),(516,115)]
ISLET=[(484,134),(488,131.5),(491,134),(487,138),(484,134)]
THANATOS=[(364,385),(363,366),(365,357),(361,350),(360,344),(367,340),(370,335),(384,333),(392,326),(402,328),(414,324),(424,329),(429,335),(437,336),(441,344),(438,349),(430,353),(427,360),(427,385)]
LEFT=[(332,343),(335,334),(345,331),(349,336),(345,344),(349,351),(345,358),(337,356),(335,350),(332,343)]
LOW=[(224,385),(224,366),(228,362),(234,358),(239,354.5),(245,357),(247,361),(243,368)]
def trace(dark,pts,cover,sm=2.6):
    d=dark[::2,::2]; soft=ndi.gaussian_filter(d,1.3); H,Wd=d.shape; q=[]
    fixed=[len(p)>2 for p in pts]
    for u,v,*fx in pts:                                       # a point goes to the darkest place near it, unless off the sheet
        x,y=int(u*S/2),int(v*S/2)
        if fx or not(8<y<H-8) or not cover[min(y,H-1)*2,min(x,Wd-1)*2]: q.append((x,y)); continue
        r=5; b=soft[y-r:y+r+1,x-r:x+r+1]+np.hypot(*np.mgrid[-r:r+1,-r:r+1])*.03; j=np.unravel_index(b.argmin(),b.shape); q.append((x-r+j[1],y-r+j[0]))
    if pts[0]==pts[-1]: q[-1]=q[0]
    out=[]
    for (x0,y0),(x1,y1),f0,f1 in zip(q,q[1:],fixed,fixed[1:]):
        if f0 and f1: out.append((x0,y0)); continue
        a,b,c,e=max(min(x0,x1)-9,0),max(min(y0,y1)-9,0),min(max(x0,x1)+10,Wd),min(max(y0,y1)+10,H); w=np.where(cover[b*2:e*2:2,a*2:c*2:2],.04+np.clip(soft[b:e,a:c]-.12,0,1)**2*3,.3); h,k=w.shape; n=np.arange(h*k).reshape(h,k); I,J,C=[],[],[]
        for dy,dx in ((0,1),(1,0),(1,1),(1,-1)):
            A=np.s_[0:h-dy,max(0,-dx):k-max(0,dx)]; B=np.s_[dy:h,max(0,dx):k+min(0,dx)]; I.append(n[A].ravel()); J.append(n[B].ravel()); C.append(((w[A]+w[B])/2*np.hypot(dy,dx)).ravel())
        G=coo_matrix((np.concatenate(C),(np.concatenate(I),np.concatenate(J))),(h*k,h*k)).tocsr(); s,t=n[y0-b,x0-a],n[y1-b,x1-a]; _,pr=dijkstra(G,False,s,return_predecessors=True); path=[]
        while t!=s and t>=0: path.append((t%k+a,t//k+b)); t=pr[t]
        out+=[(x0,y0)]+path[::-1][:-1]
    out.append(q[-1]); p=np.array(out,float)*2+1; seg=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; t=np.arange(0,seg[-1],1.); p=np.column_stack([np.interp(t,seg,p[:,i]) for i in (0,1)])
    shut=pts[0]==pts[-1]; return np.column_stack([ndi.gaussian_filter1d(p[:,i],sm,mode='wrap' if shut else 'nearest') for i in (0,1)])
def coasts(dark,cover):
    OUT=dark.shape; T={k:trace(dark,v,cover) for k,v in dict(west=WEST,south=SOUTH,east=EAST,waste=WASTE,despair=DESPAIR,islet=ISLET,thanatos=THANATOS,left=LEFT,low=LOW).items()}
    im=Image.new('L',(OUT[1],OUT[0]),0); d=ImageDraw.Draw(im); poly=lambda *a:d.polygon([tuple(x) for x in np.concatenate(a)],fill=255)
    poly(T['west'],T['south'],T['east'])
    for k in('waste','despair','islet','thanatos','left','low'): poly(T[k])
    land=np.asarray(im)>127; ln=Image.new('L',(OUT[1]*2,OUT[0]*2),0); d=ImageDraw.Draw(ln)
    for v in T.values(): d.line([tuple(x) for x in v*2],fill=255,width=1)
    far=ndi.distance_transform_edt(np.asarray(ln)<128)/2                 # distance to the middle of the line, in pixels
    return T,land,far

Q=lambda *p:[(63.9+.3401*x,11.1+.3401*y) for x,y in p]
RIVERS=[[(105.5,171)]+Q((132,475),(160,487),(190,478),(215,455),(250,433),(290,448),(320,478),(345,472))+[(189.9,173.2,1)],
 [(188.3,230.3,1)]+Q((395,685),(425,722),(455,718),(480,705),(510,690),(530,720),(535,750),(570,765),(600,787))+[(275,279.2),(280,278.6,1),(284.4,278.1,1)],
 [(190.2,253.2,1)]+Q((400,703),(412,702)), [(268.5,78.3,1)]+Q((635,235),(665,270),(695,295),(730,330),(735,390))+[(320,161)],
 [(266.5,97.9,1)]+Q((640,268),(667,274)), [(335.4,74.8,1)]+Q((775,225),(730,245),(700,265),(692,292)), [(271.7,30.5,1),(274.5,38),(276,43),(277.2,48),(278.4,52.5,1)], [(249.4,78.6,1),(251.5,83.5),(256.5,86.3),(260,88.5),(262.8,92.6,1)]]
def rivers(dark,cover,joins):
    OUT=dark.shape; ln=Image.new('L',(OUT[1]*2,OUT[0]*2),0); d=ImageDraw.Draw(ln); ends=[]; P=[]
    for r in RIVERS:
        p=trace(dark,r,cover,2.0)
        for e in (0,-1):                                      # a side river runs into the middle of the one it joins
            if P:
                q=np.concatenate(P); j=np.hypot(*(q-p[e]).T).argmin()
                if 0<np.hypot(*(q[j]-p[e]))<14: p=np.vstack([q[j:j+1],p] if e==0 else [p,q[j:j+1]])
        P.append(p); ends+=[P[-1][0],P[-1][-1]]; d.line([tuple(x) for x in P[-1]*2],fill=255,width=1)
    far,at=ndi.distance_transform_edt(np.asarray(ln)<128,return_indices=True); free=np.full(ln.size[::-1],99.)      # how far along the river its free end is, in pixels
    for i,p in enumerate(P):
        rest=np.concatenate([q for j,q in enumerate(P) if j!=i]+[joins])
        for e in (p,p[::-1]):
            if np.hypot(*(rest-e[0]).T).min()<14: continue
            for k,(x,y) in enumerate(e[:99]):
                a,b=int(y*2),int(x*2); v=free[max(a-2,0):a+3,max(b-2,0):b+3]; np.minimum(v,k,out=v)
    return far/2,ends,free[at[0],at[1]]
