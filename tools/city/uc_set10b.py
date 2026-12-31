# uc/set10b.py DATA_IN DATA_OUT : piece 25626 = the divided drive to the shopping center at Harris inbound (7000,12187), from the crossing 3462 past the end of its divider (12-30, coordinator 21:48)
import sys; sys.path[:0]=['uc','.']; import streetfile as F,numpy as np
from streetfile import cum,at; from dem import dem
k=F.Kit(sys.argv[1]); assert len(k.E)==25626
P=[(6984.5,12170.4),(6991.2,12179.0),(6999.25,12188.5),(7007.3,12198.0),(7013.7,12205.6)]; A=3462
# widths off the photo, from the middle of the divider: way out 7.4 m with its painted strip, way in 5.0 m
W=[[0,7.4,-5.0],[36,7.4,-5.0],[46,6.6,-6.2],[99,6.6,-6.2]]
f=k.street(A,P,None,'',0,(1,1,0x01,0,0),W,speed=25,way=4200000400,walk=(0,0)); assert f==25626
L=k.L(f); Q=k.P[f]; h0=k.H[2286][0][-1]/100.; nq=int(round(L/10))+1; t=np.linspace(0,L,nq); s=np.arange(0,L+.01,1.); g=np.array([float(dem(*at(Q,x))) for x in s]); g=np.convolve(np.pad(g,4,'edge'),np.ones(9)/9,'valid'); g=np.interp(t,s,g)
y=g+(h0-g[0])*np.clip(1-t/25,0,1); k.H[f]=(np.round(100*y).astype(int),[]); print('ground',g.round(2),'street',y.round(2),'crossing',h0); assert max(x[11] for x in k.E[:-1])!=4200000400
k.save(sys.argv[2],[])
