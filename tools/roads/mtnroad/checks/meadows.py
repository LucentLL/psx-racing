# meadows.py <in.json> <out.json> : open ground read off the photo, added to the file's "clear" outlines (no trees there). x, z in metres as drawn by mapview.py; circles = trees that stand in it and stay.
import sys,json,numpy as np,shapely,shapely.ops,safejson
d=json.load(open(sys.argv[1])); F=lambda l:[(-2055+x/7,250-y/7) for x,y in l]
OPEN=[('meadow in the Parkway loop',F([(300,15),(470,70),(640,150),(715,250),(712,330),(690,430),(640,530),(560,630),(500,672),(440,692),(360,688),(270,655),(170,600),(80,540),(0,455),(-150,300),(-200,100),(-100,-40),(150,-60)]),F([(180,110),(405,175),(480,300),(590,410),(470,540),(150,200),(60,180)]),7.),
 ('meadow east of it',F([(860,255),(1000,225),(1050,300),(1180,300),(1310,320),(1200,385),(1080,440),(1000,485),(930,480),(900,425),(830,420),(790,455),(735,470),(760,420)]),[],0),
 ('grass at Shulls Mill Road',F([(190,690),(280,745),(390,790),(405,840),(395,940),(360,965),(330,925),(300,890),(250,870),(210,790),(110,735)]),[],0)]
d['clear']=[c for c in d['clear'] if c.get('tag')!='meadow']; n=0; A=0
for name,ring,trees,r in OPEN:
    P=shapely.Polygon(ring).buffer(0)
    for t in trees: P=P.difference(shapely.Point(t).buffer(r,quad_segs=3))
    parts=[P]
    for t in trees:      # no holes in an outline: cut through each tree's circle
        cut=shapely.LineString([(t[0],-999),(t[0],999)]); parts=[g for p in parts for g in (shapely.ops.split(p,cut).geoms if p.intersects(cut) else [p])]
    for g in parts:
        if g.area<4 or g.interiors: assert not g.interiors; continue
        d['clear'].append(dict(p=[round(float(v),1) for v in np.array(g.exterior.coords)[:-1].ravel()],tag='meadow')); n+=1; A+=g.area
safejson.save(d,sys.argv[2]); print(n,'outlines, %.0f m2 of open ground'%A)
