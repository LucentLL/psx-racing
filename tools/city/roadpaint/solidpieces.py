# solidpieces.py STRIPS.json TABLE.tsv : a broken lane line is solid before a stop bar ONLY where the photo shows it (read with solidends.py); TABLE rows: end of the road's name, to_m, meters of solid line before the end. Splits those lines in place, once
import sys,json; from collections import Counter; sys.dont_write_bytecode=True; sys.path[:0]=['.']; import numpy as np,roadline as RL
J=json.load(open(sys.argv[1])); T=[l.split('\t') for l in open(sys.argv[2]).read().split('\n') if l and l[0]!='#']; O=[]; n=Counter()
for o in J:
    t=next((x for x in T if o['kind']=='lane line' and o['style']=='broken' and o['road'].endswith(x[0]) and o['to_m']==int(x[1])),None)
    if not t: O.append(o); continue
    P=np.array(o['pts'],float); k=RL.cum(P); c=k[-1]-float(t[2]); m=RL.at(P,k,np.array([c]))[0]; f=round(o['to_m']-float(t[2])); g=lambda Q:np.round(Q,2).tolist()
    O.append(dict(o,to_m=f,pts=g(np.vstack([P[k<c-.2],m])))); O.append(dict(o,style='solid',from_m=f,pts=g(np.vstack([m,P[k>c+.2]])))); n[t[1]]+=1
json.dump(O,open(sys.argv[1],'w')); print(dict(n),len(J),'->',len(O))
