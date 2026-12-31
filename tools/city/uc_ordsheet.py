# uc/ordsheet.py OUT.jpg COLS PX HALF order,.. : missing streets of missing_order.tsv on photos, survey outline in cyan, today's streets in magenta
import sys,os,csv,numpy as np,shapely; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground',r'D:\Claude Code\wt\ground\tools\city']
from photo_to_city import city_to_photo; import ph,county_pavement as cp; from PIL import Image,ImageDraw,ImageFont; from shapely.geometry import LineString,Point
C,PX,h=int(sys.argv[2]),int(sys.argv[3]),float(sys.argv[4]); OR=sys.argv[5].split(','); G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg'); N,ctl,E,NE=cp.read_map('D:/Claude Code/scratch_1224/ground/t145/data104/Assets/PSXRacing/Resources/charlotte_city.bytes'); LN=[LineString(e['pts']) if len(e['pts'])>1 else Point(e['pts'][0]) for e in E]; T=shapely.STRtree(LN)
R={r['order']:r for r in csv.DictReader(open('uc/missing_order.tsv',encoding='utf-8'),delimiter='\t')}; f=ImageFont.truetype('arialbd.ttf',max(13,PX//22)); W=Image.new('RGB',(C*PX,(-(-len(OR)//C))*PX)); none=[]
if os.environ.get('STATE'):
    import pickle; R_,G_=pickle.load(open('C:/Users/mcgee/PSXWork/ground/ncdot/clt.pkl','rb')); SL=[LineString(np.asarray(p,float)[:,:2]) for g in G_ for p in g if len(p)>1]; ST=shapely.STRtree(SL)
for n,o in enumerate(OR):
    r=R[o]; x,z=float(r['x']),float(r['z'])
    try: im,_=ph.crop(*city_to_photo(x,z),h,PX-3); im=im.convert('RGB')
    except Exception: im=Image.new('RGB',(PX-3,PX-3)); none.append(o)
    d=ImageDraw.Draw(im); k=(PX-3)/2/h; t=lambda p:((p[0]-x+h)*k,(z+h-p[1])*k)
    for a,nm,q in G.query(x-h,z-h,x+h,z+h):
        if a!='Edge-of-Pavement': continue
        for y in getattr(q.intersection(shapely.box(x-h,z-h,x+h,z+h)) if q.is_valid else shapely.make_valid(q).intersection(shapely.box(x-h,z-h,x+h,z+h)),'geoms',[q]):
            if y.geom_type=='Polygon':
                for c in [y.exterior,*y.interiors]: d.line([t(p) for p in c.coords],fill=(0,200,200),width=1)
    if os.environ.get('STATE'):
        for i in ST.query(shapely.box(x-h,z-h,x+h,z+h)): d.line([t(p) for p in shapely.get_coordinates(SL[i])],fill=(255,170,0),width=3)
    for i in T.query(shapely.box(x-h,z-h,x+h,z+h)): d.line([t(p) for p in shapely.get_coordinates(LN[i])],fill=(255,60,255),width=2)
    u,v=t((x,z)); d.ellipse((u-6,v-6,u+6,v+6),outline=(255,255,0),width=2); d.rectangle((0,0,PX,f.size+4),fill=(0,0,0)); d.text((3,1),'%s %s w%s'%(o,r['name_in_survey'][:18],r['width_m']),fill=(255,255,0),font=f); W.paste(im,(PX*(n%C),PX*(n//C)))
W.save(sys.argv[1],quality=86); print(len(OR),'shown; no photo for',none)
