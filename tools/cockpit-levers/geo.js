// v08_geo.bytes as arrays, eye frame
const fs=require('fs');
exports.load=(want)=>{const b=fs.readFileSync('D:/Claude Code/sandboxes/carsbox/Assets/PSXRacing/CockpitSrc/v08_geo.bytes');let o=12;const n=b.readInt32LE(8);const eye=[-0.405,0.94,-0.3];
const str=()=>{const l=b[o++];const s=b.toString('latin1',o,o+l);o+=l;return s};const f=()=>{const v=b.readFloatLE(o);o+=4;return v};const out=[];
for(let p=0;p<n;p++){const name=str();const nv=b.readInt32LE(o),ns=b.readInt32LE(o+4);o+=8;const mn=[f(),f(),f()],sp=[f(),f(),f()],un=[f(),f()],us=[f(),f()];const P=[],N=[],U=[],C=[];
for(let i=0;i<nv;i++){const v=[];for(let k=0;k<3;k++){v.push(mn[k]+b.readUInt16LE(o)/65535*sp[k]-eye[k]);o+=2}P.push(v)}
for(let i=0;i<nv;i++){N.push([b.readInt8(o)/127,b.readInt8(o+1)/127,b.readInt8(o+2)/127]);o+=3}
for(let i=0;i<nv;i++){U.push([un[0]+b.readUInt16LE(o)/65535*us[0],un[1]+b.readUInt16LE(o+2)/65535*us[1]]);o+=4}
for(let i=0;i<nv;i++){C.push([b[o],b[o+1],b[o+2],b[o+3]]);o+=4}
const S=[];for(let s=0;s<ns;s++){const m=str();const ni=b.readInt32LE(o);o+=4;const big=nv>65535,id=[];for(let i=0;i<ni;i++){id.push(big?b.readUInt32LE(o):b.readUInt16LE(o));o+=big?4:2}S.push({m,id})}
out.push({name,P,N,U,C,S})}return want?out.find(q=>q.name==want):out};
// pieces: triangles joined by positions (weld)
exports.pieces=(q,weld=1e4)=>{const nv=q.P.length,par=[...Array(nv).keys()];const find=x=>{while(par[x]!=x){par[x]=par[par[x]];x=par[x]}return x};const key=new Map();
if(weld)q.P.forEach((v,i)=>{const k=v.map(x=>Math.round(x*weld)).join();if(key.has(k))par[find(i)]=find(key.get(k));else key.set(k,i)});
q.S.forEach(s=>{for(let i=0;i<s.id.length;i+=3){par[find(s.id[i])]=find(s.id[i+1]);par[find(s.id[i+1])]=find(s.id[i+2])}});
const g=new Map();q.P.forEach((v,i)=>{const r=find(i);if(!g.has(r))g.set(r,{v:[],t:{},tri:[]});g.get(r).v.push(i)});
q.S.forEach((s,si)=>{for(let i=0;i<s.id.length;i+=3){const c=g.get(find(s.id[i]));c.t[s.m]=(c.t[s.m]||0)+1;c.tri.push([si,i])}});
return [...g.values()].map(c=>{c.lo=[0,1,2].map(k=>Math.min(...c.v.map(i=>q.P[i][k])));c.hi=[0,1,2].map(k=>Math.max(...c.v.map(i=>q.P[i][k])));c.col=q.C[c.v[0]];return c})};
