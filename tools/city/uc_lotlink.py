# uc/lotlink.py IN_lotplan OUT_lotplan : paving the county's outline lacks between a parking lot and the driveway beside it, read off the photo (12-30: the office lot at Tryon south and University City Blvd had no way in at all once its false driveway was closed). A polygon is put behind the others, everything else stays byte for byte.
import sys,numpy as np; src=open(r'D:\Claude Code\wt\ground\tools\city\lot_tidy.py',encoding='utf-8').read(); m=type(sys)('lt'); exec(compile(src,'lt','exec'),m.__dict__)
LINK=[[(5753.0,12818.4),(5765.5,12814.3),(5765.1,12809.7),(5753.0,12813.9)],[(5753.6,12810.9),(5761.2,12808.2),(5761.4,12803.6),(5752.6,12807.1)],[(5961.6,11971.2),(5970.8,11974.8),(5972.5,11988.0),(5977.5,12004.0),(5979.0,12016.0),(5973.5,12016.0),(5971.5,12003.0),(5967.0,11997.5),(5956.5,11990.0)]]   # (3: the drive of the house on University City Blvd westbound)   the false grass strip inside the lot, then the grass between lot and driveway
h,P,M,T=m.read(sys.argv[1]); n=len(P)
for q in LINK:
    q=np.array(q); a=np.roll(q,-1,0); A=(q[:,0]*a[:,1]-a[:,0]*q[:,1]).sum(); P.append([1,[q if A>0 else q[::-1]],b'\0'])
m.write(sys.argv[2],h,P,M,T); h2,P2,M2,T2=m.read(sys.argv[2]); assert len(P2)==n+len(LINK) and M2==M and h2==h; print(n,'->',len(P2),'outlines')
