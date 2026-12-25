import sys; import numpy as np; from PIL import Image,ImageDraw,ImageFont; from scipy import ndimage as ndi
W=sys.argv[1]; sys.path.insert(0,W+'/tmp'); import relief as RL
S=2406/668; g=ndi.gaussian_filter; L=RL.L; z=np.load(W+'/tmp/stageB.npz'); new,tone,cover=[z[k].astype(float) for k in('new','tone','cover')]
o=np.asarray(Image.open(W+'/in/626.png').convert('RGB'),float); mask=np.load(W+'/tmp/m626.npy'); yy,xx=np.mgrid[0:1440,0:2406]; uu,vv=(xx+.5)/S,(yy+.5)/S
A=np.asarray(Image.open(W+'/tmp/stageB.png'),float)[...,3:]/255; desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float)
lay=lambda n:(n.clip(0,255)*cover[...,None]+desk*(1-A)).clip(0,255)
q0=np.clip((new@L)/np.maximum(tone@L,1),0,1); plain=np.clip((q0-.8)/.1,0,1)[...,None]; new=new-.0*plain*(new-np.dstack([g(new[...,c],1.2) for c in range(3)]))     # the sample's own finest grain
TARGET={'R1':(5.4,9),'R2':(5.9,9),'R3':(6.5,9)}
RATIO=float(sys.argv[2]) if len(sys.argv)>2 else 1.3
PB=(1442,1059,1532,1129)       # the plain piece of sea all the numbers are taken from
def bands(a,b=PB): a=(a@L)[b[1]:b[3],b[0]:b[2]]; q=[a]+[g(a,s) for s in(1.2,4,12)]; return np.array([float((q[i]-q[i+1]).std()) for i in range(3)]+[float(q[3].std())])
p=RL.parts(new,o,mask,cover,uu,vv,tone); print('specks',p[4],'base',bands(lay(new)).round(2)); m=np.s_[PB[1]-60:PB[3]+60,PB[0]-60:PB[2]+60]; small=lambda f,c:RL.laid(new[m],(p[0][m],p[1][m],p[2][m],p[3][m]),f,c,.8); sb=(60,60,150,130); res={}
al_=lambda t:next(f for f in np.arange(.002,.09,.0005) if bands(small(f,0),sb)[1]>=t)
cut=lambda a:a[PB[1]:PB[3],PB[0]:PB[2]]; st=lambda v:(round(float(((v-v.mean())**4).mean()/v.var()**2-3),2),round(float((np.abs(v-v.mean())<.25*v.std()).mean()),3)); base=lay(new); bd=lambda a:g(a,1.2)-g(a,12)
oo=np.asarray(Image.fromarray(o.astype('uint8')).resize((2406,1440),3),float)@L; ob=bd(oo); print('original   kurtosis, flat share',st(cut(ob)),'std',cut(ob).std().round(2))
for k,t in {'R1':4.4,'R2':5.0,'R3':5.6}.items():
    f=al_(t); n=lay(RL.laid(new,p,f,0,.45)); res[k]=bands(n); Image.fromarray(n.astype('uint8')).save(f'{W}/tmp/{k}.png'); d=bd((lay(RL.laid(new,p,f,0,0))-base)@L); print(k,'amount',round(f,4),res[k].round(2),'relief alone: kurtosis, flat share',st(cut(d)),'std',cut(d).std().round(2)); np.save(f'{W}/tmp/rel{k}.npy',d.astype('f4'))
np.save(W+'/tmp/relO.npy',ob.astype('f4'))
Image.fromarray(lay(new).astype('uint8')).save(W+'/tmp/R0.png'); np.save(W+'/tmp/reached.npy',np.array([res[k] for k in('R1','R2','R3')]))
