import sys;W=sys.argv[1];s=open(W+'/tmp/surface.py').read()
s=s[:s.index("if __name__")]
i=s.index("def sheet764");h,f=s[:i],s[i:]
f=f.replace("a=np.clip(g(ndi.binary_dilation(ink,iterations=1).astype(float),1.)*1.15,0,1)\n","""from scipy.signal import fftconvolve as FC
    OLD=ink.copy(); core=(g(q,.6)<.66)&ndi.binary_dilation(ink,iterations=1); best=np.zeros(q.shape); cf=core.astype(float)
    for i_ in range(24):
        an=np.pi*i_/24; y_,x_=np.mgrid[-17:18,-17:18].astype(float); u_=x_*np.cos(an)+y_*np.sin(an); v_=-x_*np.sin(an)+y_*np.cos(an); z_=np.clip(1.-np.abs(v_),0,1)*(np.abs(u_)<=16); best=np.maximum(best,FC(cf,z_/z_.sum(),'same'))
    D3=np.hypot(*np.mgrid[-2:3,-2:3])<2.1; lvl=g(ndi.map_coordinates(io,[vv-.5,uu-.5],order=3,mode='nearest'),.8); body_=ndi.binary_dilation(ndi.binary_opening(core,structure=D3),iterations=1); thorn=core&~body_&(best<.86)&(lvl>.60)
    old=np.clip(g(ndi.binary_dilation(OLD,iterations=1).astype(float),1.)*1.15,0,1); free=np.clip(1-1.4*g(ndi.binary_dilation(thorn,iterations=2).astype(float)*(~ndi.binary_dilation(body_,iterations=1)),.8),0,1); fine=g(q,.45); gap=sum((np.hypot(uu*S-a_,vv*S-b_)<11) for a_,b_ in ((1113,243),(1475,218),(1355,955)))>0; own_=np.clip((.60-lvl)/.14,0,1)*near; INK=np.maximum(np.clip((TH-fine)/.26,0,1)*old*free,own_*np.where(gap,1,np.clip((TH+.02-fine)/.2,0,1))); INK=INK*(1-g(((np.abs(uu*S-1691)<11)&(np.abs(vv*S-332)<11)).astype(float),1)); INK=INK*(1-g(((uu>180)&(uu<200)&(vv>278)&(vv<298)).astype(float),1)); a=INK.copy()
""")
j=f.index("print('folds'");k=f.index("e=np.clip((cover-.9)*10,0,1); rim=")
f=f[:j]+"""import ragpaper as RP
    from scipy.signal import fftconvolve
    drawn=ndi.binary_dilation(a>.04,iterations=7)|(ndi.distance_transform_edt(cover>.5)<9); wt=(~drawn).astype(float); lum=g(new@L,.8)
    rat=lambda sg:np.where(drawn,0,lum/np.maximum(g(lum*wt,sg)/(g(wt,sg)+1e-3),8)-1)
    c=rat(7.)+.35*rat(16.); fill_,ww=c.copy(),wt.copy()
    for dy,dx in((23,9),(-23,-9),(11,-31),(-13,33),(41,17),(-41,-17),(61,-40),(-61,40)):
        t_=(ww<.5)&(np.roll(ww,(dy,dx),(0,1))>.5); fill_[t_]=np.roll(c,(dy,dx),(0,1))[t_]; ww[t_]=1
    c=fill_
    def line(an,n=31):
        r=n//2; y,x=np.mgrid[-r:r+1,-r:r+1].astype(float); u=x*np.cos(an)+y*np.sin(an); v=-x*np.sin(an)+y*np.cos(an); z=np.clip(1.05-np.abs(v),0,1)*np.exp(-(u/(n/4.5))**2); return fftconvolve(c,z/z.sum(),'same')
    R=np.stack([line(np.pi*i_/18).astype('f4') for i_ in range(18)]); b_=np.abs(R).argmax(0)[None]; R=np.take_along_axis(R,b_,0)[0]; R=R*np.where((b_[0]>=10)&(b_[0]<=14),.55,1)       # the slanting hairs of the enlargement stay weak
    th=1.1*R.std(); R=np.sign(R)*np.maximum(np.abs(R)-th,0); R=R/R.std(); cr=np.where(R>0,.13*np.tanh(R*CR/.13),.24*np.tanh(R*CR/.24)); print('creases',cr.std().round(4),'folds',round(d,4),round(t,4))
    dirty=ndi.binary_dilation((g(q,.8)<.80)&ndi.binary_dilation(OLD,iterations=9)|(INK>.03),iterations=4); wc=((~dirty)&(cover>.95)).astype(float); den=lambda sg:g(wc,sg)+1e-4*g(wc,30)+1e-9
    under=np.dstack([(g(T[...,i_]*wc,5)+.05*g(T[...,i_]*wc,12)+1e-4*g(T[...,i_]*wc,30))/(g(wc,5)+.05*g(wc,12)+1e-4*g(wc,30)+1e-9) for i_ in range(3)]); md=g(dirty.astype(float),1.5)[...,None]; T=T*(1-md)+under*md
    fl=RP.flecks(uu.shape,764); paper=T*(1+cr)[...,None]*(1+.046*RP.paper(uu.shape,seed=764,**RP.KINDS['V1']))[...,None]*(1-fl[...,None]*np.array([.75,.9,1.]))
    """+f[k:]
f=f.replace("out=paper*(1-a)+new*a;","ink_=np.array([27.,22.,20.])*(1+.10*nz(2.2))[...,None]; ar=np.maximum(keep,tear); al=INK[...,None]*.96; out=paper*(1-ar)+new*ar; out=out*(1-al)+ink_*al;")
h=h.replace("import ","import ",1)+"\nCR=.045\nLEN=9.\nTH=.60\n"
open(W+'/tmp/surf764.py','w').write(h+f+"""
if __name__=='__main__':
    import sys,time; W=sys.argv[1]; TH=float(sys.argv[2]) if len(sys.argv)>2 else TH; vv,uu=(np.mgrid[0:1440,0:2406]+.5)/S; z=np.load(W+'/tmp/pre764.npz'); new,cover=z['new'].astype(float),z['cover'].astype(float); o=np.asarray(Image.open(W+'/in/764.png').convert('RGB'),float)
    n=sheet764(new,o,down(cover)>.5,cover,uu,vv).clip(0,255); old=np.asarray(Image.open(W+'/tmp/n764.png'),float); A=old[...,3:]; c=cover[...,None]; q=n*(c/np.maximum(A/255,1e-6))
    sh=Image.fromarray(np.dstack([q,A]).clip(0,255).astype('uint8'),'RGBA'); sh.save(W+'/tmp/q764.png'); Image.alpha_composite(Image.open(W+'/../../masters/backdrop.readingdesk.png').convert('RGBA'),sh).convert('RGB').save(W+'/tmp/q764_desk.png')
""")
