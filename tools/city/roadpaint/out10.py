# out10.py LANEPLAN : hands over the lane sets of the ten streets: laneplan, one row a piece (apply / today / stay) with the pavement each stretch needs, and the readings
import sys,csv,shutil,json; LPN=sys.argv[1]; SFX=sys.argv[2]; TAB=sys.argv[3]; sys.argv=['x','tmp/x.bytes','tmp/x.tsv']; exec(open('set11.py').read().split("\nif __name__=='__main__':")[0])
F='C:/Users/mcgee/PSXWork/batch1/from_lanes/'; shutil.copy(LPN,F+'charlotte_laneplan_'+SFX+'.bytes'); shutil.copy('rd10_all.tsv',F+'lanes_read_'+SFX+'.tsv')
T=list(csv.DictReader(open(TAB,encoding='utf-8'),delimiter='\t')); two={(int(r[1]),int(r[3]),int(r[4])):r[0] for r in csv.reader(open('tmp/two10.tsv',encoding='utf-8'),delimiter='\t')}
o=open(F+'lanes_'+SFX+'.tsv','w',encoding='utf-8',newline='\n')
o.write('# one row a stretch. do: apply = lane set new in charlotte_laneplan_'+SFX+'.bytes, today = photo has the lanes of today, stay = not read, leave lanes and curb. lanes from the median outward, >l left turn, > straight, >r right turn, J junction or opening\n')
o.write('piece\tstreet\tdo\tlanes_today\tlanes_set\ts0\ts1\tphoto\tleft_missing\tright_missing\tturn_bay_without_a_lane\tnote\tgrade\tmachine\n')
n=collections.Counter()
for r in T:
    i=int(r['piece']); k,d=make(i) if c.E[i]['oneway'] else ('',None); C=d['C'] if k=='ok' else None; lost=d['lost'] if k=='ok' else []
    mn=min(a for a,b in C) if C else 0; N=int(r['lanes_new'] or 0); q=0
    for a,b,x,g,nt,f in merge(i):
        ml=mr='' ; ls=''
        if C and x!='J' and '?' not in x and '<' not in x:
            lo,hi=C[q]; ml=max(0,lo-mn); mr=max(0,max(z[1] for z in C)-hi); ls=' '.join('left' if z[0]==0 else 'right' for z in lost if abs(z[1]-a)<2); q+=1
        o.write('\t'.join(map(str,(i,r['street'],r['do'],r['lanes_today'],r['lanes_new'],round(a),round(b),x,ml,mr,ls,nt,g,two.get((i,round(a),round(b)),''))))+'\n'); n[r['do']]+=1
o.close(); print(dict(n))
