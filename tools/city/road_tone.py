"""road_tone.py TODAY.tsv FREEWAYS.tsv OUT.bytes [RAMPS.tsv] : the surfaces of the city's roads ("RTON" v2, read by CityMeshes.RoadTone.cs)

  TODAY.tsv     what the game itself writes with PSX_ROADTONE_DUMP: every piece with its name key, middle point and age as they stand today
  FREEWAYS.tsv  road, dir, g (m along the direction), x, z, heading (deg, 0 = north), brightness of the lanes in the county's overhead photo (0 to 255)
  RAMPS.tsv     piece, s, x, z, heading, brightness, kind (1 dark, 2 gray, 3 concrete), mixed: the ramps' surface in the photos, one kind per piece
                (concrete is told from worn, pale asphalt by its warmer color: brightness + 3 x (red - green) over 164)

Brightness of the freeways' lanes has two clear groups: asphalt 80 to 130, concrete 155 to 205. Concrete over 142, new asphalt under 105.
A stretch shorter than 400 m takes the surface of what lies on both sides: a truck, a shadow or a bridge is no change of the road.
Dark and gray asphalt change only after 2,000 m: one photo is a little darker than the next.
"""
import sys,csv,struct,collections
import statistics as st
CONC,DARK,SHORT,LONG=142.,105.,400.,2000.
today=list(csv.DictReader(open(sys.argv[1],encoding='utf-8'),delimiter='\t')); fw=list(csv.DictReader(open(sys.argv[2],encoding='utf-8'),delimiter='\t'))
b=struct.pack('<Iii',0x4E4F5452,2,len(today))
for r in today: b+=struct.pack('<IffB',int(r['key']),float(r['x']),float(r['z']),int(r['fresh']))
D=collections.defaultdict(list)
for r in fw: D[r['road'],r['dir']].append((float(r['g']),float(r['x']),float(r['z']),float(r['heading']),float(r['brightness'])))
out=[]; mi=collections.Counter()
for k,v in sorted(D.items()):
    v.sort(); g=[q[0] for q in v]; kind=[]
    for i,q in enumerate(v):
        m=st.median(z[4] for z in v[max(0,i-8):i+9] if abs(z[0]-q[0])<=160); kind.append(3 if m>CONC else 1 if m<DARK else 2)
    def runs():
        o=[]; a=0
        for i in range(1,len(kind)+1):
            if i==len(kind) or kind[i]!=kind[a]: o.append((g[i-1]-g[a],a,i)); a=i
        return o
    while True:   # the shortest run first
        r=runs(); s=[]
        for i,q in enumerate(r):
            nb=[r[j] for j in (i-1,i+1) if 0<=j<len(r)]
            if nb and q[0]<SHORT: s.append((q,max(nb)[1]))
            elif kind[q[1]]!=3 and q[0]<LONG:   # an asphalt of its own only beside another asphalt
                nb=[z for z in nb if kind[z[1]]!=3]
                if nb: s.append((q,max(nb)[1]))
        if not s: break
        (L,a,e),n=min(s)
        for j in range(a,e): kind[j]=kind[n]
    last=-1e9
    for i,q in enumerate(v):
        if q[0]-last<100: continue
        out.append((q[1],q[2],int(round(q[3]%360/360*256))%256,kind[i])); last=q[0]; mi[k[0],kind[i]]+=1
    print(k,'stretches:',' '.join('%d-%d:%s'%(g[a],g[e-1],{1:'dark',2:'gray',3:'concrete'}[kind[a]]) for _,a,e in runs()))
nf=len(out)
if len(sys.argv)>4:
    for r in csv.DictReader(open(sys.argv[4],encoding='utf-8'),delimiter='\t'): out.append((float(r['x']),float(r['z']),int(round(float(r['heading'])%360/360*256))%256,int(r['kind'])|16))
b+=struct.pack('<i',len(out))
for x,z,h,c in out: b+=struct.pack('<ffBB',x,z,h,c)
open(sys.argv[3],'wb').write(b); print(len(today),'street pieces,',nf,'freeway points,',len(out)-nf,'ramp points,',len(b),'bytes;',{'%s %s'%(k[0],{1:'dark',2:'gray',3:'concrete'}[k[1]]):round(c*100/1609.344,1) for k,c in sorted(mi.items())},'miles')
