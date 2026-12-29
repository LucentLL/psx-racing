# stepsall.py <name>=<file> ... : numbers only: steps, humps and grade of every side road in a file (its own line, as the game draws it), first 60 m and the whole length
import sys,json,numpy as np
for a in sys.argv[1:]:
    n,f=a.split('=',1); d=json.load(open(f)); R=d['roads'] if isinstance(d,dict) else d; bad=[]; k=0
    for r in R:
        P=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float)
        if len(y)<3 or len(y)!=len(P): bad.append((r.get('st'),'heights %d, points %d'%(len(y),len(P)))); continue
        k+=1; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; q=np.arange(0,c[-1],.5); h=np.interp(q,c,y)
        if len(q)<7: continue
        g=np.diff(h)/.5; j=np.abs(g[2:]-g[:-2]); u=np.abs(h[2:]-h[:-2]); i=int(j.argmax())
        # a step: the height left by the median grade of 9 m around within 1 m
        b=np.array([np.median(g[max(0,m-9):m+10]) for m in range(len(g))]); s=np.abs((g[:-1]-b[:-1])+(g[1:]-b[1:]))*.5; m=int(s.argmax())
        if s[m]>.10: bad.append((round(r['st']),r.get('name') or r['cls'],'step %.1f ft at %.0f m out'%(s[m]*3.28,q[m+1])))
        elif np.abs(g).max()>.30: w=int(np.abs(g).argmax()); bad.append((round(r['st']),r.get('name') or r['cls'],'%.0f %% steep at %.0f m out'%(abs(g[w])*100,q[w])))
    S=[b for b in bad if 'step' in str(b[-1])]; print('%s: %d side roads, %d with a step over 4 in, %d steeper than 30 %%%s'%(n,k,len(S),len(bad)-len(S),''.join('\n    '+' '.join(map(str,b)) for b in sorted(bad,key=lambda b:b[0] or 0)[:14])))
