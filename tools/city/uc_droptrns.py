# uc/droptrns.py LANEPLAN_READ piece.. : drops every record behind the lanes (TRNS) of these pieces
import sys,struct; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
f=sys.argv[1]; D=set(map(int,sys.argv[2:])); b=open(f,'rb').read(); t=bytes(F.PE.lane_records(b)[1]); h=len(b)-len(t); assert b[h:]==t and t[:4]==b'TRNS'; n,=struct.unpack_from('<i',t,4); R=[t[8+15*i:23+15*i] for i in range(n)]; K=[r for r in R if struct.unpack_from('<i',r)[0] not in D]
open(f,'wb').write(b[:h]+b'TRNS'+struct.pack('<i',len(K))+b''.join(K)+t[8+15*n:]); print(n,'->',len(K),'records')
