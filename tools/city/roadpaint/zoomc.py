# zoomc.py ZONE U0 U1 V HALF K OUT : a plain color crop (no lines on it), big, for telling yellow from white
import sys; A=sys.argv[1:]; sys.argv=['x']; import strips as S; im=S.row(A[0],'u',float(A[1]),float(A[2]),float(A[3]),float(A[4]),float(A[5]),plain=True,grid=False)[0]; im.convert('RGB').save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[6]); print(im.size)
