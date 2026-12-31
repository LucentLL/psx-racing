# uc/owweight.py TILES BASE LIST : triangles and bytes per tile, mine against today's
import sys,os; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
def n(p): M,sl=seat.tile(p); return sum(len(m[0]) for m in M if m is not None)
A=B=a=b=0
for l in open(sys.argv[3]):
    x,z=l.strip().split(',')[:2]; f='t%s_%s.bin'%(x,z); p,q=os.path.join(sys.argv[1],f),os.path.join(sys.argv[2],f)
    if not(os.path.exists(p) and os.path.exists(q)): continue
    u,v=n(p),n(q); A+=u; B+=v; a+=os.path.getsize(p); b+=os.path.getsize(q)
    if abs(u/v-1)>.05: print(f,v,'->',u,'%+.0f %%'%(100*(u/v-1)))
print('all',B,'->',A,'%+.1f %%'%(100*(A/B-1)),'; bytes %+.1f %%'%(100*(a/b-1)))
