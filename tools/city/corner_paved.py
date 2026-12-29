# corner_paved.py OUTLINES.json CITY.bytes SURVEY.gpkg WALKSTRIP.bytes OUT.bytes : the planting strip's paved-corner flags at the crossings with an outline (GROUND, 12-28)
# walk_strip.py judges a corner by the last 10 m sample of each street before the crossing; here the survey is asked at the corner itself: the middle
# 60 percent of the curb between two streets, 0.6 to 1.8 m behind it. At least 75 percent on surveyed sidewalk: both streets' flags are set. Between 20 and 75
# percent the share says nothing (59 of 111 corners stood over 75, 25 between: paved ones at 48 percent, lawns at 59): those are read on the photo,
# corner_reads.tsv beside this file, which also overrules a survey older than the photo. A corner neither says anything about keeps what it had.
# SURVEY is the county's file: it stays outside the repo.
import sys,json,struct,os,numpy as np; sys.path[:0]=[os.path.dirname(os.path.abspath(__file__))]
import county_pavement as cp,shapely; from shapely.geometry import LineString
OL,CITY,GP,SRC,DST=sys.argv[1:6]; E=cp.read_map(CITY)[2]; G=cp.County(GP); b=bytearray(open(SRC,'rb').read()); m,v,n0=struct.unpack_from('<4sii',b,0); assert (m,v)==(b'PWST',3) and n0==len(E),(m,v,n0,len(E))
at=[]; p=12
for _ in range(n0): n,=struct.unpack_from('<H',b,p); p+=6+4*n; at.append(p); p+=1
new=told=cleared=0; RD=[l.split('\t') for l in open(os.path.join(os.path.dirname(os.path.abspath(__file__)),'corner_reads.tsv')) if l.strip() and l[0]!='#']; RD=[(int(a),float(x),float(z),int(v)) for a,x,z,v in RD]; used=set()
J=json.load(open(OL))
for j in J:
    o=np.asarray(j['outline'],float); rows=j['rows']; 
    if len(rows)<2: continue
    ring=np.r_[o,o[:1]]; ln=LineString(ring); L=ln.length; area=.5*np.sum(ring[:-1,0]*ring[1:,1]-ring[1:,0]*ring[:-1,1]); out=-1. if area>0 else 1.   # (counterclockwise: the outside is on the right)
    x0,z0=o.min(0)-4; x1,z1=o.max(0)+4; paved=shapely.union_all([g for _,_,g in G.query(x0,z0,x1,z1,'Sidewalk')]); shapely.prepare(paved)
    pos=[sorted((ln.project(shapely.Point(r['left'])),ln.project(shapely.Point(r['right'])))) for r in rows]
    pos=[(a,b_) if b_-a<L/2 else (b_,a+L) for a,b_ in pos]; od=sorted(range(len(rows)),key=lambda i:pos[i][0])
    for k,i in enumerate(od):
        n=od[(k+1)%len(od)]; s0=pos[i][1]; s1=pos[n][0]+(L if k==len(od)-1 else 0); l=s1-s0
        if l<2. or l>60.: continue
        hit=tot=0
        for s in np.linspace(s0+.2*l,s1-.2*l,9):
            P=np.array(ln.interpolate(s%L).coords[0]); Q=np.array(ln.interpolate((s+.2)%L).coords[0]); t=(Q-P)/max(np.hypot(*(Q-P)),1e-6); nn=out*np.array([-t[1],t[0]])
            for d in (.6,1.2,1.8): tot+=1; hit+=bool(shapely.contains_xy(paved,*(P+nn*d)))
        mid=np.array(ln.interpolate((.5*(s0+s1))%L).coords[0]); say=[]; yes=1 if hit>=.75*tot else -1
        for u,(a,x,z,v) in enumerate(RD):
            if a==j['junction'] and np.hypot(x-mid[0],z-mid[1])<4.: yes=v; used.add(u); say.append('read on the photo')
        for q in (i,n):
            r=rows[q]; ei=r['piece']; end=0 if r['end']=='a' else 1; pt=np.asarray(E[ei]['pts'],float)[:,:2]; c=pt[0] if end==0 else pt[-1]; d=pt[1]-pt[0] if end==0 else pt[-1]-pt[-2]; w=mid-c; side=1 if d[0]*w[1]-d[1]*w[0]>0 else -1
            bit=(4 if end else 1)<<(0 if side>0 else 1); had=bool(b[at[ei]]&bit); say.append('%d%s%s %s'%(ei,r['end'],'L' if side>0 else 'R','had' if had else 'new'))
            if yes==1: told+=1; new+=not had; b[at[ei]]|=bit
            elif yes==0 and had: cleared+=1; b[at[ei]]&=255-bit
        print(j['junction'],'corner (%.0f,%.0f) %.0f m: paved %d of %d%s'%(*mid,l,hit,tot,' -> %s: '%('paved' if yes else 'lawn')+', '.join(say) if yes>=0 else ''))
open(DST,'wb').write(b); print(len(J),'crossings;',told,'flags,',new,'of them new;',cleared,'taken away;',len(RD)-len(used),'readings without a corner',[RD[u] for u in range(len(RD)) if u not in used])
