// prototype: cut, weights, poses, and a picture from the driver's eye
const fs=require('fs');const G=require('./geo.js');const q=G.load('cabin');const pcs=G.pieces(q,0);
const inBox=(c,lo,hi)=>[0,1,2].every(k=>c.lo[k]>=lo[k]&&c.hi[k]<=hi[k]);
const mat=c=>Object.keys(c.t)[0];
const K=pcs.filter(c=>inBox(c,[0.315,-0.612,0.455],[0.475,-0.495,0.655])&&(mat(c)=='leather'||c.hi[0]-c.lo[0]<0.1));
const L=pcs.filter(c=>inBox(c,[0.250,-0.70,0.345],[0.311,-0.55,0.675])&&(mat(c)=='leather'||c.lo[2]>0.48));
const W=new Float64Array(q.P.length).fill(-1),GR=new Int8Array(q.P.length).fill(-1);
const weigh=(c,g)=>{c.v.forEach(i=>{W[i]=1;GR[i]=g});if(mat(c)!='leather')return;const E=new Map(),N=new Map();c.tri.forEach(([s,i])=>{const t=[0,1,2].map(k=>q.S[s].id[i+k]);for(let k=0;k<3;k++){const a=t[k],b=t[(k+1)%3],e=a<b?a+'_'+b:b+'_'+a;E.set(e,(E.get(e)||0)+1);(N.get(a)||N.set(a,new Set).get(a)).add(b);(N.get(b)||N.set(b,new Set).get(b)).add(a)}});
 const B=new Map();for(const [e,n] of E)if(n==1){const [a,b]=e.split('_').map(Number);(B.get(a)||B.set(a,[]).get(a)).push(b);(B.get(b)||B.set(b,[]).get(b)).push(a)}
 const seen=new Set(),loops=[];for(const s of B.keys()){if(seen.has(s))continue;const st=[s],l=[];while(st.length){const x=st.pop();if(seen.has(x))continue;seen.add(x);l.push(x);B.get(x).forEach(y=>st.push(y))}loops.push(l)}
 loops.sort((a,b)=>b.length-a.length);if(loops.length<2||c.hi[1]-c.lo[1]<0.02&&0)return;const wide=Math.max(...loops[0].map(i=>q.P[i][0]))-Math.min(...loops[0].map(i=>q.P[i][0]));if(wide<0.04)return;
 const fix=new Map();loops[0].forEach(i=>fix.set(i,0));loops.slice(1).forEach(l=>l.forEach(i=>fix.set(i,1)));const top=loops.slice(1).flat();c.v.forEach(i=>{if(!fix.has(i)&&top.some(j=>Math.hypot(...q.P[i].map((x,k)=>x-q.P[j][k]))<0.012))fix.set(i,1)});c.v.forEach(i=>W[i]=fix.has(i)?fix.get(i):0.5);
 for(let it=0;it<400;it++)for(const i of c.v)if(!fix.has(i)){let s=0,n=0;for(const j of N.get(i)){const d=1/Math.max(1e-4,Math.hypot(...q.P[i].map((x,k)=>x-q.P[j][k])));s+=W[j]*d;n+=d}W[i]=s/n}

 console.log('soft',c.v.length,'loops',loops.map(l=>l.length).join());};
