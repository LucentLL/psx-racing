# University east, right side 2262-2362 m: LANES' right edge (41b) against the county's edge of pavement
import sys,csv,numpy as np,shapely; sys.path[:0]=['uc','.',r'C:\Users\mcgee\PSXWork\ground\j145']
import solve as S,os; ROAD=os.environ['TROAD']; A0,A1=map(float,os.environ['TRANGE'].split(',')); C=tuple(map(float,os.environ['TAT'].split(',')))
from shapely.geometry import LineString,Point
P=[r for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/uc_profile41b/profile_c7.tsv'),delimiter='\t') if r['road']==ROAD]
L=[(float(r['station_m']),r['piece'],np.array([float(r['left_edge_x']),float(r['left_edge_z'])]) if r['left_edge_x'] else None,np.array([float(r['right_edge_x']),float(r['right_edge_z'])]),r['lanes_through'],r['lanes_right_turn']) for r in P if r['right_edge_x']]
pv,isl=S.local(np.array(C),160.); o=open('C:/Users/mcgee/PSXWork/ground/j145/uc/turnlane_%s.tsv'%ROAD.replace(' ','_')+'','w'); o.write('road\tstation_m\tpiece\tx_41b\tz_41b\tx_photo_and_county\tz_photo_and_county\tmore_ft\n')
for k,(s,pc,l,r,n,t) in enumerate(L):
    if not A0<=s<=A1: continue
    a=L[max(0,k-3)][3]; b=L[min(len(L)-1,k+3)][3]; u=(b-a)/np.hypot(*(b-a)); w=np.array((u[1],-u[0])); g=LineString([r-w*2.5,r+w*14]); q=g.intersection(pv.boundary); c=[p for p in(getattr(q,'geoms',[q]) if not q.is_empty else []) if p.geom_type=='Point']; d=min(((np.array(p.coords[0])-r)@w for p in c),default=np.nan)
    e=r+w*d; print(s,pc,n,t,'%.1f ft'%(d*3.28084)) if int(s)%6==0 else None; o.write(ROAD+'\t%.0f\t%s\t%.2f\t%.2f\t%.2f\t%.2f\t%.1f\n'%(s,pc,*r,*e,d*3.28084))
