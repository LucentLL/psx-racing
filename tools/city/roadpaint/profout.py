# profout.py CITY CUTS OUTDIR : the lap's profiles for MEDIANS and GROUND: edges and yellow line every 2 m, median rings from opening to opening
import sys,json,os; CT,CU,OD=sys.argv[1:4]
import lap7,numpy as np,profile as PF,street as St
O,_,cut=lap7.final(); PAIR=lap7.PAIR; os.makedirs(OD,exist_ok=True); rings=[]
for A,B in PAIR:
    op,yb,P,no=PF.median(O[A],O[B])
    for w,g in P: rings.append(dict(street=A.split()[0],width_m=round(g,2),ring=[[round(float(x),3),round(float(z),3)] for x,z in w]))
if getattr(lap7.final,'new',None):
    import new6
    for n_,k_,g,w in new6.medians(lap7.final.new): rings.append(dict(street=n_,kind=k_,width_m=round(g,2),ring=[[round(float(x),3),round(float(z),3)] for x,z in w]))
f=open(OD+'/profile_c7.tsv','w'); print('road\tstation_m\tpiece\tpiece_s_m\tleft_edge_x\tleft_edge_z\tyellow_x\tyellow_z\tright_edge_x\tright_edge_z\topen_at_the_median\tlanes_through\tlanes_left_turn\tlanes_right_turn',file=f)
XG=json.load(open('rd10/cross.json')) if os.path.exists('rd10/cross.json') else {}   # stretches inside a crossing or past a median's tip where the profile itself knew no opening: yellow ends there (12-30, a yellow line ran across Harris at J W Clay)
TW={q for q in cut if cut[q] and cut[q][0][0] in getattr(lap7,'TWIN',())}   # a turn roadway that runs on its host's lanes has no curb of its own
for nm,r in O.items():
    if nm in TW: continue
    L,Y,R=r.xy(r.EL),r.xy(r.hi-.05),r.xy(r.ER); WH=[bool(r.noy) or any(a<=j<b for a,b,_ in r.wh) for j in range(len(r.g))]; q=lambda v:'%.2f'%v if np.isfinite(v) else ''
    for j in range(0,len(r.g),2):
        if j<cut[nm][0][1]-1: continue   # before the first piece's node
        i,a,b=next((x for x in cut[nm] if x[1]<=j<=x[2]),cut[nm][-1]); on=[z for z in r.slots if z.o0<=j<=z.c1]
        print(nm,j,i,'%.1f'%(j-a),*(q(v) for v in (*L[j],*Y[j],*R[j])),int(bool(r.gap is not None and r.gap[j]) or bool(r.iJ[j]) or WH[j] or any(a_<=j<=b_ for a_,b_ in XG.get(nm,()))),sum(z.kind=='T' for z in on),sum(z.kind=='L' for z in on),sum(z.kind=='R' for z in on),sep='\t',file=f)
json.dump(rings,open(OD+'/medians_c7.json','w')); print(len(rings),'median rings, narrowest %.1f m'%min(x['width_m'] for x in rings))
