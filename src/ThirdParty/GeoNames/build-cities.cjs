// Run with Node.js, passing a directory containing the unpacked GeoNames
// CN.txt and cities1000.txt. No build-time downloads are needed by RELAY.
'use strict';
const fs = require('fs'), path = require('path');
const dir=process.argv[2];
const points=[], cells=new Map(), names=new Map(), labels=[];
let bytes=0;
function add(lat,lon,name){
    if(!(Math.abs(lat)<=90 && Math.abs(lon)<=180) || !name || !name.trim())return;
    const text=name.trim().normalize('NFC');
    if(!names.has(text)){
        const label=Buffer.from(text);
        if(label.length>255)throw Error('Label too long');
        names.set(text,bytes);
        labels.push(Buffer.from([label.length]),label);
        bytes+=1+label.length;
    }
    points.push([Math.round(lat*100),Math.round(lon*100),names.get(text)]);
}
// In China township and village records are used only as sample points for
// the enclosing city. Don't label the weather with a village or a street.
const cn=fs.readFileSync(path.join(dir,'CN.txt'),'utf8').split('\n');
const cities=new Map();
const corrections={'5308':'普洱市','4206':'襄阳市','5402':'日喀则市','5405':'山南市','5404':'林芝市','5205':'毕节市','5206':'铜仁市','4302':'株洲市','1525':'锡林郭勒盟','6325':'海南州'};
for(const line of cn){
    if(!line.includes('\tADM2\tCN\t'))continue;
    const f=line.split('\t'), code=f[11];
    const variants=f[3].split(',').filter(x=>/^[\u3400-\u9fff]+$/.test(x));
    const label=corrections[code] || variants.find(n=>n.endsWith('市')) || variants[0];
    if(label&&code)cities.set(code,label);
}
if(cities.size<330)throw Error('Incomplete city labels');
for(const line of cn){
    if(!line.includes('\tP\t'))continue;
    const f=line.split('\t'), city=cities.get(f[11]);
    if(!city || !/^(PPL|PPLA[2-5]?|PPLC|PPLX)$/.test(f[7]))continue;
    // Keep one populated point per city per ~5 km cell, prioritizing
    // administrative centres, then points closest to the cell centre.
    const x=+f[4],y=+f[5],i=Math.round(x*20),j=Math.round(y*20);
    const k=f[11]+'.'+i+'.'+j;
    const score=(f[7].startsWith('PPLA')||f[7]==='PPLC'?0:1)+(i-20*x)**2+(j-20*y)**2;
    if(!cells.has(k)||cells.get(k).score>score)cells.set(k,{x,y,city,score});
}
for(const {x,y,city} of cells.values())add(x,y,city);
for(const line of fs.readFileSync(path.join(dir,'cities1000.txt'),'utf8').split('\n')){
    if(!line)continue;
    const f=line.split('\t'), country=f[8];
    if(country==='CN'||f[7]==='PPLX')continue;
    let name=f[1];
    // Paris arrondissements are listed as separate populated places.
    if(country==='FR' && f[11]==='75')name='Paris';
    if(country==='HK')name='香港';
    if(country==='MO')name='澳门';
    if(country==='TW'){
        const han=f[3].split(',').filter(x=>/^[\u3400-\u9fff]+$/.test(x));
        name=han.find(x=>x.endsWith('市'))||han[0]||name;
    }
    add(+f[4],+f[5],name);
}
points.sort((a,b)=>a[0]-b[0]||a[1]-b[1]||a[2]-b[2]);
const header=Buffer.alloc(8+points.length*8);
header.write('RLY1');header.writeUInt32LE(points.length,4);
points.forEach(([lat,lon,off],i)=>{
    const base=8+8*i;
    header.writeInt16LE(lat,base);header.writeInt16LE(lon,base+2);header.writeUInt32LE(header.length+off,base+4);
});
const data=Buffer.concat([header,...labels]);
fs.writeFileSync(path.join(__dirname,'cities.bin'),data);
console.log(points.length+' sites, '+names.size+' labels, '+data.length+' bytes');
