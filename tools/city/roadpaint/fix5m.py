import sys; sys.exit("DEAD since 12-30 03:55: this program fits lanes or curbs to the photo or survey piece by piece, every few metres. That made the waves (LINES_MAKE_SENSE.md). One smooth profile per street instead: profile.py")
# fix5m.py IN CITY OUT ids.. : records with 10 m stations in pieces that are marked for 5 m stations -> 5 m stations (st5.py finds them)
import sys; IN,CT,OUT=sys.argv[1:4]; ids=[int(x) for x in sys.argv[4:]]; sys.path.insert(0,'.'); sys.argv=['x']
from street import *
l=Lanes(IN); c=City(CT)
for i in ids:
    L=cum(c.P[i])[-1]; p=l.hdr(i); r=l.r[i]; m,s0=struct.unpack_from('<Hf',r,p); a=np.frombuffer(r,'<i2',3*(m+2),p+6).reshape(-1,3).astype(float); a[a==-32768]=np.nan
    s=np.r_[0,s0+10*np.arange(m),L]; five(l,i); r=l.r[i]; m2,q=struct.unpack_from('<Hf',r,p); b=np.frombuffer(r,'<i2',3*(m2+2),p+6).reshape(-1,3).astype(float); b[b==-32768]=np.nan; t=np.r_[0,q+5*np.arange(m2),L]
    print(i,'len %.1f'%L,'stations',m,'->',m2,'max change at the old stations m',[round(float(np.nanmax(np.abs(np.interp(s,t,b[:,k])-a[:,k])))/100,2) for k in range(3)])
l.write(OUT)
