# phnew.py : every fetched U_i_j.jpg that NEW.tsv does not name yet gets its row (120 m squares on a grid of 115 m)
import os,re; P='C:/Users/mcgee/PSXWork/lanes145/paint/ph/'; t=open(P+'NEW.tsv').read(); has={l.split('\t')[0] for l in t.split('\n')}; n=0
with open(P+'NEW.tsv','a') as f:
    if t and not t.endswith('\n'): f.write('\n')
    for q in sorted(os.listdir(P)):
        m=re.fullmatch(r'U_(-?\d+)_(-?\d+)\.jpg',q)
        if m and q not in has: f.write('%s\t%.1f\t%.1f\t120.0\t1920\n'%(q,int(m[1])*115+57.5,int(m[2])*115+57.5)); n+=1
print('new rows',n)