K.forEach(c=>weigh(c,0));L.forEach(c=>weigh(c,1));
console.log('knob tris',K.reduce((s,c)=>s+c.tri.length,0),'lever tris',L.reduce((s,c)=>s+c.tri.length,0));
const rot=(v,ax,a)=>{const l=Math.hypot(...ax),x=ax.map(t=>t/l),c=Math.cos(a),s=Math.sin(a),d=v[0]*x[0]+v[1]*x[1]+v[2]*x[2],cr=[x[1]*v[2]-x[2]*v[1],x[2]*v[0]-x[0]*v[2],x[0]*v[1]-x[1]*v[0]];return v.map((t,i)=>t*c+cr[i]*s+x[i]*d*(1-c))};
const PK=[0.3985,-0.680,0.557],KN=[0.398,-0.535,0.611],PL=[0.280,-0.643,0.385];const R=Math.hypot(...KN.map((x,i)=>x-PK[i]));
exports.q=q;exports.W=W;exports.GR=GR;exports.PK=PK;exports.PL=PL;exports.rot=rot;
// knob moved by dx (right), dz (ahead) along its arc: one turn
exports.knobTurn=(dx,dz)=>({ax:[dz,0,-dx],a:Math.hypot(dx,dz)/R});
exports.pose=(dx,dz,deg)=>{const t=exports.knobTurn(dx,dz),a=-deg*Math.PI/180;return q.P.map((p,i)=>{if(GR[i]<0)return p;const P=GR[i]?PL:PK,w=W[i];if(!w)return p;const v=p.map((x,k)=>x-P[k]);const r=GR[i]?rot(v,[1,0,0],a*w):t.a?rot(v,t.ax,t.a*w):v;return r.map((x,k)=>x+P[k])})};
const norm=v=>{const l=Math.hypot(...v)||1;return v.map(x=>x/l)},sub=(a,b)=>a.map((x,i)=>x-b[i]),cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]],dot=(a,b)=>a.reduce((s,x,i)=>s+x*b[i],0);
exports.draw=(P,from,to,fov,w,h,extra)=>{const f=norm(sub(to,from)),r=norm(cross([0,1,0],f)),u=cross(f,r),F=h/2/Math.tan(fov*Math.PI/360);const Z=new Float32Array(w*h).fill(1e9),I=Buffer.alloc(w*h*3,40);const colr={solid:null,trim:[90,90,100],abs:[60,70,75],vinyl:[75,70,70],leather:[150,110,80],headliner:[80,80,80],hand:[215,165,130]};
 const tri=(A,B,C,col)=>{const V=[A,B,C].map(p=>{const d=sub(p,from);return [dot(d,r),dot(d,u),dot(d,f)]});if(V.some(v=>v[2]<0.05))return;const n=norm(cross(sub(B,A),sub(C,A)));const ctr=sub(A,from);if(dot(n,ctr)>0&&col!=colr.hand)return;const sh=0.35+0.65*Math.abs(dot(n,norm([0.3,0.8,-0.5])));const S=V.map(v=>[w/2+v[0]/v[2]*F,h/2-v[1]/v[2]*F,v[2]]);const x0=Math.max(0,Math.floor(Math.min(...S.map(s=>s[0])))),x1=Math.min(w-1,Math.ceil(Math.max(...S.map(s=>s[0])))),y0=Math.max(0,Math.floor(Math.min(...S.map(s=>s[1])))),y1=Math.min(h-1,Math.ceil(Math.max(...S.map(s=>s[1]))));const D=(S[1][1]-S[2][1])*(S[0][0]-S[2][0])+(S[2][0]-S[1][0])*(S[0][1]-S[2][1]);if(Math.abs(D)<1e-9)return;
  for(let y=y0;y<=y1;y++)for(let x=x0;x<=x1;x++){const a=((S[1][1]-S[2][1])*(x-S[2][0])+(S[2][0]-S[1][0])*(y-S[2][1]))/D,b=((S[2][1]-S[0][1])*(x-S[2][0])+(S[0][0]-S[2][0])*(y-S[2][1]))/D,c=1-a-b;if(a<0||b<0||c<0)continue;const z=1/(a/S[0][2]+b/S[1][2]+c/S[2][2]);const k=y*w+x;if(z<Z[k]){Z[k]=z;for(let e=0;e<3;e++)I[k*3+e]=Math.min(255,col[e]*sh)}}};
 q.S.forEach(s=>{for(let i=0;i<s.id.length;i+=3){const a=s.id[i],b=s.id[i+1],c=s.id[i+2];if(Math.min(...[a,b,c].map(j=>Math.hypot(...sub(P[j],[0.34,-0.58,0.55]))))>0.5)continue;const col=colr[s.m]||q.C[a].slice(0,3).map(x=>40+x);tri(P[a],P[b],P[c],col)}});
 (extra||[]).forEach(t=>tri(t[0],t[1],t[2],colr.hand));return {w,h,I}};
exports.bmp=(name,ims,cols)=>{const w=ims[0].w,h=ims[0].h,R=Math.ceil(ims.length/cols),Wd=w*cols,H=h*R,row=(Wd*3+3)&~3,b=Buffer.alloc(54+row*H);b.write('BM');b.writeUInt32LE(b.length,2);b.writeUInt32LE(54,10);b.writeUInt32LE(40,14);b.writeInt32LE(Wd,18);b.writeInt32LE(-H,22);b.writeUInt16LE(1,26);b.writeUInt16LE(24,28);ims.forEach((m,n)=>{const X=n%cols*w,Y=Math.floor(n/cols)*h;for(let y=0;y<h;y++)for(let x=0;x<w;x++){const s=(y*w+x)*3,d=54+(Y+y)*row+(X+x)*3;b[d]=m.I[s+2];b[d+1]=m.I[s+1];b[d+2]=m.I[s]}});fs.writeFileSync(name,b)};
if(require.main===module){const e=[0,0,0],t=[0.36,-0.55,0.56],V=(dx,dz,a)=>exports.draw(exports.pose(dx,dz,a),e,t,26,480,400);
const N=-0.020,T=0.026;exports.bmp('lev.bmp',[V(0,0,0),V(0,0,22),V(0,N,0),V(-0.017,N+T,0),V(-0.017,N-T,0),V(0.017,N+T,0),V(0.034,N+T,0),V(0.017,N-T,22)],4)}
