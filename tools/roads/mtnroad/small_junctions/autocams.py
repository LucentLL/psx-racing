# autocams.py <stage> <out txt> <name>=<piece.json> ... : the views every laid piece gets: driving in from both ends, from above, and into every arm that leaves it. Prints the boxes of the pieces for the dump
import sys,json,numpy as np; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *
st=Stage(sys.argv[1]); out=[]; box=[]
for a in sys.argv[3:]:
    nm,f=a.split('='); d=json.load(open(f)); a0,a1=d['from'],d['to']; m=(a0+a1)/2; L=a1-a0; wl,wr=np.array(d['wl']),np.array(d['wr']); side=1 if wr.max()>=wl.max() else -1; w=max(wl.max(),wr.max()); wide=side*min(w*.5,6.)
    k=int(np.argmax(wr if side>0 else wl))*4+a0; s=lambda x:x*(st.s[-1]/(4*(st.n-1)))   # lap metres of the file (4 per waypoint) to true stations
    out+=[(nm+'_in',a0-14,1.6,1.25,min(a0+38,k),wide*.6,.8,55),(nm+'_back',a1+14,-1.6,1.25,max(a1-38,k),wide*.6,.8,55),(nm+'_high',a0-4,side*2.,9.,m,wide*.8,0.,62),(nm+'_top',m,wide,min(max(L*.86,46),118),m+1,wide,0.,60)]
    for j,r in enumerate(d.get('roads') or []):
        if not a0-5<=r['st']<=a1+5: continue
        sg=1 if r.get('side','L') in('R',1) else -1; q=r['st']; out.append((f'{nm}_arm{j}',q/s(1.)-17,1.6,1.25,q/s(1.)+1,sg*13,.5,60))
    V=np.concatenate([np.array(p['v'],float).reshape(-1,3) for p in d['parts'] if p['m'] in('floor','verge')]); x=V[:,0],V[:,2]; box.append(','.join('%d'%v for v in (min(x[0])-15,min(x[1])-15,max(x[0])+15,max(x[1])+15)))
open(sys.argv[2],'w',newline='\n').write(''.join('%s %.0f %.1f %.2f %.0f %.1f %.2f %d\n'%o for o in out)); print('|'.join(box))
