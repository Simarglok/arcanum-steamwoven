"""regular pattern of the plain sea at the three window sizes: highest single peak of the spectrum over the level of its own ring, linear scaling as the viewer draws"""
import sys; import numpy as np; from PIL import Image; from scipy import ndimage as ndi
W=sys.argv[1]; L=np.array([.299,.587,.114]); src={'original':W+'/in/626.png','sample B':W+'/tmp/shownB_desk.png','first whole sheet':W+'/tmp/w7.png',**{k:f'{W}/tmp/{k}.png' for k in('R0','R1','R2','R3')}}
Image.open(W+'/comp/7-tarant-whole.png').convert('RGB').crop((0,44,2406,1484)).save(W+'/tmp/w7.png')
for wide in(2406,1805,963):
    row=[]
    for k,p in src.items():
        im=Image.open(p).convert('RGB'); im=im.resize((wide,round(wide*1440/2406)),Image.BILINEAR,reducing_gap=None); a=np.asarray(im,float)@L; s=wide/668; b=a[int(294*s):int(312*s),int(390*s):int(440*s)] if False else a[int(280*s):int(301*s),int(393*s):int(414*s)]
        b=b-ndi.gaussian_filter(b,max(1.5*s,2)); b=b/b.std(); F=np.abs(np.fft.fftshift(np.fft.fft2(b*np.outer(np.hanning(b.shape[0]),np.hanning(b.shape[1])))))**2; h,w=F.shape; yy,xx=np.mgrid[0:h,0:w]; r=np.hypot((yy-h//2)/h,(xx-w//2)/w); q=(r*40).astype(int); m=ndi.mean(F,q,np.arange(q.max()+1)); ok=(r>.06)&(r<.5); row.append(f'{k} {(F/m[q])[ok].max():.1f}')
    print(wide,' | '.join(row))
