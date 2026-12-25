import sys; from PIL import Image,ImageDraw,ImageFont
W=sys.argv[1]; S=2406/668; f=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n); N=lambda k,s:Image.open(f'{W}/tmp/n{k}{s}_desk.png').convert('RGB')
for k,t,(x,y),(u,v) in (('763',"Salty's map",(188,22),(240,225)),('806','music box map',(272,62),(300,95))):
    O=Image.open(f'{W}/in/{k}.png').convert('RGB'); ims=[O.resize((2406,1441),2),N(k,''),N(k,'_S1'),N(k,'_S2')]; im=Image.new('RGB',(2440,1830),'white'); d=ImageDraw.Draw(im); d.text((10,10),f'DECIDE: strength of the paper relief on {t} ({k}): R2, S1 or S2?   (everything else on the sheets is the same)',fill='black',font=f(28))
    for i,(l,p) in enumerate(zip(('ORIGINAL','R2 (slight)','S1 (about 60 % of the original)','S2 (about 85 % of the original)'),ims)):
        X=10+i*608; d.text((X,50),l+'   1:1',fill='black',font=f(22)); a,b=int(x*S),int(y*S); im.paste(p.crop((a,b,a+600,b+440)),(X,80)); d.text((X,530),l+'   2x',fill='black',font=f(22)); a,b=int(u*S),int(v*S); im.paste(p.crop((a,b,a+300,b+220)).resize((600,440),2),(X,560))
    for i,(l,p) in enumerate((('ORIGINAL, the whole sheet',O),('S1, the whole sheet',ims[2]),('S2, the whole sheet',ims[3]))): d.text((10+i*811,1012),l,fill='black',font=f(22)); im.paste(p.resize((801,480),1),(10+i*811,1042))
    im=im.crop((0,0,2440,1532)); im.save(f'{W}/comp/18-relief-{k}.png')
