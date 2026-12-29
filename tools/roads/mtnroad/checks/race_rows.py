# race_rows.py <matrix files...> : one row per race out of PSXRacing_race_matrix.txt, and per seed the difference of every arm to C0 (12-29 12:14, the rule: contacts, head-ons, put-backs not more; way not over 3 % shorter over all seeds)
import re,sys
rows={}
for f in sys.argv[1:]:
    A=R=L=''
    for l in open(f,encoding='utf-8',errors='replace').read().split('\n'):
        if l.startswith('LANE USE'): L=l
        elif l.startswith('AI '): A=l
        elif l.startswith('STREET'):
            d=dict(re.findall(r'(\w+)=([\-\w.]+)',l)); g=lambda p,s: float((re.search(p,s) or [0,'nan'])[1])
            rows[int(d['seed']),d['arm']]=dict(way=float(d['meanM']),lead=float(d['leadM']),stand=float(d['standS']),held=g(r'held avg (\d+)',R),traffic=g(r'traffic hits rivals (\d+)',R)+g(r'\) player (\d+)',R),headon=g(r'head-ons (\d+)',R),putback=g(r'recoveries (\d+)',A),off=float(d['offRoad']),cars=float(d['carHits']),near=g(r'near misses (\d+)',L),last=g(r'last limit ([\d.]+)',R),far=g(r'nobody within 3 s ([\d.]+)',R))
        elif ' raced ' in l and '|' in l: R=l
ks=list(next(iter(rows.values()))); arms=sorted({a for _,a in rows}); seeds=sorted({s for s,_ in rows}); print('%-8s'%'seed arm',*['%8s'%k for k in ks])
for s in seeds:
    for a in arms:
        if (s,a) in rows: print('%3d %-4s'%(s,a),*['%8g'%rows[s,a][k] for k in ks])
print()
import statistics as st
for a in arms:
    q=[s for s in seeds if (s,a) in rows and (s,'C0') in rows]
    if a!='C0' and q:
        D=[rows[s,a]['way']-rows[s,'C0']['way'] for s in q]; B=sum(rows[s,'C0']['way'] for s in q)
        print(f"{a} against C0 over {len(q)} seeds: way {100*sum(D)/B:+.1f} % (per seed {[round(x) for x in D]}, spread {st.pstdev(D):.0f} m, mean {st.mean(D):.0f} m) | "+' | '.join('%s %g -> %g'%(k,sum(rows[s,'C0'][k] for s in q),sum(rows[s,a][k] for s in q)) for k in('traffic','headon','putback','off','cars','stand','near'))+' | last limit %.0f s, nobody within 3 s %.0f s'%(sum(rows[s,a]['last'] for s in q),sum(rows[s,a]['far'] for s in q)))
