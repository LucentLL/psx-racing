exec(open('fix10.py',encoding='utf-8').read())
# the signal masts read again: the long dark line beside each arm is its shadow on the road, 4.2 m north; the mast at 7,905 m stands on the low ground
# behind the wall (its old place was in the oncoming lane and the traffic of the race check touched it). S along the traced lap, v metres right of it
o=open('out.py',encoding='utf-8').read()
i=o.index("MA=[]\n"); j=o.index("J['masts']=MA")
o=o[:i]+'''MA=[]; sv_=lambda s,v: [round(float(x),2) for x in S.at(s)+S.right(s)*v]
for a,b_,hd in (((7904.8,-22.6),(7906.0,-2.8),(12.4,14.7,16.9,19.3)),((7955.1,7.3),(7955.8,-7.1),(4.5,9.5,13.8)),((7901.6,18.6),(7913.6,24.0),(7.8,10.4,12.6)),
                ((8240.8,-20.4),(8240.8,-3.9),(6.7,10.2,13.2)),((8272.5,11.1),(8273.3,-4.4),(8.0,12.0,15.0)),((8271.9,12.6),(8256.7,11.3),(9.5,13.0)),((8277.2,-22.2),(8261.9,-21.3),(9.5,11.4))):
    MA.append({'foot':sv_(*a),'end':sv_(*b_),'at':[float(x) for x in hd]})
'''+o[j:]
open('out.py','w',encoding='utf-8').write(o)
