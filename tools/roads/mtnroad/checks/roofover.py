# roofover.py <file.json> <out.jpg> <s0 s1 ...> : the photo with the roofs, lots, lawns and what the file lays drawn over it, unbent pieces of 110 m side by side
import sys,json,numpy as np; A=sys.argv[:]; sys.argv=['x','x']; src=open('town_brock.py',encoding='utf-8').read(); exec(src.split('# ---- write')[0]); from roofs_brock import LOT,LAWN
d=json.load(open(A[1])); SH=(-.2,.75); p=5.; h=70; ims=[]
HARD=[shapely.polygons((lambda V,T:V[T][:,:,[0,2]])(np.array(q['v']).reshape(-1,3),np.array(q['t'],int).reshape(-1,3))) for q in d['parts'] if q['m'] in('asphalt','gutter','curb','walk','ramp','concrete') and len(q['t'])]; HU=shapely.union_all(shapely.buffer(np.concatenate(HARD),.01))
for a in map(float,A[3:]):
    o,u,n=rframe(st,a); U,V=np.meshgrid(np.arange(110,0,-1/p),np.arange(-h,h,1/p),indexing='ij'); im=Image.fromarray(ST.sample(st,o[0]+U*u[0]+V*n[0]+SH[0],o[1]+U*u[1]+V*n[1]+SH[1],12)); g=ImageDraw.Draw(im,'RGBA')
    q=lambda P:[(((x-o)@n+h)*p,(110-(x-o)@u)*p) for x in np.asarray(P)]; box=shapely.Polygon([o+u*x+n*y for x,y in((-5,-h),(-5,h),(115,h),(115,-h))])
    for G in getattr(HU.intersection(box),'geoms',[HU.intersection(box)]):
        if G.geom_type=='Polygon': [g.line(q(r.coords),fill=(255,255,255,255)) for r in [G.exterior,*G.interiors]]
    for L,c in((LOT,(90,140,255)),(LAWN,(80,255,80))):
        for fr,C in L: g.polygon(q([world(fr,*x) for x in C]),fill=c+(45,),outline=c+(255,))
    for nm,k,l,P,G in B: g.line(q(list(P)+[P[0]]),fill=(255,40,40,255),width=2); c=q([P.mean(0)])[0]; g.text((c[0]-8,c[1]-5),nm,fill=(255,255,0,255))
    g.text((3,3),'%d'%a,fill=(255,255,255,255)); ims.append(im)
O=Image.new('RGB',(sum(i.width+4 for i in ims),ims[0].height)); x=0
for i in ims: O.paste(i,(x,0)); x+=i.width+4
O.save(A[2],quality=88); print(O.size)
