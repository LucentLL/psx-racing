# cmp10.py "STREET" OUT answers.. : first reading against the second, every meter of the whole street, number of lanes in each direction (and, apart, which of them only turn)
import sys,csv,collections; ST,OUT=sys.argv[1:3]; AN=sys.argv[3:]; sys.argv=['x']; import streetnum as S
c=S.city(); ids=[e['i'] for e in sorted(c.E,key=lambda e:-(c.P[e['i']][0][1]+c.P[e['i']][-1][1])) if e['name']==ST and not e['link']]
A=S.mine(c,ids); B,bad=S.second(c,ids,AN); K=collections.Counter(); o=[]; tot=0
# the second reader wrote that he counted these only by the width: they do not count as a second reading
WID={18899:(0,29),1139:(147,182),1140:(0,999),15282:(0,999),1142:(0,999),1141:(50,81),16602:(16,110),16603:(0,999),16604:(0,999),16876:(0,97),15422:(7,27),10205:(304,999)}
for i in ids:
    ow=c.E[i]['oneway']; w=c.L[i]/len(A[i]); st=[]
    for u,(a,b) in enumerate(zip(A[i],B[i])):
        tot+=w; full=lambda z:z[0] is not None and (ow or z[0]=='X' or z[1] is not None); n=lambda z:'X' if z[0]=='X' else (sum(z[0]),0 if ow else sum(z[1]))
        x=(u+.5)*w; wd=i in WID and WID[i][0]<=x<=WID[i][1]
        if not full(a): k='not known'
        elif wd and full(b) and n(b)!='X': k='one reader: second by width only'
        elif not full(b): k='one reader: oncoming side not given'
        elif n(a)!=n(b): k='differ'
        else: k='agree, both sure' if a[2]=='S' and b[2]=='y' else 'agree, one not sure'
        K[k]+=w; st.append((k,)+tuple(S.T3(z) for z in(a[0],a[1],b[0],b[1]))+(a[2],b[2]))
        if k.startswith('agree') and a[0]!='X' and (a[0]!=b[0] or (not ow and a[1]!=b[1])): K['same number, turn or through differs']+=w
    o+=[(i,'one' if ow else 'two',a,b,round(c.L[i]))+x for a,b,x in S.runs(st)]
print('%s: compared %.0f of %.0f m, %d pieces; unreadable lines %d %s'%(ST,sum(K[k] for k in K if k.startswith('agree') or k=='differ'),tot,len(ids),len(bad),bad[:4]))
for k in('agree, both sure','agree, one not sure','differ','one reader: second by width only','one reader: oncoming side not given','not known','same number, turn or through differs'): print('%-40s %6.0f m %5.1f %%'%(k,K[k],100*K[k]/tot))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('piece','ways','from','to','length','state','first a>b (left through right)','first b>a','second a>b','second b>a','first sure','second sure')]+o)
for r in o:
    if r[5]=='differ' and r[3]-r[2]>=3 and 'crossing' not in r[6:10]: print(*r[:5],'| first',r[6],'|',r[7],'| second',r[8],'|',r[9],'|',r[10],r[11])
