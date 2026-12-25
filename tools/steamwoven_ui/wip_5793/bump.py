import sys; W=sys.argv[1]; sys.path.insert(0,W+'/tmp'); import numpy as np; from PIL import Image; from scipy import ndimage as ndi
S=2406/668; L=np.array([.299,.587,.114]); g=ndi.gaussian_filter; rd=lambda p,w:np.asarray(Image.open(p).convert('RGB').resize((w,round(w*1440/2406)),3),float)@L
at={'763':[(280,294),(350,230),(249,190),(480,150)],'806':[(341,350),(349,125),(400,330),(440,300)]}
def half(a,x,y,k):
    b=a[int((y-14)*k):int((y+14)*k),int((x-14)*k):int((x+14)*k)]; b=b-g(b,6*k); b=(b-b.mean())/b.std(); F=np.fft.fft2(b); c=np.fft.fftshift(np.fft.ifft2(np.abs(F)**2).real); c/=c.max(); h,w=c.shape; yy,xx=np.mgrid[0:h,0:w]; r=np.hypot(yy-h//2,xx-w//2)/k*S; m=[c[(r>q-.5*S/k*1)&(r<=q+.5*S/k*1)].mean() for q in np.arange(0,16,.5)]; i=next(i for i,v in enumerate(m) if v<.5); return i*.5
for k in('763','806'):
    print(k,'half-correlation, sheet px: original',np.mean([half(rd(f'{W}/in/{k}.png',2406),x,y,S) for x,y in at[k]]).round(2),*[f"{s} {np.mean([half(rd(f'{W}/tmp/n{k}_{s}_desk.png',2406),x,y,S) for x,y in at[k]]):.2f}" for s in('S1','S2')])
