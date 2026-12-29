# NC 226A, 11,333 to 11,397 m: the dirt drive over the creek on the right (the game led it through the creek 20 m further on). View: 11362 90 67 16
import os; os.environ['MTN_ST']='swa'; os.environ['MTN_YR']='11230,11500'
from jlib import *
A=view(11362,90,67,16); t=Tr(2843,2859); MDIR='jn/sa11370/'; a=auto(11319,11411); t.edges([(m,v+.3) for m,v in a[0]],[(m,v-.3) for m,v in a[1]],a[2],wide=.3)
W_=A((668,800),(690,757),(715,715),(738,675),(748,635),(735,602),(695,566)); E_=A((880,655),(838,665),(812,690),(790,740),(765,785),(735,833))
ARMS={'drive over the creek':(1,W_+between(W_[-1],E_[0],1)+E_)}; FAR={'drive over the creek':(W_[0],E_[-1])}; GRAVEL=['drive over the creek']; GOES={'drive over the creek':('','service',None,4.0,'11429.6',1)}; DROP=[11429.6]
t.main(); t.out(globals())
