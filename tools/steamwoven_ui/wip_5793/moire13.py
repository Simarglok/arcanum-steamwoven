import sys,numpy as np
from PIL import Image
from scipy import ndimage as ndi
src=open(sys.argv[1]+'/tmp/moire9.py').read().split('for k in sys.argv[2:]')[0];exec(src)
at=[(20,60),(20,230),(20,470),(108,216),(108,470),(200,650),(330,28),(200,640)]
I={'orig':Image.open(W+'/in/788.png').convert('RGB'),**{k:Image.open(f'{W}/tmp/{k}.png').convert('RGB') for k in('old788_desk','n788_desk')}}
for k,im in I.items():
  o=[]
  for wide in(2406,1805,963):
    s=wide/668;x=np.asarray(im.resize((wide,round(wide*1440/2406)),2),float)@L;p=[peak(x[int((j-10)*s):int((j+11)*s),int((i-10)*s):int((i+11)*s)]) for j,i in at];o.append((round(max(p),1),round(float(np.mean(p)),1)))
  print(k,'max,mean',o)
