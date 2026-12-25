import sys; import numpy as np; from PIL import Image,ImageDraw,ImageFont
W=sys.argv[1]; S=2406/668; F=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n); r=np.load(W+'/tmp/reached.npy'); op=lambda p:Image.open(W+p).convert('RGB')
O=op('/in/626.png'); B=op('/tmp/shownB_desk.png'); AR=W+'/../../archive/ARC-UI-5793/composite/9-paper-sample-'; A1=Image.open(AR+'1x.png').convert('RGB'); A2=Image.open(AR+'2x.png').convert('RGB'); R=[op(f'/tmp/R{i}.png') for i in(1,2,3)]
t=lambda n,v:f'{n}   (relief {v[0]:.1f} / {v[1]:.1f}, finest grain {v[2]:.1f})'
cells=[('1  ORIGINAL   (6.2 / 4.7)',O,1),(t('4  CHOSEN SAMPLE B',(3.8,3.1,5.4)),B,S)]+[(t(f'R{i+1}  '+n,(r[i][1],r[i][2],r[i][0])),R[i],S) for i,n in enumerate(('light','middle','strong'))]
def page(name,title,b,z):
    x,y,w,h=b; cw,ch=round(w*z),round(h*z); im=Image.new('RGB',(3*(cw+10)+10,2*(ch+36)+50),'white'); d=ImageDraw.Draw(im); d.text((10,10),title,fill=(150,0,0),font=F(24)); at=[(0,0),(1,0),(0,1),(1,1),(2,1)]
    for (l,p,k),(i,j) in zip(cells,at):
        X,Y=10+i*(cw+10),48+j*(ch+36); d.text((X,Y+5),l,fill='black',font=F(20)); q=(x/S,y/S,(x+w)/S,(y+h)/S); c=p.resize((cw,ch),Image.BICUBIC,box=tuple(v*k for v in q))
        if p is B and 'sea' in name: ox,oy=x-972,y-864; c=A1.crop((740+ox,588+oy,740+ox+cw,588+oy+ch)) if z==1 else A2.crop((1461+2*ox,1057+2*oy,1461+2*ox+cw,1057+2*oy+ch))      # straight out of the page the owner saw
        im.paste(c,(X,Y+32))
    d.multiline_text((10+2*(cw+10),90),'Paper of R1-R3: the chosen sample B itself\n+ a light relief of the original.\n\nThe two numbers: contrast of the\ndents and bumps on the same\npiece of plain sea,\n1.2-4 px / 4-12 px.',fill='black',font=F(22),spacing=8)
    im.save(f'{W}/comp/15-{name}.png'); print(name,im.size)
sea=(972,864,720,467); land=tuple(int(v) for v in sys.argv[2].split(','))
q='DECIDE: which relief for the paper of map 626, R1, R2 or R3?   '
page('relief-sea-1x',q+'sea, 1:1',sea,1); page('relief-land-1x',q+'land, 1:1',land,1); page('relief-sea-2x',q+'sea, 2x',(1290,1000,400,331),2); page('relief-land-2x',q+'land, 2x',(land[0]+160,land[1]+70,400,331),2)

from scipy import ndimage as ndi
rel=[np.load(W+f'/tmp/rel{k}.npy') for k in('O','R1','R2','R3')]; im=Image.new('RGB',(4*490+10,540),'white'); d=ImageDraw.Draw(im); d.text((10,10),'The relief alone (1.2-12 px band) on the same plain sea (nothing drawn there), 5x, each brought to the same contrast',fill=(150,0,0),font=F(24))
for i,(a,l) in enumerate(zip(rel,('ORIGINAL','R1 minus base','R2 minus base','R3 minus base'))):
    c=a[1010:1083,1416:1504]; c=c/c.std(); d.text((10+i*490,45),l,fill='black',font=F(20)); im.paste(Image.fromarray((128+42*c).clip(0,255).astype('uint8')).resize((480,400),Image.BICUBIC).convert('RGB'),(10+i*490,75))
im.crop((0,0,im.width,490)).save(W+'/comp/15-relief-alone.png')
