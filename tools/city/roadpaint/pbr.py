# pbr.py : on stdin a trace with lines "PB side slopeline u,v[L|R|-] .." ; writes the marks of parking spaces as W1 lines (a piece 1.2 m along the road and a tick 0.6 m to the curb).  side +1 = curb on +v.  L = piece only to +u, R = only to -u, - = no tick to see
import sys
for l in sys.stdin:
    t=l.split()
    if not t or t[0]!='PB': sys.stdout.write(l); continue
    s=float(t[1]); P=[(w.rstrip('LR-'),w[-1] if w[-1] in 'LR-' else 'T') for w in t[2:]]; P=[(*map(float,a.split(',')),k) for a,k in P]
    for i,(u,v,k) in enumerate(P):
        a=P[max(0,i-1)]; b=P[min(len(P)-1,i+1)]; g=(b[1]-a[1])/(b[0]-a[0]) if b[0]!=a[0] else 0
        x0=u-(0 if k=='L' else .6); x1=u+(0 if k=='R' else .6); print('W1  %.2f,%.2f %.2f,%.2f fix'%(x0,v+g*(x0-u),x1,v+g*(x1-u)))
        if k!='-': print('W1  %.2f,%.2f %.2f,%.2f fix'%(u,v,u-g*.6*s,v+.6*s))
