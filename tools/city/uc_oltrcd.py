# uc/oltrcd.py OUTLINEFILE own,own.. : says which outlines are a whole road laid as the survey drew it (block TRCD at the end of the file)
import sys,struct
f=sys.argv[1]; b=open(f,'rb').read(); i=b.rfind(b'CURB'); n,=struct.unpack_from('<i',b,i+4); p=i+8
for _ in range(n): e,m=struct.unpack_from('<ii',b,p); p+=8+20*m
own=sorted(int(x) for x in sys.argv[2].split(',')); open(f,'wb').write(b[:p]+b'TRCD'+struct.pack('<i',len(own))+struct.pack('<%di'%len(own),*own)); print('was',b[p:p+4],'now',own)
