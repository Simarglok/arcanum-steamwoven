import sys; from PIL import Image,ImageDraw,ImageFont; from pathlib import Path; from concurrent.futures import ThreadPoolExecutor
W,HD=sys.argv[1:3]; S=2406/668; f=lambda n:ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',n)
NAME={'626':'world-map/panels/tarantmap','566':'world-map/panels/tarantsewer','763':'world-map/panels/saltysmap','764':'world-map/panels/tollosmap','788':'world-map/panels/tullamural','806':'world-map/panels/musicboxmap','816':'character-sheet/panels/bloodstone','829':'world-map/panels/vorman'}
T={'626':('world map with Tarant',((180,215),(480,150))),'566':('plan of the Tarant sewers',((60,20),(420,300))),'763':("Salty's map",((88,10),(250,270))),'764':("Tollo's map",((230,100),(300,230))),'788':('Tulla mural',((280,150),(20,0))),'803':("Mazzerin's Mystery",((390,20),(60,190))),'806':('music box map',((450,10),(470,130))),'816':('blood stone',((250,30),(170,230))),'829':('portrait of Vorman',((300,20),(280,160)))}
def one(k):
    t,R=T[k]; O=Image.open(f'{W}/in/{k}.png').convert('RGB'); K=Image.open(f'{HD}/{NAME[k]}-f000.png').convert('RGB') if k in NAME else None; N=Image.open(f'{W}/tmp/n{k}_desk.png').convert('RGB')
    im=Image.new('RGB',(2420,1880),'white'); d=ImageDraw.Draw(im); d.text((10,10),f'DECIDE: is the {t} ({k}) good to use?',fill='black',font=f(28))
    for i,(l,p) in enumerate((('ORIGINAL (enlarged)',O),('NEW',N))): d.text((10+i*1210,50),l,fill='black',font=f(22)); im.paste(p.resize((1200,718),3),(i*1210,80))
    y=808
    for x,Y in R:
        d.text((10,y),'close-up:  ORIGINAL | OLD HD PACK | NEW' if K else 'close-up:  ORIGINAL | (no old HD picture) | NEW',fill='black',font=f(22)); y+=30
        for i,(p,q) in enumerate(((O,1),(K,4),(N,S))):
            if p: im.paste(p.resize((800,475),3,box=(x*q,Y*q,(x+160)*q,(Y+95)*q)),(i*810,y))
        y+=483
    im=im.crop((0,0,2420,y)); im.save(f'{W}/comp/16-{k}.png')
list(ThreadPoolExecutor(4).map(one,T))
