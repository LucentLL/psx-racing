# uc/layends.py DATA LOG.json : node,radius of every laid street's end that joins nothing; 12 m like the game's others, smaller (7 m at least) where a real building stands closer
import sys,json; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F,shapely,soft_lots as S; k=F.Kit(sys.argv[1]); P=[shapely.Polygon(q) for q in S.read_buildings(r'C:\Users\mcgee\PSXLab\Assets\PSXRacing\Resources\charlotte_bld.bytes') if len(q)>2]; T=shapely.STRtree(P)
for v in json.load(open(sys.argv[2])):
    if 'piece' in v and v['joins'] is None: p=shapely.Point(k.N[v['end']][:2]); d=P[T.nearest(p)].distance(p); print('%d,%.1f'%(v['end'],max(7.,min(12.,d-1))),end=' ')
