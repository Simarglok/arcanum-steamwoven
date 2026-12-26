import sys,os,time; import numpy as np; from PIL import Image; from scipy import ndimage as ndi
W=sys.argv[1]; sys.path.insert(0,W+'/tmp'); import relief as RL, dents as D
S=2406/668; g=ndi.gaussian_filter; L=RL.L; z=np.load(W+'/tmp/stageB.npz'); new,tone,cover=[z[k].astype(float) for k in('new','tone','cover')]
o=np.asarray(Image.open(W+'/in/626.png').convert('RGB'),float); mask=np.load(W+'/tmp/m626.npy'); yy,xx=np.mgrid[0:1440,0:2406]; uu,vv=(xx+.5)/S,(yy+.5)/S
A=np.asarray(Image.open(W+'/tmp/stageB.png'),float)[...,3:]/255; desk=np.asarray(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGB'),float)
lay=lambda n:(n.clip(0,255)*cover[...,None]+desk*(1-A)).clip(0,255)
p=RL.parts(new,o,mask,cover,uu,vv,tone); f,_,_=RL.field(o,mask,uu.shape,uu,vv); own=ndi.map_coordinates(f,[vv-.5,uu-.5],order=3,mode='nearest'); own/=own.std()
c=(o@L)[270:350,390:440]; 
PB=(1442,1059,1532,1129); LB=(520,600,610,670)
def bands(a,b): a=(a@L)[b[1]:b[3],b[0]:b[2]]; q=[a]+[g(a,s) for s in(1.2,4,12)]; return np.round([float((q[i]-q[i+1]).std()) for i in range(3)],2)
O=np.asarray(Image.fromarray(o.astype('uint8')).resize((2406,1440),3),float); r3=np.asarray(Image.open(W+'/tmp/R3.png').convert('RGB'),float)
free=ndi.binary_erosion(RL.field.free>.5,iterations=2).astype(float); print('orig',bands(O,PB),bands(O,LB),'spread',RL.spread(o,free).round(4)); print('R3',bands(r3,PB),bands(r3,LB),RL.spread(r3,free).round(4))
BIG=((1.6,1.1,.030),(2.6,1.5,.018),(4.2,2.0,.009),(6.5,2.7,.0035),(10.,3.4,.0011))
V={'N7':dict(sizes=((1.3,.95,.036),(2.2,1.3,.020),(3.6,1.75,.010),(5.8,2.4,.0042),(9.,3.1,.0014)),tooth=.35,soft=.62,body=.3),'N4':dict(sizes=BIG,tooth=.35,soft=.8),'N5':dict(sizes=BIG,tooth=.35,soft=1.15,body=.45),'N6':dict(sizes=((2.2,1.5,.02),(3.6,2.1,.012),(5.6,2.9,.005),(8.5,3.7,.002),(13.,4.4,.0006)),tooth=.45,soft=.9,body=.35)}
want=np.mean([bands(r3,PB)[1],bands(r3,LB)[1]])
for k in sys.argv[2:] or V:
    x=D.dents(own,**V[k]); q=(x,p[1],p[2],p[3])
    for am in np.arange(.01,.12,.002):
        n=lay(RL.laid(new,q,am,0,.45)); v=np.mean([bands(n,PB)[1],bands(n,LB)[1]])
        if v>=want: break
    zone=np.zeros(uu.shape); zone[652:730,300:2110]=1; zone[930:1330,1112:1164]=1; zone=g(zone,5)[...,None]; dif=(n-r3)@L; hor=g(dif,(1.5,14)); ver=g(dif,(14,1.5)); line=np.where((yy<900),hor,ver)[...,None]; n=(n-zone*line).clip(0,255)      # the folds keep the light of the accepted sheet
    Image.fromarray(n.astype('uint8')).save(f'{W}/tmp/{k}.png'); print(k,round(am,3),bands(n,PB),bands(n,LB),RL.spread(n,free).round(4))
