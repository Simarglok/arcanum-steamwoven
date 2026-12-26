import json,sys,time,urllib.parse as U,urllib.request as R
W=sys.argv[1];H={'User-Agent':'Mozilla/5.0 (generic research client)'};got=[]
def get(u): time.sleep(3);return R.urlopen(R.Request(u,headers=H),timeout=40).read()
Q=[('fresco','fresco detail'),('plaster','plaster texture'),('sandstone','sandstone texture'),('limestone','limestone texture'),('relief','meander stone relief')]
for tag,s in Q:
    try:
        d=json.loads(get('https://commons.wikimedia.org/w/api.php?'+U.urlencode(dict(action='query',format='json',generator='search',gsrsearch=s+' filetype:bitmap',gsrnamespace=6,gsrlimit=8,prop='imageinfo',iiprop='url|size|extmetadata',iiextmetadatafilter='LicenseShortName',iiurlwidth=1600))))
        c=[(p['title'],p['imageinfo'][0]) for p in d['query']['pages'].values() if p['imageinfo'][0]['width']>1800][:3]
        for n,(t,i) in enumerate(c):
            f=f'{W}/refs/img2/{tag}{n}.jpg'
            try: open(f,'wb').write(get(i.get('thumburl') or i['url']));got.append((f,t,i.get('extmetadata',{}).get('LicenseShortName',{}).get('value')));print(tag,n,t[5:90],got[-1][2])
            except Exception as e: print(tag,n,repr(e)[:70])
    except Exception as e: print(tag,repr(e)[:100])
json.dump(got,open(W+'/refs/img2/list.json','w'),ensure_ascii=False,indent=0)
