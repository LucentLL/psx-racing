# uc/twtrees.py IN.bytes OUT.bytes : MEDIANS' trees.json of Tryon (0 to 4,316) behind the trees already in charlotte_treepoints.bytes
import sys,json,struct
b=open(sys.argv[1],'rb').read(); n,=struct.unpack_from('<i',b,8); W=dict(small=35,medium=65,large=95); T=json.load(open('uc/tw/med/trees.json'))
R=b''.join(struct.pack('<ffBB',*t['p'],W[t['size']],0) for t in T); assert len(b)==12+10*n
open(sys.argv[2],'wb').write(b[:8]+struct.pack('<i',n+len(T))+b[12:]+R); print(n,'+',len(T))
