# eyeroads.py : one-way streets read from end to end on the photo (12-30, version 4.1c): every lane with the places it begins and ends, the left line of lane 0 every 10 to 60 m, both outer lines where they are not that line plus lane widths.
# The readings (rd10/ends7.json, stations in metres of the chain, y in metres to its left) are not in the repo. Used where the automatic reader took a turn lane for a through lane or the redone area grew to the next crossing.
import json,os,numpy as np,profile as PF,roadline as RL
def table_():   # HO=1: with the Harris opening at the divided drive (rd10/ho.json: 9395, 15300, 2262, 2263, 2286, 2290)
    Q=json.load(open('rd10/ends7.json')); Q.update(json.load(open('rd10/ho.json')) if os.environ.get('HO')=='1' else {}); return Q
class Cnt:   # the counts per metre of a piece out of the lanes read
    def __init__(s,q,s0,rd=None): s.q=q; s.rd=rd; s.at={i:(a,b) for i,a,b in zip(q['ids'],s0,s0[1:])}
    def piece(s,i):
        if i not in s.at: return s.rd.piece(i)   # a neighbor of the road
        a,b=s.at[i]; n=max(1,int(np.ceil(b-a))); O=[]
        for m in range(n):
            t=a+m+.5
            if any(u<=t<=v for u,v in s.q.get('J',())): O.append('J'); continue
            c={k:sum(1 for z in s.q['slots'] if z[0]==k and z[2]<=t<=z[5]) for k in 'LTR'}; O.append((c['L'],max(1,c['T']),c['R']))
        return O,[None]*n
def build(c,P,rd,cuts=None,table='rd10/ends7.json'):
    O={}; cut={}
    for nm,q in (table_() if table=='rd10/ends7.json' else json.load(open(table)) if isinstance(table,str) else table).items():
        ch=[(int(i),True) for i in q['ids']]
        for (i,_),(j,_) in zip(ch,ch[1:]): assert c.E[i]['b']==c.E[j]['a'],(nm,i,j,'do not meet')
        PF.Road.own[nm]={k:q[k] for k in('slots','line','yel','rgt','noline','solid','extra','cut','noedge','sh','lbuf','rbuf','lineat','buffer','paint','cL','cR','wmark') if k in q}
        for k_ in('line','yel','rgt','cL','cR'):   # one line or several
            v=PF.Road.own[nm].get(k_)
            if v and not isinstance(v[0][0],(list,tuple)): PF.Road.own[nm][k_]=[v]
        Q,s0=RL.line(P,ch); L_=float(int(s0[-1])-1); PF.Road.own[nm]['line']=[[z for z in l if z[0]<=L_]+([[L_,l[-1][1]]] if l[-1][0]>L_ else []) for l in PF.Road.own[nm]['line']]; r=PF.Road(c,ch,P,Cnt(q,s0,rd),[],q.get('mph',45.),nm,w=q.get('w',11)*PF.FT); r.edge=bool(q.get('edge',1)); r.shR=q.get('shR',.6); r.lk=[]
        if 'eoff' in q: r.eoff=tuple(map(tuple,q['eoff']))
        if 'blank' in q: r.blank=tuple(map(tuple,q['blank']))   # stretches without the yellow line
        r.bands()
        if q.get('arrows') is not None: r.photo_arrows=[(float(a),int(b),*map(int,k)) for a,b,*k in q['arrows']]
        if q.get('ybars'): xy=lambda a,y:(lambda j:[float(v) for v in r.B.M[j]+r.B.N[j]*y+r.B.T[j]*(a-j)])(int(np.clip(round(a),0,len(r.g)-1))); PF.Road.ybars[nm]=[[xy(*u),xy(*v)] for u,v in q['ybars']]   # slanted yellow bars of a hatched strip
        O[nm]=r; cut[nm]=cuts(r) if cuts else [(i,float(a),float(b)) for (i,_),a,b in zip(ch,r.s0,r.s0[1:])]
    return O,cut
