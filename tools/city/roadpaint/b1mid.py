# b1mid.py PLACE [u0 v0 half k frame out] : one square of the photo, opened, 1500 px : default the junction's middle +-17 m at 44 px a m
import sys; A=sys.argv[1:]; sys.argv=['x']
import strips as S,os
V='C:/Users/mcgee/PSXWork/lanes145/paint/v/'; TR=os.environ.get('TRACE')
def mid(fr,u,v,h,k,out,trace=None):
    im,D,px,_=S.row(fr,'u',u-h,u+h,v,h,k)
    if trace: import paintplan; paintplan.draw(trace,fr,D,px,2*h)
    im.save(out,quality=92); return im.size
if __name__=='__main__':
    p=A[0]; u,v,h,k=map(float,A[1:5]) if len(A)>4 else (0,0,17,44); fr=A[5] if len(A)>5 else p; out=V+(A[6] if len(A)>6 else p+'_c.jpg'); print(out,mid(fr,u,v,h,k,out,TR and TR+'/%s.txt'%p))
