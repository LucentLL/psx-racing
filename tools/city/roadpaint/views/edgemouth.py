# every side street of the built street file at the right of a road of the lap, and what my right edge line does there
import sys; sys.path[:0]=['.']
import lap7,street as St,numpy as np
O=lap7.final()[0]; c=St.City('u12/Assets/PSXRacing/Resources/charlotte_city.bytes'); own={}
for nm,r in O.items():
    for i,_ in r.ch: own.setdefault(i,nm)
for nm,r in O.items():
    ids={i for i,_ in r.ch}; LI=[(np.asarray(l[0],float),int(l[1]),int(l[2]),l[3],l[4]) for l in r.lines()]
    for e in c.E:
        i=e['i']; P=np.array(c.P[i],float)[:,:2]
        if i in ids or len(P)<2: continue
        for Q in(P,P[::-1]):
            p=Q[0]; D=np.hypot(*(r.B.M-p).T); j=int(D.argmin())
            if D[j]>14 or j<3 or j>len(r.g)-4: continue
            q=St.at(Q,[min(14.,St.cum(Q)[-1])])[0] if hasattr(St,'cum') else Q[min(len(Q)-1,2)]
            y=(q-r.B.M[j])@r.B.N[j]; 
            if y>float(np.nan_to_num(r.lo2[j]))-1.5 : continue
            z=[]
            for l in LI:
                if l[3]!='w': continue
                a,b=max(j-12,int(l[1])),min(j+12,int(l[2]))
                if b-a>3 and np.nanmax(np.abs(np.asarray(l[0],float)[a:b]-r.lo2[a:b]))<.4: z.append((a,b,l[4]))
            if z: print(nm,j,i,e['name'][:22],'1w' if e['oneway'] else '2w','link' if e['link'] else '',c.W[i] if hasattr(c,'W') else round(e['width'],1),'node',e['a'] if Q is P else e['b'],z)
