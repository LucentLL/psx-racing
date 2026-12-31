import sys; sys.argv=['x','D:/Claude Code/scratch_1224/ground/t145/data99','uc/profile16.tsv']; sys.path[:0]=['uc']
exec(open('uc/jointstep.py',encoding='utf-8').read().split("if __name__")[0]); from olsplit import split
A=split(open('uc/j91t/charlotte_outlines.bytes','rb').read())[2]; import numpy as np
for l in open('uc/notch693.txt'):
    q=l.split()
    if len(q)<7 or not q[2].isdigit() or float(q[0])>1.2: continue
    a,c=int(q[2]),int(q[3]); nd=(set(k.E[a][:2])&set(k.E[c][:2])).pop(); print(q[0],q[-2:],end=' | ')
    for e in(a,c):
        L=F.cum(k.P[e])[-1]; st=k.E[e][0]==nd; r=rec(e); w=r[0] if st else r[-1]; R=[x for x in A.get(e,[]) if (x[0] if st else L-x[0])<9]; print(e,'start' if st else 'end','plan L %.2f R %.2f'%(w[0],w[1]),'rows',[(round(x[0] if st else L-x[0],1),round(x[1],2),round(x[2],2),round(x[3],1),round(x[4],1)) for x in (R[:1] if st else R[-1:])],end=' | ')
    print()
