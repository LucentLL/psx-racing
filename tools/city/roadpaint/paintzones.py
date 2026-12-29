# the frames of the traced places. zones.json lies beside the trace files (PAINT_ZONES = that folder):
#   "MC": {"file": "MC", "at": [x, z], "heading": degrees from east toward north, "road": [[[u, v low, v high], ...], ...]}
# u runs along the heading, v to its left; "road" = how far the traced paint reaches (convex pieces between stations), "file" = the trace file it belongs to
import os,sys,json,math
import numpy as np
DIR=os.environ.get('PAINT_ZONES','.'); ZONES=json.load(open(DIR+'/zones.json'))
ZO={k:tuple(v['at']) for k,v in ZONES.items()}; HD={k:float(v['heading']) for k,v in ZONES.items()}
PH={k:tuple(v.get('ph',(0,0))) for k,v in ZONES.items()}   # "ph": how much further the survey lies than the photo at this place, on top of the common shift: the picture tools (mos.pmos) look that much beside
def frame(z):
    m=sys.modules.get('mos')
    if m: m.PH=PH[z]
    o=np.array(ZO[z],float); a=math.radians(HD[z]); d=np.array([math.cos(a),math.sin(a)]); return o,d,np.array([-d[1],d[0]])
