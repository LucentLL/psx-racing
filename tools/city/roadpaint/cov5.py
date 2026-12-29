import sys; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
import mos,paintzones as Z,numpy as np
F=[(x,z,m) for f,x,z,m,p in mos.J.IX if p/m>14]
for k in Z.ZONES:
    if Z.ZONES[k]['file'] in A:
        o,d,n=Z.frame(k); r=Z.ZONES[k]['road'][0]; u=np.arange(r[0][0],r[-1][0]+.1,5); miss=[]
        for x in u:
            for v in (-8,8):
                p=o+d*x+n*v
                if not any(max(abs(p[0]-a),abs(p[1]-b))<m/2-1 for a,b,m in F): miss.append(float(x))
        print(k,'no fine photo at u',sorted(set(miss)) if miss else '-')
