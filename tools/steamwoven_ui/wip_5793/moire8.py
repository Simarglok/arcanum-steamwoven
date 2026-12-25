"""regular pattern on each sheet's three plainest pieces, at the three window sizes: the highest single peak over its own ring, original against new"""
import sys; import numpy as np; from PIL import Image; from scipy import ndimage as ndi
W=sys.argv[1]; L=np.array([.299,.587,.114]); g=ndi.gaussian_filter
def peak(a):
    b=a-g(a,max(1.5*a.shape[0]/21,2)); b=b/b.std(); F=np.abs(np.fft.fftshift(np.fft.fft2(b*np.outer(np.hanning(b.shape[0]),np.hanning(b.shape[1])))))**2; h,w=F.shape; yy,xx=np.mgrid[0:h,0:w]; r=np.hypot((yy-h//2)/h,(xx-w//2)/w); q=(r*40).astype(int); m=ndi.mean(F,q,np.arange(q.max()+1)); return (F/m[q])[(r>.06)&(r<.5)].max()
for k in sys.argv[2:]:
    O=Image.open(f'{W}/in/{k}.png').convert('RGB'); N=Image.open(f'{W}/tmp/n{k}_desk.png').convert('RGB'); a=np.asarray(O,float)@L; v=ndi.uniform_filter(g(np.asarray(N.resize((668,400),Image.BOX),float)@L,1)**2,21)-ndi.uniform_filter(g(np.asarray(N.resize((668,400),Image.BOX),float)@L,1),21)**2; lum=ndi.uniform_filter(a,21); v[lum<(90 if k!='816' else 60)]=1e9; v[:14]=v[-14:]=1e9; v[:,:14]=v[:,-14:]=1e9; at=[]
    at=[(110,170),(90,430),(200,480)] if k=="816" else [(230,358),(203,249),(100,530)] if k=="763" else at
    if k not in("816","763"): 
      for _ in range(3): j,i=np.unravel_index(v.argmin(),v.shape); at.append((j,i)); v[max(j-24,0):j+25,max(i-24,0):i+25]=1e9
    out=[]
    for wide in(2406,1805,963):
        s=wide/668; r=lambda im:np.asarray(im.resize((wide,round(wide*1440/2406)),Image.BILINEAR,reducing_gap=None),float)@L; p=[max(peak(x[int((j-10)*s):int((j+11)*s),int((i-10)*s):int((i+11)*s)]) for j,i in at) for x in(r(O),r(N))]; out.append(f'{wide}: {p[0]:.0f} -> {p[1]:.0f}')
    print(k,' | '.join(out),'at',[(int(i),int(j)) for j,i in at])
