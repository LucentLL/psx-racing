# cmap.py : the baked map (PSX_MAP, default this checkout's charlotte_city.bytes) and the county's surveyed pavement (PSX_COUNTY_GPKG, a local file, never in the repo) for the tools of this folder
import os,sys,numpy as np,shapely
from shapely.geometry import Point,LineString
H=os.path.dirname(os.path.abspath(__file__)); sys.path[:0]=[H,os.path.dirname(H)]; import county_pavement as cp
REPO=os.path.normpath(os.path.join(H,'..','..','..')); G=cp.County(os.environ['PSX_COUNTY_GPKG']) if os.environ.get('PSX_COUNTY_GPKG') else None
N,ctl,E,NE=cp.read_map(os.environ.get('PSX_MAP',os.path.join(REPO,'Assets','PSXRacing','Resources','charlotte_city.bytes'))); N=np.asarray(N,float); deg=[len(x) for x in NE]
for i,e in enumerate(E): e['i']=i; e['pts']=np.asarray(e['pts'],float); e['d']=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(e['pts'],axis=0).T))]); e['L']=e['d'][-1]
ETREE=shapely.STRtree([LineString(e['pts']) if len(e['pts'])>1 and e['L']>0 else Point(e['pts'][0]) for e in E])
def at(P,d,x): return np.column_stack([np.interp(x,d,P[:,0]),np.interp(x,d,P[:,1])])
