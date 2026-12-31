# uc/laynodes.py DATA LOG.json : the crossings where streets were laid, as n1+n2 groups for the outline solver (near and far roadway together)
import sys,json; sys.path[:0]=['uc','.']; import streetfile as F; k=F.Kit(sys.argv[1]); G=[]
for v in json.load(open(sys.argv[2])):
    if 'piece' not in v: continue
    n=set(v['near'] if isinstance(v['near'],list) else [v['near']])|({v['far']} if 'far' in v else set())
    if 'twin' in v:
        for e in k.E:
            if e[0] in n and e[1] not in n and k.names[e[2]]==k.names[k.E[v['twin'][0]][2]]:
                L=((k.N[e[0]][0]-k.N[e[1]][0])**2+(k.N[e[0]][1]-k.N[e[1]][1])**2)**.5
                if L<30: n|={e[1]}
            if e[1] in n and e[0] not in n and k.names[e[2]]==k.names[k.E[v['twin'][0]][2]]:
                L=((k.N[e[0]][0]-k.N[e[1]][0])**2+(k.N[e[0]][1]-k.N[e[1]][1])**2)**.5
                if L<30: n|={e[0]}
    j=[g for g in G if g&n]; G=[g for g in G if not g&n]+[n.union(*j)]
print(','.join('+'.join(map(str,sorted(g))) for g in G))
