# the lap's own waypoints (out of the built scene) on the traced line: where the piece may start and end
import numpy as np
from vb import S
WP=np.load(__import__('os').path.join(__import__('os').path.dirname(__file__),'brock_waypoints.npy'))[:,[0,2]]; I0,I1=1939,2359
_s=np.arange(7600,9560,.1); _T=S.at(_s)
WS={i:float(_s[int(np.hypot(*(_T-WP[i]).T).argmin())]) for i in range(I0-12,I1+12)}
S0,S1=WS[I0],WS[I1]; _i=np.array(sorted(WS)); _v=np.array([WS[i] for i in _i])
def game(s): return float(np.interp(s,_v,_i))*4.   # station of the traced line -> metres of the game's lap (waypoint x 4)
if __name__=='__main__': print(S0,S1,game(8000)-8000,game(8412)-8412,game(9384)-9384)
