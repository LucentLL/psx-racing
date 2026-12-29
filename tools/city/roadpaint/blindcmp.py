# blindcmp.py TABLE KEY : the fresh reader against my count and the machine's lines
import sys,csv,collections; T,K=sys.argv[1:3]; sys.argv=['x']
k={int(r[0]):r for r in csv.reader(open(K,encoding='utf-8'),delimiter='\t')}
two={(int(r[1]),round(float(r[3])),round(float(r[4]))):r for f in('tmp/two10b_0829.tsv','tmp/two10_0800.tsv') for r in csv.reader(open(f,encoding='utf-8'),delimiter='\t')}
import re
def cnt(x):
    t=x.split(); return sum(z.startswith('>') for z in t),sum(z=='>l' for z in t),sum(z in('>r','>tr') and z=='>r' for z in t)
rows=[]
for r in csv.DictReader(open(T,encoding='utf-8'),delimiter='\t'):
    no=int(r['stretch']); _,i,a,b,kd=k[no]; q=two[(int(i),round(float(a)),round(float(b)))]; me,ml,mr=cnt(q[5]); m=int(q[6])
    v=r['lanes_with_arrow'].strip(); h=int(re.match(r'\d+',v).group(0)) if re.match(r'\d+',v) else None
    rows.append(dict(no=no,i=int(i),street=q[2],a=int(float(a)),b=int(float(b)),kd=kd,mine=me,x=q[5],lines=m,verdict=q[0],his=h,raw=v,tl=(r['turn_lanes_at_start_left'],r['turn_lanes_at_start_right'],r['turn_lanes_at_end_left'],r['turn_lanes_at_end_right']),seen=r['share_seen_percent'],sure=r['sure'],park=r['parking_or_bike_lane'],mid=r['middle'],rem=r['remark']))
if __name__=='__main__':
    for z in sorted(rows,key=lambda z:(z['kd'],z['his']!=z['mine'],z['no'])): print(z['no'],z['kd'],z['i'],z['street'][:14],'%d-%d'%(z['a'],z['b']),'| mine',z['mine'],z['x'],'| his',z['raw'],'|'.join(z['tl']),'| machine lines',z['lines'],z['verdict'][8:],'| seen',z['seen'],z['sure'],'|',z['rem'][:140],'' if z['his']==z['mine'] else '   <<<<')
