import sys,numpy as np; from PIL import Image; from scipy import ndimage as ndi
W=sys.argv[1]; w=np.asarray(Image.open(W+'/tmp/world.png').convert('RGB'),float); L=np.array([.299,.587,.114]); g=ndi.gaussian_filter
for k,b in (('763',(960,930,1760,1470)),('806',(490,700,1040,1090))):
    p=w[b[1]:b[3],b[0]:b[2]]; lum=p@L; paper=np.dstack([g(ndi.percentile_filter(p[...,c],60,size=25),5) for c in range(3)])
    r=lum/(paper@L); core=g(r,.7)<.50; lb,_=ndi.label(g(r,.7)<.70,np.ones((3,3))); hit=np.bincount(lb.ravel(),weights=core.ravel()); ok=hit>=3; ok[0]=False
    big=ok[lb]; dens=g(big.astype(float),1.0)
    hue=(p[...,0]/np.maximum(p[...,2],1))/(paper[...,0]/np.maximum(paper[...,2],1)); h=g(hue,.8)>1.18; l2,_=ndi.label(h,np.ones((3,3))); sl=ndi.find_objects(l2); o2=np.zeros(l2.max()+1,bool)
    for i,s in enumerate(sl,1): o2[i]=np.hypot(s[0].stop-s[0].start,s[1].stop-s[1].start)>14
    ink=big|o2[l2]; near=ndi.binary_dilation(ink,iterations=1); a=np.clip(g(near.astype(float),.6)*1.15,0,1)[...,None]
    soft=np.dstack([ndi.median_filter(p[...,c],5) for c in range(3)]); soft=np.minimum(np.dstack([g(soft[...,c],1.2) for c in range(3)])*1.03,paper)
    out=p*a+paper*(1-a); Image.fromarray(out.clip(0,255).astype('uint8')).save(f'{W}/tmp/wl{k}.png'); Image.fromarray(paper.clip(0,255).astype('uint8')).save(f'{W}/tmp/wp{k}.png')
