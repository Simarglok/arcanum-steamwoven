import sys,numpy as np
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
W=Path(sys.argv[1]);B=W.parent.parent
sys.path.insert(0,str(W/'tmp/rb5925/tools/steamwoven_ui'))
import reading_backdrop as rb
L=lambda p:Image.open(p).convert('RGBA')
s=L(W/'tmp/n816.png');a=np.asarray(s).astype(float);print(s.size)
sh=rb.strip_shade(a);S=Image.fromarray(sh.astype(np.uint8),'RGBA');S.save(W/'tmp/n816_shade.png')
b=np.asarray(S).astype(float);op=a[...,3]==255
print('opaque px changed',int((b[op]!=a[op]).any(-1).sum()),'of',int(op.sum()))
ch=(b!=a).any(-1);print('changed rows',np.where(ch.any(1))[0][[0,-1]],'last unit',(np.where(ch.any(1))[0][-1]+1)*400/1440)
old=L(B/'masters/backdrop.readingdesk.png');new=L(B/'work/ARC-UI-5925/candidate/backdrop.readingdesk.png')
O=L(W/'in/816.png');O2=O.resize((2406,1440),Image.LANCZOS)
v={'ORIGINAL (enlarged)':O2,'BEFORE: old desk, shade in the desk':Image.alpha_composite(old,s),'NEW DESK WITHOUT SHADE, sheet 816 without shade':Image.alpha_composite(new,s),'AFTER: new desk, shade in sheet 816':Image.alpha_composite(new,S)}
v['AFTER: new desk, shade in sheet 816'].convert('RGB').save(W/'tmp/n816_shade_desk.png')
out=a[...,3]==0
o=np.asarray(O.convert('RGB')).astype(float)
yy=((np.arange(400)+.5)*3.6).astype(int);xx=((np.arange(668)+.5)*3.6019).astype(int).clip(0,2405)
free=out[yy][:,xx]
for n,i in v.items():
  g=np.asarray(i.convert('RGB').resize((668,400),Image.BOX)).astype(float)@[.299,.587,.114]
  if n[0]=='O': g=o@[.299,.587,.114]
  print(n,[round(float(g[r:q][free[r:q]].mean()),1) if free[r:q].any() else None for r,q in((0,3),(3,7),(7,14),(14,17),(17,25),(25,40))])
f=ImageFont.truetype('/System/Library/Fonts/Helvetica.ttc',30)
pg=Image.new('RGB',(2440,1010+4*330),(24,24,24));d=ImageDraw.Draw(pg)
d.text((20,12),'ARC-UI-5793 sheet 816: the strip shade moves from the desk into the sheet. For the coordinator, no owner decision here.',font=f,fill='white')
y=60
for n,i in v.items():
  d.text((20,y),n+'  (top 80 units, 1:1)',font=f,fill='white');pg.paste(i.convert('RGB').crop((0,0,2406,288)),(17,y+38));y+=332
hw=(960,575)
for x,n in((17,'ORIGINAL (enlarged)'),(1000,'AFTER: new desk, shade in sheet 816')):
  d.text((x,y),n+'  (whole)',font=f,fill='white');pg.paste(v[n].convert('RGB').resize(hw,Image.LANCZOS),(x,y+38))
pg=pg.crop((0,0,2440,y+630));pg.save(W/'comp/19-816-shade.png',optimize=True);print(pg.size)
