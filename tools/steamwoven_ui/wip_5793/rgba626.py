import sys,numpy as np
from PIL import Image
from scipy import ndimage as ndi
W=sys.argv[1];sys.path.insert(0,W+'/tmp');import relief as RL,ragpaper as RP
L=RL.L;z=np.load(W+'/tmp/stageB.npz');new,tone,cover=[z[k].astype(float) for k in('new','tone','cover')]
A=np.asarray(Image.open(W+'/tmp/stageB.png'),float)[...,3:]/255;desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float)
q=np.clip((new@L)/np.maximum(tone@L,1),0,1);through=.35+.65*np.clip((q-.45)/.4,0,1);edge=np.clip((cover-.9)*10,0,1)
x=RP.paper(cover.shape,seed=626,**RP.KINDS['V1']);f=RP.flecks(cover.shape,626)*np.clip((q-.6)/.2,0,1)*edge
n=new*(1+(.044*x*through*edge)[...,None])*(1-f[...,None]*np.array([.75,.9,1.]))
prem=n.clip(0,255)*cover[...,None];c=(prem/np.maximum(A,1/255)).clip(0,255);c[A[...,0]==0]=0
Image.fromarray(np.dstack([np.rint(c),np.rint(A[...,0]*255)]).astype('uint8'),'RGBA').save(W+'/tmp/n626.png')
def on(p):
    r=np.asarray(Image.open(p),float);a=r[...,3:]/255;return r[...,:3]*a+desk*(1-a)
for a,b in(('n626','V1'),('n803','n803_desk')):
    d=np.abs(on(f'{W}/tmp/{a}.png')-np.asarray(Image.open(f'{W}/tmp/{b}.png').convert('RGB'),float));print(a,'max',d.max().round(2),'mean',d.mean().round(3),'size',Image.open(f'{W}/tmp/{a}.png').size)
