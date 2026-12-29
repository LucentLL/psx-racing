# pave_spots.py SPOTS.tsv OUT.bytes : the ground between a walk and a building that the overhead photo shows paved -> CityPlan/charlotte_pavespots.bytes ("PVSP" v1), read with PSX_CITY_PAVESPOTS=1.
# SPOTS.tsv: name <tab> x,z x,z x,z .. (city metres, the photo's shift taken out) <tab> what the photo shows. Lines with # are notes.
import sys,struct
R=[l.rstrip('\n').split('\t') for l in open(sys.argv[1],encoding='utf-8') if l.strip() and l[0]!='#']; b=struct.pack('<4sii',b'PVSP',1,len(R))
for r in R:
    p=[tuple(map(float,q.split(','))) for q in r[1].split()]; assert len(p)>2,r[0]; a=sum(p[i][0]*p[(i+1)%len(p)][1]-p[(i+1)%len(p)][0]*p[i][1] for i in range(len(p)))/2; assert abs(a)>.5,r[0]
    b+=struct.pack('<i',len(p))+b''.join(struct.pack('<ff',*q) for q in p); print('%s: %d corners, %.0f sq ft'%(r[0],len(p),abs(a)/.0929))
open(sys.argv[2],'wb').write(b)
