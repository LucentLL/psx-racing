# uc/nodes.py OUT "n1,n2,.." : the pieces at these nodes and where the walk from each leads (run through oakuc2.sh)
import sys; sys.path[:0]=[r'C:\Users\mcgee\PSXWork\ground\j145']
import solve as S
for m in map(int,sys.argv[2].split(',')):
    print(m,S.N[m].round(1).tolist(),'deg',len(S.NE[m]))
    for ei in S.NE[m]: e=S.E[ei]; w=S.walk(m,ei); print('   ',ei,'%d>%d'%(e['a'],e['b']),'%.0f m'%e['L'],'one-way' if e['oneway'] else '','link' if e['link'] else '',e['name'][:30],'| walk',w['ids'],w['at'],w['end'],'%.0f'%w['L'])
