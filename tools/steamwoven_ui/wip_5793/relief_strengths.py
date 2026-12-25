import sys; import numpy as np; from PIL import Image,ImageDraw,ImageFont; from scipy import ndimage as ndi
W=sys.argv[1]; sys.path.insert(0,W+'/tmp'); import relief as RL
S=2406/668; g=ndi.gaussian_filter; L=RL.L; z=np.load(W+'/tmp/stageB.npz'); new,tone,cover=[z[k].astype(float) for k in('new','tone','cover')]
o=np.asarray(Image.open(W+'/in/626.png').convert('RGB'),float); mask=np.load(W+'/tmp/m626.npy'); yy,xx=np.mgrid[0:1440,0:2406]; uu,vv=(xx+.5)/S,(yy+.5)/S
A=np.asarray(Image.open(W+'/tmp/stageB.png'),float)[...,3:]/255; desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float)
lay=lambda n:(n.clip(0,255)*cover[...,None]+desk*(1-A)).clip(0,255)
q0=np.clip((new@L)/np.maximum(tone@L,1),0,1); plain=np.clip((q0-.8)/.1,0,1)[...,None]; new=new-.0*plain*(new-np.dstack([g(new[...,c],1.2) for c in range(3)]))     # the sample's own finest grain
RATIO=float(sys.argv[2]) if len(sys.argv)>2 else 1.3
PB=(1442,1059,1532,1129)       # the plain piece of sea all the numbers are taken from
def bands(a,b=PB): a=(a@L)[b[1]:b[3],b[0]:b[2]]; q=[a]+[g(a,s) for s in(1.2,4,12)]; return np.array([float((q[i]-q[i+1]).std()) for i in range(3)]+[float(q[3].std())])
p=RL.parts(new,o,mask,cover,uu,vv,tone); print('specks',p[4],'base',bands(lay(new)).round(2)); m=np.s_[PB[1]-60:PB[3]+60,PB[0]-60:PB[2]+60]; small=lambda f,c:RL.laid(new[m],(p[0][m],p[1][m],p[2][m],p[3][m]),f,c,.8); sb=(60,60,150,130); res={}
for k,(b1,b2) in {'R1':(5.0,3.7),'R2':(5.6,4.2),'R3':(6.2,4.7)}.items():
    best=min(((abs(q[1]-b1)+abs(q[2]-b2),f,c) for c in np.arange(.004,.05,.001) for f in [RATIO*c] for q in [bands(small(f,c),sb)]),key=lambda t:t[0]); _,f,c=best; n=lay(RL.laid(new,p,f,c,.8)); res[k]=bands(n); print(k,'amounts',round(f,3),round(c,3),'reached',res[k].round(2)); Image.fromarray(n.astype('uint8')).save(f'{W}/tmp/{k}.png')
Image.fromarray(lay(new).astype('uint8')).save(W+'/tmp/R0.png'); np.save(W+'/tmp/reached.npy',np.array([res[k] for k in('R1','R2','R3')]))
