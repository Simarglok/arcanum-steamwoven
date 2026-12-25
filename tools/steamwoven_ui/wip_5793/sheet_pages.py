import sys; from PIL import Image,ImageDraw,ImageFont; from pathlib import Path; from concurrent.futures import ThreadPoolExecutor
W,HD=sys.argv[1:3]; S=2406/668; f=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n)
NAME={'626':'world-map/panels/tarantmap','566':'world-map/panels/tarantsewer','763':'world-map/panels/saltysmap','764':'world-map/panels/tollosmap','788':'world-map/panels/tullamural','806':'world-map/panels/musicboxmap','816':'character-sheet/panels/bloodstone','829':'world-map/panels/vorman'}
T={'626':('world map with Tarant',((180,215),(480,150),(470,20))),'566':('plan of the Tarant sewers',((60,20),(420,300))),'763':("Salty's map",((88,10),(275,280),(425,40))),'764':("Tollo's map",((230,100),(300,230))),'788':('Tulla mural',((280,150),(20,0))),'803':("Mazzerin's Mystery",((50,185),(360,290))),'806':('music box map',((450,10),(470,130),(195,95))),'816':('blood stone',((185,240),(330,20))),'829':('portrait of Vorman',((300,20),(280,160)))}
def one(k):
    t,R=T[k]; O=Image.open(f'{W}/in/{k}.png').convert('RGB'); K=Image.open(f'{HD}/{NAME[k]}-f000.png').convert('RGB') if k in NAME else None; N=Image.open(f'{W}/tmp/n{k}_desk.png').convert('RGB')
    im=Image.new('RGB',(2420,2400),'white'); d=ImageDraw.Draw(im); d.text((10,10),f'DECIDE: is the {t} ({k}) good to use?'+('   (strength of the paper relief R2 / R3 is a separate question; here R2)' if k in('626','763','806') else ''),fill='black',font=f(28))
    for i,(l,p) in enumerate((('ORIGINAL (enlarged)',O),('NEW',N))): d.text((10+i*1210,50),l,fill='black',font=f(22)); im.paste(p.resize((1200,718),3),(i*1210,80))
    y=808
    for x,Y in R:
        d.text((10,y),'close-up:  ORIGINAL | OLD HD PACK | NEW' if K else 'close-up:  ORIGINAL | NEW',fill='black',font=f(22)); y+=30
        for i,(p,q) in enumerate(((O,1),(K,4),(N,S))):
            if p and K: im.paste(p.resize((800,475),3,box=(x*q,Y*q,(x+160)*q,(Y+95)*q)),(i*810,y))
            elif p: im.paste(p.resize((1205,715),3,box=(x*q,Y*q,(x+160)*q,(Y+95)*q)),(min(i,1)*1213,y))
        y+=483 if K else 723
    im=im.crop((0,0,2420,y)); im.save(f'{W}/comp/17-{k}.png')
list(ThreadPoolExecutor(4).map(one,('763','764','788','803','806','816')))
for k,t,(x,y),(u,v) in (('763',"Salty's map",(180,20),(250,215)),('806','music box map',(270,60),(300,95))):
    ims=[Image.open(f'{W}/in/{k}.png').convert('RGB').resize((2406,1441),2),*[Image.open(f'{W}/tmp/{r}_n{k}_desk.png').convert('RGB') for r in('R2','R3')]]; im=Image.new('RGB',(2420,1130),'white'); d=ImageDraw.Draw(im); d.text((10,10),f'DECIDE: strength of the paper relief on {t} ({k}): R2 or R3?   (the difference is slight; everything else is the same)',fill='black',font=f(28))
    for i,(l,p) in enumerate(zip(('ORIGINAL','R2','R3 (stronger)'),ims)):
        d.text((10+i*810,50),f'{l}   1:1 at 2560 wide',fill='black',font=f(22)); a,b=int(x*S),int(y*S); im.paste(p.crop((a,b,a+800,b+500)),(i*810,80)); d.text((10+i*810,590),f'{l}   2x',fill='black',font=f(22)); a,b=int(u*S),int(v*S); im.paste(p.crop((a,b,a+400,b+250)).resize((800,500),2),(i*810,620))
    im.save(f'{W}/comp/17-relief-{k}.png')
