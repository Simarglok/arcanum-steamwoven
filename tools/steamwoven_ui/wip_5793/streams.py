"""806: the river as on 626, two ink lines of living width with the original's dark water between them, no grass beside"""
import numpy as np
from scipy import ndimage as ndi
from PIL import Image, ImageDraw
import coast as CO
S=2406/668; g=ndi.gaussian_filter
MAIN=[(436,12,1),(437.8,15.3),(454.6,30),(473.5,46.8),(486,61.5),(494.5,76),(505,87.7),(519.7,101.4),(536.6,113),(551,126.6),(563.9,141,1),(571.7,149.2,1)]
LOWER=[(571.7,149.2,1),(577,156,1),(582.8,163.4,1),(588.9,172.5,1),(592.4,181.7,1),(593.5,190.8,1),(592.4,203,1),(591.4,216,1),(591.4,231.3,1),(592.4,244.5,1),(596,255.6,1),(603,268.8,1),(609,282,1),(615.2,296.2,1),(619.8,307,1)]
LEFT=[(410.5,63.6,1),(425,70),(448,76),(469,83.5),(490,89.8),(506,89.4,1)]
RIGHT=[(606,48.6,1),(587,53),(568,62.5),(553,75),(545,88.8),(539.7,103.5),(538.8,114.5,1)]
CORNER=[(96,343.5,1),(103,345.5,1),(109,349,1),(116,355,1)]
BRIDGE=[(562,154),(566,155.5),(575,151),(584,149),(584.5,145),(589,145),(589.6,149),(595,152),(594.6,147),(600.3,147),(601.2,163.5),(592,160.5),(587,159.5),(582,162.5),(576,172.6),(572,172.6),(561.7,169.5)]
LINE={'main':4.4,'lower':5.2,'left':2.8,'right':4.3,'corner':4.4}      # ink of each bank, pixels
WIDTH={'main':5.6,'lower':7.6,'left':4.8,'right':6.0,'corner':4.8}      # units, bank to bank
def draw(new,o,T,cover,uu,vv,bridge,seed=806):
    OUT=uu.shape; rng=np.random.default_rng(seed); nz=lambda k:(lambda q:q/q.std())(g(rng.normal(size=OUT),k)); L=np.array([.299,.587,.114]); l=o@L
    dk=ndi.map_coordinates(g(np.clip(l/np.maximum(g(ndi.percentile_filter(l,65,size=21),3),30),0,1.1),.9),[vv-.5,uu-.5],order=1,mode='nearest')
    far=np.full(OUT,99.); half=np.full(OUT,1.); pen=np.full(OUT,3.); im=Image.new('L',(OUT[1],OUT[0]),0); ImageDraw.Draw(im).polygon([(a*S,b*S) for a,b in BRIDGE],fill=255); bridge=g(np.asarray(im)/255.,.8)
    for k,p in dict(main=MAIN,lower=LOWER,left=LEFT,right=RIGHT,corner=CORNER).items():
        t=CO.trace(1-(1-g(dk,6.))*1.7,p,cover>.5,11.); im=Image.new('L',(OUT[1]*2,OUT[0]*2),0); ImageDraw.Draw(im).line([tuple(x) for x in t*2],fill=255,width=1); d=(ndi.distance_transform_edt(np.asarray(im)<128)/2)[::2,::2]
        h=np.full(OUT,WIDTH[k]*S/2)
        if k in('corner','left'): e=p[-1] if k=='corner' else p[0]; h=h*np.clip(.22+np.hypot(uu-e[0],vv-e[1])/WIDTH[k]/2.0,0,1)      # a free end narrows
        at=d-h<far-half; far=np.where(at,d,far); half=np.where(at,h,half); pen=np.where(at,LINE[k],pen)
    h=half+.5*nz(14)+.25*nz(5); line=g(pen,4)*(1+.16*nz(11)+.08*nz(4)); aa=lambda a:np.clip(a+.5,0,1); body=aa(h-far); water=aa(h-line-far)
    pick=lambda pc:np.dstack([ndi.map_coordinates(g(ndi.percentile_filter(o[...,c],pc,size=(5,5)),1.2),[vv-.5,uu-.5],order=1,mode='nearest') for c in range(3)])
    streak=np.clip(.86+.10*nz(1.3)+.07*nz(3),.6,1.12)[...,None]; ink=pick(6)*.62; ink=ink*np.minimum(1,30/np.maximum(ink@L,1))[...,None]; wet=pick(62)*np.array([1.04,.97,.88]); speck=np.clip((nz(1.7)-1.15)/.7,0,1)[...,None]; wet=((wet@L)[...,None]*.10+wet*.90)*(streak+.04)*(1-.36*np.clip((nz(2.1)-.9)/.8,0,1))[...,None]; wet=wet+speck*np.array([44.,37.,33.]); wet=wet*np.clip(1-.10*np.clip(1-(h-line-far)/3,0,1),0,1)[...,None]; free=1-bridge; gone=np.clip((h+15-far)/4,0,1)*free
    paper=T*(1+0*uu)[...,None]; wash=1-.10*np.exp(-np.clip(far-h,0,None)/7)[...,None]*np.array([1.2,.6,.8]); keep=np.clip(1-(new@L)/np.maximum(T@L,1),0,1)
    out=new*(1-gone[...,None])+paper*wash*gone[...,None]; b,w=(body*free)[...,None],(water*free)[...,None]
    return out*(1-b)+(ink*(1-w)+wet*(1+.05*nz(3)[...,None])*w)*b
