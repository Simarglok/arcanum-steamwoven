import sys
from PIL import Image,ImageDraw,ImageFont
Image.MAX_IMAGE_PIXELS=None
W=sys.argv[1];F=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n);op=lambda p:Image.open(W+p).convert('RGB')
C=(('ORIGINAL (enlarged)',op('/in/626.png').resize((2406,1440),3)),('R3 NOW (leather)',op('/tmp/R3new.png')),('V1 fine wove paper  (recommended)',op('/tmp/V1.png')),('V2 rough rag paper',op('/tmp/V2.png')),('V3 laid paper, mould lines',op('/tmp/V3.png')))
REF=(('REAL MAP, printed 1814 (reference; much calmer)','na1814',(5216,1990)),('REAL MAP, printed 1802 (reference; much calmer)','africa1802',(6596,11652)))
def page(name,rows,z,w,h):
  im=Image.new('RGB',(3*(w+10)+10,56+len(rows)*2*(h+40)),'white');d=ImageDraw.Draw(im);d.text((10,12),f'DECIDE: which paper for map 626, V1, V2 or V3?   {name.split("-")[-1]}',fill=(150,0,0),font=F(26))
  for j,(l,x,y) in enumerate(rows):
    for i in range(6):
      X,Y=10+i%3*(w+10),56+(j*2+i//3)*(h+40)
      if i<5: t,c=C[i][0]+', '+l,C[i][1].crop((x,y,x+w//z,y+h//z))
      else: t,n,(a,b)=REF[j];c=Image.open(f'{W}/refs/img/{n}.jpg').convert('RGB').crop((a,b,a+w//z,b+h//z))
      d.text((X,Y+5),t,fill='black',font=F(21));im.paste(c.resize((w,h),3),(X,Y+32))
  im.save(f'{W}/comp/{name}.png',optimize=True);print(name,im.size)
page('21-626-paper-2x',(('land',900,740),('sea',1290,960)),2,760,440)
page('21-626-paper-1x',(('land',380,580),('sea',1150,850)),1,760,420)
im=Image.new('RGB',(2406,1500),'white');ImageDraw.Draw(im).text((10,14),'DECIDE: which paper for map 626, V1, V2 or V3?   the whole sheet, full size, V1',fill=(150,0,0),font=F(28));im.paste(C[2][1],(0,60));im.save(W+'/comp/21-626-paper-V1-whole.png',optimize=True)
