"""806: the river as on 626, two ink lines of living width with the original's dark water between them, no grass beside"""
import numpy as np
from scipy import ndimage as ndi
from PIL import Image, ImageDraw
import coast as CO
S=2406/668; g=ndi.gaussian_filter
MAIN=[(436,12,1),(437.8,15.3),(454.6,30),(473.5,46.8),(486,61.5),(494.5,76),(505,87.7),(519.7,101.4),(536.6,113),(551,126.6),(563.9,137),(574.4,150.8),(581,163,1)]
LOWER=[(581,163,1),(591.6,185),(594,216),(590,240),(596,264),(606,283),(616,306,1)]
LEFT=[(410.5,63.6,1),(425,70),(448,76),(469,83.5),(490,89.8),(506,89.4,1)]
RIGHT=[(606,48.6,1),(587,53),(568,62.5),(553,75),(545,88.8),(539.7,103.5),(538.8,114.5,1)]
CORNER=[(97,341,1),(106,346),(117,354.5,1)]
WIDTH={'main':5.5,'lower':5.7,'left':4.5,'right':5.2,'corner':4.8}      # units, bank to bank
def draw(new,o,T,cover,uu,vv,bridge,seed=806):
    OUT=uu.shape; rng=np.random.default_rng(seed); nz=lambda k:(lambda q:q/q.std())(g(rng.normal(size=OUT),k)); L=np.array([.299,.587,.114]); l=o@L
    dk=ndi.map_coordinates(g(np.clip(l/np.maximum(g(ndi.percentile_filter(l,65,size=21),3),30),0,1.1),.9),[vv-.5,uu-.5],order=1,mode='nearest')
    far=np.full(OUT,99.); half=np.full(OUT,1.)
    for k,p in dict(main=MAIN,lower=LOWER,left=LEFT,right=RIGHT,corner=CORNER).items():
        t=CO.trace(1-(1-g(dk,6.))*1.7,p,cover>.5,11.); im=Image.new('L',(OUT[1]*2,OUT[0]*2),0); ImageDraw.Draw(im).line([tuple(x) for x in t*2],fill=255,width=1); d=(ndi.distance_transform_edt(np.asarray(im)<128)/2)[::2,::2]
        h=WIDTH[k]*S/2; at=d-h<far-half; far=np.where(at,d,far); half=np.where(at,h,half)
    h=half+.5*nz(14)+.25*nz(5); line=2.7+.5*nz(11)+.25*nz(4); aa=lambda a:np.clip(a+.5,0,1); body=aa(h-far); water=aa(h-line-far)
    pick=lambda pc:np.dstack([ndi.map_coordinates(g(ndi.percentile_filter(o[...,c],pc,size=(5,5)),1.2),[vv-.5,uu-.5],order=1,mode='nearest') for c in range(3)])
    ink=np.minimum(pick(6)*.55,60); wet=pick(62); wet=wet*np.clip(1-.10*np.clip(1-(h-line-far)/3,0,1),0,1)[...,None]; free=1-bridge; gone=np.clip((h+15-far)/4,0,1)*free
    paper=T*(1+0*uu)[...,None]; wash=1-.10*np.exp(-np.clip(far-h,0,None)/7)[...,None]*np.array([1.2,.6,.8]); keep=np.clip(1-(new@L)/np.maximum(T@L,1),0,1)
    out=new*(1-gone[...,None])+paper*wash*gone[...,None]; b,w=(body*free)[...,None],(water*free)[...,None]
    return out*(1-b)+(ink*(1-w)+wet*(1+.05*nz(3)[...,None])*w)*b
