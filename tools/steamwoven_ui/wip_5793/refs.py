import json,sys,time,urllib.parse as U,urllib.request as R
H={'User-Agent':'Mozilla/5.0 (generic research client)'}
def api(**k):
    time.sleep(2);k.update(action='query',format='json',prop='imageinfo',iiprop='url|size|extmetadata',iiextmetadatafilter='LicenseShortName')
    try: return json.load(R.urlopen(R.Request('https://commons.wikimedia.org/w/api.php?'+U.urlencode(k),headers=H),timeout=30))
    except Exception as e: print('ERR',repr(e)[:120]);return {}
out={}
def add(tag,d,mp):
    for p in d.get('query',{}).get('pages',{}).values():
        i=(p.get('imageinfo') or [None])[0]
        if i and i['width']*i['height']>mp*1e6 and i['size']<60e6 and p['title'][-4:].lower() in('.jpg','jpeg','.png'): out[p['title']]=(tag,i['width'],i['height'],i['size']//10**6,i.get('extmetadata',{}).get('LicenseShortName',{}).get('value'),i['url'])
for c in('Laid paper','Paper textures'): add('paper',api(generator='categorymembers',gcmtitle='Category:'+c,gcmtype='file',gcmlimit=100),6)
for s in('map 1815 engraving hand coloured','Arrowsmith map 1802','Cary map England 1805','David Rumsey map 1822 engraved'): add('map',api(generator='search',gsrsearch=s+' filetype:bitmap',gsrnamespace=6,gsrlimit=15),30)
for s in('fresco detail plaster surface','Pompeii fresco detail wall','lime plaster wall texture'): add('fresco',api(generator='search',gsrsearch=s+' filetype:bitmap',gsrnamespace=6,gsrlimit=12),8)
json.dump(out,open(sys.argv[1]+'/refs/list.json','w'),indent=0,ensure_ascii=False)
for t,v in out.items(): print(*v[:5],t[5:95])
