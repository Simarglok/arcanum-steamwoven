import sys
from PIL import Image,ImageDraw,ImageFont
W,art,old,new,out,title=sys.argv[1:7];pts=[tuple(int(v) for v in a.split(',')) for a in sys.argv[7:]]
F=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n);op=lambda p:Image.open(W+p).convert('RGB')
A=[('ORIGINAL (enlarged)',op(f'/in/{art}.png').resize((2406,1440),3)),('BEFORE',op(f'/tmp/{old}.png')),('NEW',op(f'/tmp/{new}.png'))];w=800;H=479;h=470
im=Image.new('RGB',(3*(w+10)+10,56+H+40+len(pts)*(h+36)),'white');d=ImageDraw.Draw(im);d.text((10,12),title,fill=(150,0,0),font=F(26))
for i,(t,a) in enumerate(A):
  X=10+i*(w+10);d.text((X,54),t,fill='black',font=F(22));im.paste(a.resize((w,H),Image.LANCZOS),(X,84))
  for j,(x,y) in enumerate(pts): Y=84+H+8+j*(h+36);d.text((X,Y),t+', close-up 1.5x',fill='black',font=F(20));im.paste(a.crop((x,y,x+533,y+313)).resize((w,h),3),(X,Y+26))
im.save(f'{W}/comp/{out}.png',optimize=True);print(im.size)
