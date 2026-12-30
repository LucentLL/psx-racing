# ppmark.py IN OUT x,z,r ... : traced zones whose middle lies within r metres of these places keep ruling although a profile runs through them (last number v0 = 2, CityMeshes.ProfileFirst.cs): the circles' own paint
import sys,struct,numpy as np; I,OUT=sys.argv[1:3]; C=[tuple(map(float,a.split(','))) for a in sys.argv[3:]]; b=bytearray(open(I,'rb').read()); o=8; n,=struct.unpack_from('<i',b,o); o+=4; k_=0
for i in range(n):
    k,y=b[o],b[o+1]; o+=2; p=np.frombuffer(bytes(b[o:o+8*k]),'<f4').reshape(-1,2); o+=8*k; v=struct.unpack_from('<6f',b,o); m=(p.min(0)+p.max(0))/2
    if any(np.hypot(*(m-(x,z)))<r for x,z,r in C): print(i,k,np.round(m,1),'size',np.round(np.ptp(p,0),1),[round(q,2) for q in v]); struct.pack_into('<f',b,o+20,2.); k_+=1
    o+=24
print(k_,'zones marked'); open(OUT,'wb').write(b)
