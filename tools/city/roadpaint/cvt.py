# cvt.py FROM TO u,v .. : points of one place's frame in another's
import sys; A=sys.argv[1:]; sys.argv=['x']
import paintzones as Z
F,G=Z.frame(A[0]),Z.frame(A[1])
for w in A[2:]: u,v=map(float,w.split(',')); X=F[0]+F[1]*u+F[2]*v-G[0]; print(w,'->','%.2f,%.2f'%(X@G[1],X@G[2]))
