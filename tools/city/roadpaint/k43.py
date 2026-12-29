# k43.py IN OUT : the widths of 706, 1330, 10172 from MEDIANS' kit43 into the lane plan; lane set and sideways shift stay mine
import sys; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *
F='/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes'; K='C:/Users/mcgee/PSXWork/medians145/'
a=Lanes(A[0]); q=Lanes(K+'kit43'+F); o=Lanes(K+'kit42'+F); c=City(K+'kit42/Assets/PSXRacing/Resources/charlotte_city.bytes')
print('differ kit42/43',[i for i in range(len(q.r)) if q.r[i]!=o.r[i]])
for i in (706,1330,10172):
    L=cum(c.P[i])[-1]; X=a.get(i,L); Y=q.get(i,L); O=o.get(i,L); print(i,(c.E[i].get('name') or '')[:20],'L %.0f'%L,'left/right mine against kit42 max %.2f'%np.nanmax(np.abs(np.c_[np.interp(Y[:,0],X[:,0],X[:,1]),np.interp(Y[:,0],X[:,0],X[:,2])]-O[:,1:3])) if len(O)==len(Y) else (len(O),len(Y)))
    S=np.interp(Y[:,0],X[:,0],X[:,3]); h=a.hdr(i); g=q.hdr(i); r=q.r[i]; n,s0=struct.unpack_from('<Hf',r,g); v=np.frombuffer(r,'<i2',3*(n+2),g+6).reshape(-1,3).copy(); v[:,2]=np.round(S*100); a.r[i]=a.r[i][:2]+bytes([a.r[i][2]|1])+a.r[i][3:h]+struct.pack('<Hf',n,s0)+v.astype('<i2').tobytes()
    print('  now left',a.get(i,L)[:,1].round(1).tolist()[:14],'S',a.get(i,L)[:,3].round(2).tolist()[:14])
a.write(A[1])
