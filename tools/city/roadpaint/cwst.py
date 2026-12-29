import struct; from street import *
R='C:/Users/mcgee/PSXWork/lanes145/gate/root9/Assets/PSXRacing/Resources/'; b=open(R+'charlotte_crosswalks.bytes','rb').read(); ne,n=struct.unpack_from('<ii',b,8); L=len(b)-16
print(ne,n,L,L/n)
D={}
for i in range(n):
    k,s,d0,dp,sl=struct.unpack_from('<iBhBb',b,16+9*i); D[k]=(s,d0/100,dp/10,sl/100)
c=City(R+'charlotte_city.bytes'); NM={914:'MK',2138:'T3',4071:'T4',1027:'TT',1028:'T5',1333:'T6',790:'T8',957:'T9',13338:'BL',3377:'CA',3378:'CA'}
for i,e in enumerate(c.E):
    for end,nd in ((0,e['a'] if isinstance(e,dict) else e[0]),(1,e['b'] if isinstance(e,dict) else e[1])):
        if nd in NM: print(NM[nd],i,'end',end,D.get(i<<1|end))
