# ends28.py PIECES : each piece's rows, reading and what meets it at both ends
import sys; P=[int(x) for x in sys.argv[1].split(',')]; PL=sys.argv[2] if len(sys.argv)>2 else 'tmp/lpt12.bytes'; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes,rules
l2=Lanes(PL); RR=collections.defaultdict(list)
for r in rules(l2)[0]: RR[r[0]].append(tuple(round(v,1) for v in r[1:]))
M=[(a,b) for a,b in []]; E=c.E
for i in P:
    e=E[i]; L=cum(c.P[i])[-1]; rec=l2.r[i]; print('==',i,e['name'],'L%.0f'%L,'from/to',(rec[0],rec[1]) if rec else None,'rows',RR[i]); print('   read',[(round(a),round(b),x,n[:26]) for a,b,x,g,n,f in merge(i)])
    for en,nd in(('start',e['a']),('end',e['b'])):
        o=[]
        for j,f in enumerate(E):
            if j!=i and nd in(f['a'],f['b']):
                mj=merge(j); z=(mj[-1] if f['b']==nd else mj[0]) if mj else None; rj=l2.r[j]; o.append('%d %s%s %s prof %s read %s'%(j,'in ' if f['b']==nd else 'out ',f['name'][:16],'link' if f['link'] else '',(rj[1] if rj and rj[1]!=255 else rj[0] if rj and rj[0]!=255 else f['prof']),(z[2]+' ('+z[4][:24]+')') if z else '-'))
        print('  ',en,nd,o)
