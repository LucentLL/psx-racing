# sheetx.py PLACE U0 U1 MID HALF K ROW OUT : a reading sheet with the traces on it, any width
import sys; A=sys.argv[1:]; sys.argv=['x']; import strips as S,os; p=A[0]; z=next(q for q in __import__('json').load(open(os.environ['PAINT_ZONES']+'/zones.json')).items() if q[0]==p)[1]['file']
print(S.sheet(p,'u',float(A[1]),float(A[2]),float(A[3]),float(A[4]),'C:/Users/mcgee/PSXWork/lanes145/paint/v/'+A[7],float(A[5]),float(A[6]),trace=os.environ['PAINT_ZONES']+'/%s.txt'%z))
