import sys; sys.argv=['x']; from pick10 import nd,E,adj,races
L=[('LV','South Tryon x Levine Avenue of the Arts',[1647]),('BV','South Tryon x Brooklyn Village Avenue',[2317]),('GS','South Tryon x Good Samaritan',[1238]),('MO','South Tryon x Morehead',[1869]),('SC','South Tryon x South College',[2347]),
('WN','South Tryon x Winona',[14262]),('LD','North Tryon x Liddell',[6345,6346]),('TN','North Tryon x 10th',[1021,14957]),('TE','North Tryon x 11th',[1058]),('TH','North Tryon x 13th and Church Street Connector',[2161,6343])]
o=['code\tplace\tx\tz\tnode\traces\ttiles_256m\tpieces\tLANES\tMEDIANS\tGROUND']
for c,p,ns in L:
    x=sum(nd[n][0] for n in ns)/len(ns); z=sum(nd[n][1] for n in ns)/len(ns); T=sorted({'%d,%d'%((x+a)//256,(z+b)//256) for a in(-60,0,60) for b in(-60,0,60)}); es=sorted({e['i'] for n in ns for e in adj[n]}); r=sorted(set(sum((races(n) for n in ns),[])))
    if 'tryon_rev' in r: r.append('tryon')
    if 'x1' in r: r.append('x1_rev')
    o.append('\t'.join([c,p,'%.1f'%x,'%.1f'%z,' '.join(map(str,ns)),' '.join(sorted(set(r))),' '.join(T),' '.join(map(str,es)),'photos','','']))
    for i in es: e=E[i]; print(c,i,e['name'],'cls',e['cls'],'oneway',e.get('oneway'),'len %.0f'%e['length'],e['a'],e['b'])
open('C:/Users/mcgee/PSXWork/batch1/LIST2.tsv','w').write('\n'.join(o)+'\n'); print('\n'.join(o))
