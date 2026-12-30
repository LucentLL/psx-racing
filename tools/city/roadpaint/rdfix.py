# rdfix.py FILE < rows : new rows replace the rows of the same piece that overlap them in rd10/FILE.txt
import sys; f='rd10/%s.txt'%sys.argv[1]; L=open(f,encoding='utf-8').read().split('\n'); N=[l for l in sys.stdin.read().split('\n') if l.strip()]
K={}
for l in N: q=l.split('|'); K.setdefault(q[0],[]).append((float(q[1]),float(q[2])))
keep=[]; gone=0
for l in L:
    q=l.split('|')
    if len(q)>4 and q[0] in K and any(min(float(q[2]),b)-max(float(q[1]),a)>1 for a,b in K[q[0]]): gone+=1; continue
    if l.strip(): keep.append(l)
open(f,'w',encoding='utf-8',newline='\n').write('\n'.join(keep+N)+'\n'); print(f,'out',gone,'in',len(N))
