import sys,numpy as np
from PIL import Image
from scipy import ndimage as ndi
W=sys.argv[1];sys.path.insert(0,W+'/tmp');import relief as RL,ragpaper as RP
S=2406/668;g=ndi.gaussian_filter;L=RL.L;z=np.load(W+'/tmp/stageB.npz');new,tone,cover=[z[k].astype(float) for k in('new','tone','cover')]
A=np.asarray(Image.open(W+'/tmp/stageB.png'),float)[...,3:]/255;desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float);q=np.clip((new@L)/np.maximum(tone@L,1),0,1);through=.35+.65*np.clip((q-.45)/.4,0,1);edge=np.clip((cover-.9)*10,0,1)
AM=float(sys.argv[3]) if len(sys.argv)>3 else .042
for k in sys.argv[2].split(','):
    x=RP.paper(cover.shape,seed=626,**RP.KINDS[k]);f=RP.flecks(cover.shape,626)*np.clip((q-.6)/.2,0,1)*edge
    n=new*(1+(AM*x*through*edge)[...,None])*(1-f[...,None]*np.array([.75,.9,1.]));n=(n.clip(0,255)*cover[...,None]+desk*(1-A)).clip(0,255)
    Image.fromarray(n.astype('uint8')).save(f'{W}/tmp/{k}.png');l=(n@L)[1059:1129,1442:1532];s=[l]+[g(l,t) for t in(.7,1.4,2.8,5.6,11)];print(k,[round(float(100*(s[i]-s[i+1]).std()/l.mean()),2) for i in range(5)])
