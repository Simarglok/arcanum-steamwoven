// node fight_marks.js SRC OUT: the table as JSON, one line for a style. SRC is scenes/fight/marks.js of the prototype; the colours it names stand in library/colours.js beside it.
const fs=require('fs'),path=require('path'),src=path.resolve(process.argv[2]);global.window={};global.PadPrototype={};
require(path.join(path.dirname(src),'../../library/colours.js'));require(src);
const t=window.FIGHT_MARKS,one=v=>JSON.stringify(v);
const out=(v,d)=>{const flat=one(v);if(typeof v!=='object'||v===null||Array.isArray(v)&&flat.length<400||flat.length<160||d>2)return flat;
 const p='  '.repeat(d+1),q='  '.repeat(d);return Array.isArray(v)?'[\n'+v.map(x=>p+out(x,d+1)).join(',\n')+'\n'+q+']':'{\n'+Object.entries(v).map(([k,x])=>p+one(k)+': '+out(x,d+1)).join(',\n')+'\n'+q+'}';};
fs.writeFileSync(process.argv[3],out(t,0)+'\n');
