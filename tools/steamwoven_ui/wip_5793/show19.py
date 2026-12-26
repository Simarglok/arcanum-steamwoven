import sys,numpy as np
from PIL import Image,ImageDraw,ImageFont
from scipy import ndimage as ndi
W=sys.argv[1];F=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n);op=lambda p:Image.open(W+p).convert('RGB')
O=op('/in/626.png').resize((2406,1440),3);A=op('/tmp/R3.png');N=op('/tmp/R3new.png');L=np.array([.299,.587,.114]);g=ndi.gaussian_filter
d=(np.asarray(N,float)-np.asarray(op('/tmp/R0.png'),float))@L;c=d[1000:1140,1400:1540];c=c-c.mean();r=np.fft.ifft2(np.abs(np.fft.fft2(c))**2).real;r/=r[0,0];r=np.fft.fftshift(r);yy,xx=np.mgrid[-70:70,-70:70];print('highest repeat beyond 14 px',r[np.hypot(yy,xx)>14].max().round(3))
cells=(('ORIGINAL (enlarged)',O),('R3 AS IT WAS (soft round spots)',A),('R3 NEW (grain and short dents, same strength)',N))
def page(name,rows,z):
  w,h=800,560;im=Image.new('RGB',(3*(w+10)+10,56+len(rows)*(h+44)),'white');d=ImageDraw.Draw(im);d.text((10,12),f'DECIDE: map 626, is the new R3 paper right?   {name.split("-")[-1]}',fill=(150,0,0),font=F(26))
  for j,(l,x,y) in enumerate(rows):
    for i,(t,p) in enumerate(cells):
      X,Y=10+i*(w+10),56+j*(h+44);d.text((X,Y+6),f'{t}, {l}',fill='black',font=F(22));im.paste(p.crop((x,y,x+w//z,y+h//z)).resize((w,h),3),(X,Y+36))
  im.save(f'{W}/comp/{name}.png',optimize=True);print(name,im.size)
page('20-626-R3-2x',(('land',900,740),('sea',1300,960)),2)
page('20-626-R3-1x',(('land',380,560),('sea',1100,780)),1)
im=Image.new('RGB',(2406,1500),'white');ImageDraw.Draw(im).text((10,14),'DECIDE: map 626, is the new R3 paper right?   the whole sheet, full size, R3 NEW',fill=(150,0,0),font=F(28));im.paste(N,(0,60));im.save(W+'/comp/20-626-R3-whole.png',optimize=True)
