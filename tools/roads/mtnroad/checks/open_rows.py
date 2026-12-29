# open_rows.py : every old side road that still stands as it was (no laid piece has taken its place), stage by stage, and whether the photo of its mouth is on hand
import json,os,sys; sys.argv=['x']
from strip import *; from stages import *
F=dict(gap='mesh/gap20.json',swiss='swj/mesh/swiss5.json',brock='main/mesh/joined20.json',brp='jn/brp1.json',mtm='jn/mtm1.json',swa='jn/swa2.json',chimney='jn/chimney1.json',beech='jn/beech1.json',lure='jn/lure3.json')
L=TL(12); tot=0; need={}
if __name__!="__main__": F0=dict(F)
def run():
    global tot
    for k,f in F.items():
        st=Stage(k); S=json.load(open(sidefile(k,'side'))); S=S if isinstance(S,list) else S.get('roads') or S.get('sides'); J=json.load(open(W+f)); D=[float(x) for x in J['drop']]; a=J['from']; laid=[]; r=J['rest']
        for i in range(0,len(r),2): laid.append((a,r[i])); a=r[i+1]
        laid.append((a,J['to'])); on=[]; off=[]
        for q in S:
            s=q['st']
            if any(abs(s-d)<.06 for d in D): continue
            P=st.at(np.array([float(s)]))[0]; t={(int((P[0]+x)//L),int((P[1]+z)//L)) for x in(-32,0,32) for z in(-32,0,32)}; m=[c for c in t if not os.path.exists(W+f'photos/{k}/t12_{c[0]}_{c[1]}.jpg')]
            (off if m else on).append(('%g%s %s'%(s,'R' if q['side']>0 else 'L',q['name'] or q['cls']),m)); need.update({(k,)+c:1 for c in m})
        tot+=len(on)+len(off); print(k,len(S),'old; still as they were:',len(on)+len(off),'| photo on hand',len(on),':',', '.join(x for x,_ in on)); print('      photo missing',len(off),':',', '.join(x for x,_ in off))
    print(tot,'rows, frames missing',len(need))
if __name__=='__main__': run()
