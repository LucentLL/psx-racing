# uc/rows9614.py PLAN SEALED41c : paint rows of 9614 as sealed (kinds 30 and 36), 3162 without its arrow row (side 3, kind 30) at 264.73 m (LANES 12-30 21:42)
import sys,struct; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F
def rd(f): b=open(f,'rb').read(); t=bytes(F.PE.lane_records(b)[1]); n,=struct.unpack_from('<i',t,4); return b[:len(b)-len(t)],[t[8+15*i:23+15*i] for i in range(n)],t[8+15*n:]
U=lambda r:struct.unpack('<iBBBff',r); f=sys.argv[1]; h,R,z=rd(f); _,S,_=rd(sys.argv[2]); a=[r for r in R if U(r)[0]==9614 and U(r)[3] in(30,36)]; s=[r for r in S if U(r)[0]==9614 and U(r)[3] in(30,36)]; x=[r for r in R if U(r)[0]==3162 and U(r)[3]==30 and U(r)[2]==3 and min(abs(U(r)[4]-264.73),abs(U(r)[5]-264.73))<.02]
print('9614: %d rows out, %d sealed in; 3162 rows that match:'%(len(a),len(s)),[U(r) for r in x],'arrows left on 3162:',[U(r) for r in R if U(r)[0]==3162 and U(r)[3]==30 and r not in x and U(r)[2]==3]); assert len(x)==1
D=set(a)|set(x); K=[r for r in R if r not in D]+s; open(f,'wb').write(h+b'TRNS'+struct.pack('<i',len(K))+b''.join(K)+z); print(len(R),'->',len(K))
