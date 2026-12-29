# relia.py : how good is the strict machine count? against the fresh reader's sure counts
import sys; exec(open('holds2.py').read().split("\nif __name__=='__main__':")[0]); n=collections.Counter(); bad=[]
for i in BL:
    for a,b,v,g,sure,no in BL[i]:
        if not sure or not c.E[i]['oneway']: continue
        m=[z for z in M[i] if min(z[1],b)-max(z[0],a)>.6*(b-a) or min(z[1],b)-max(z[0],a)>.6*(z[1]-z[0]) and z[1]-z[0]>.5*(b-a)]
        for z in m[:1]:
            if not z[3]: n['no number']+=1; continue
            lo,hi=int(z[3]),int(z[4]); k='fixed, same' if lo==hi==v else 'fixed, other' if lo==hi else 'range holds it' if lo<=v<=hi else 'range misses it'; n[k]+=1
            if k in('fixed, other','range misses it'): bad.append((no,i,round(a),round(b),'reader',v,'machine',lo,hi))
print(dict(n)); [print(*q) for q in bad]
