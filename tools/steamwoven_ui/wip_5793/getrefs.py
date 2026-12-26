import json,sys,time,urllib.request as R,pathlib
W=sys.argv[1];L=json.load(open(W+'/refs/list.json'));H={'User-Agent':'Mozilla/5.0 (generic research client)'}
want={'laid1746':'Antique Laid Paper','butten':'Bütten Briefpapier','doc1726':'Dokument Thüngen','fuger1815':'Füger-Elegante','laid496':'DSC00496','laid508':'DSC00508','letter1849':'Feb 07, 1849','africa1802':'Africa 1802, Aaron','ceylon1805':'Island of Ceylon','na1814':'Arrowsmith 1814','fresco':'House of Orpheus'}
for n,s in want.items():
    f=pathlib.Path(W+f'/refs/img/{n}.jpg')
    for t,v in L.items():
        if s in t and not f.exists():
            try: f.write_bytes(R.urlopen(R.Request(v[5],headers=H),timeout=50).read())
            except Exception as e: print(n,repr(e)[:80])
            time.sleep(1.5);break
    print(n,f.exists() and f.stat().st_size//1000)
