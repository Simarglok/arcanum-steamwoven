"""566: the word TARANT drawn by outline at the places and weights of the original's letters (tenths of a unit from 438, 310)"""
import numpy as np
from PIL import Image,ImageDraw
def strokes():
    out=[]; P=lambda *a: out.append((1,a))
    def foot(a,b,s0,s1,y=328): P((a,y),(b,y),(b,y-5),(s1+10,y-9),(s1,y-22),(s0,y-22),(s0-10,y-9),(a,y-5))
    def T(x,s0,s1,e,f0,f1):
        P((x,130),(e,130),(e+2,178),(e-3,178),(e-10,152),(e-24,143),(s1+8,142),(s1,154),(s0,154),(s0-8,142),(x+24,143),(x+11,152),(x+3,180),(x-2,180)); P((s0,140),(s1,140),(s1,322),(s0,322)); foot(f0,f1,s0,s1)
    def A(d):
        P((332+d,124),(338+d,124),(412+d,318),(383+d,318),(325+d,160),(262+d,318),(251+d,318)); P((287+d,250),(368+d,250),(371+d,259),(283+d,259)); foot(228+d,282+d,252+d,261+d); foot(358+d,434+d,385+d,411+d)
    T(84,152,178,242,121,206); A(0); A(415)
    P((452,130),(545,130),(478,140),(478,142),(462,136),(452,135)); P((477,132),(502,132),(502,322),(477,322)); foot(450,530,477,502)
    t=np.linspace(-np.pi/2,np.pi/2,40); P((500,130),*[(545+56*np.cos(a),184+54*np.sin(a)) for a in t],(500,238)); out.append((0,((502,140),*[(540+35*np.cos(a),184.5+44.5*np.sin(a)) for a in t],(502,229))))
    P((522,232),(552,232),(612,309),(628,320),(650,324),(650,328),(606,328),(594,322))
    P((857,130),(917,130),(1040,290),(1040,331),(1034,331),(897,155),(886,141),(870,136),(857,135)); P((893,146),(903,158),(903,322),(893,322)); foot(864,931,893,903)
    P((1036,136),(1046,136),(1046,331),(1036,331)); P((1004,130),(1068,130),(1068,135),(1052,139),(1046,150),(1036,150),(1030,139),(1004,135)); T(1086,1153,1180,1247,1119,1211); return out
def letters(shape=(1440,2406),S=2406/668,k=4):
    x0,y0,w,h=1560,1100,560,220; im=Image.new('L',(w*k,h*k)); d=ImageDraw.Draw(im)
    for v,p in strokes(): d.polygon([(((438+x/10)*S-x0)*k,((310+y/10)*S-y0)*k) for x,y in p],fill=255*v)
    a=np.zeros(shape); a[y0:y0+h,x0:x0+w]=np.asarray(im.resize((w,h),Image.BOX),float)/255; return a
if __name__=='__main__':
    import sys; W=sys.argv[1]; a=letters(); o=Image.open(W+'/in/566.png').convert('RGB').resize((2406,1440),3); m=np.asarray(o,float).copy(); m=m*(1-.6*a[...,None])+np.array((255,0,0))*.6*a[...,None]; b=(1570,1140,2070,1260)
    im=Image.new('RGB',(1500,1090)); im.paste(o.crop(b).resize((1500,360),3),(0,0)); im.paste(Image.fromarray(m.astype('uint8')).crop(b).resize((1500,360),3),(0,365)); im.paste(Image.fromarray((255-a*255).astype('uint8')).crop(b).resize((1500,360),3),(0,730)); im.save(W+'/tmp/let2.png')
