# uc/svx.py : the coordinator's survey.py with MEDIANS' extras.json laid over it: where the photo counts and not the survey, pavement and walks come out as on the photo. Same call as survey.load
import os,sys,json; exec(open('C:/Users/mcgee/PSXWork/pc152/trace/survey.py').read())
import shapely as _s
from shapely.geometry import Polygon as _P,LineString as _L
_load=load
def _extras():
    sys.path[:0]=['uc','.']; import ow; f=ow.MB+'extras.json'; X=json.load(open(f)) if os.path.exists(f) else {}; g=lambda k:[_P(q['ring']).buffer(0) for q in X.get(k,[]) if len(q.get('ring') or [])>2]
    return dict(off=g('pavement_not_on_photo'),on=g('pavement_only_on_photo')+g('street_under_or_on_bridge')+g('asphalt_beside_median'),woff=g('survey_walks_not_on_photo'),won=[_L(q['middle']).buffer(q['width']/2,cap_style='flat') for q in X.get('photo_walks',[]) if len(q.get('middle') or [])>1])
_X=None
def load(path,table,x0,z0,x1,z1,cols=()):
    global _X; o=_load(path,table,x0,z0,x1,z1,cols)
    if 'RightOfWay' not in table or 'subtheme' not in cols: return o
    if _X is None: _X=_extras()
    b=_s.box(x0,z0,x1,z1); i=1+list(cols).index('subtheme'); pick=lambda k:[g for g in _X[k] if g.intersects(b)]; r=[]
    for kind,off,on in(('Edge-of-Pavement',pick('off'),pick('on')),('Sidewalk',pick('woff'),pick('won'))):
        a=[q for q in o if q[i]==kind]
        if off or on:
            cut=_s.union_all(off) if off else _P(); a=[(q[0].difference(cut),)+q[1:] if off and q[0].intersects(cut) else q for q in a]; a=[q for q in a if not q[0].is_empty]
            if kind=='Edge-of-Pavement' and on:   # one sheet with what it touches
                for g in on: t=[q for q in a if q[0].intersects(g)]; a=[q for q in a if not q[0].intersects(g)]+[(_s.union_all([q[0] for q in t]+[g.buffer(.02)]),)+((t[0][1:]) if t else tuple(kind if j+1==i else None for j in range(len(cols))))]
            else: a+=[(g,)+tuple(kind if j+1==i else None for j in range(len(cols))) for g in on]
        r+=a
    return [q for q in o if q[i] not in('Edge-of-Pavement','Sidewalk')]+r
