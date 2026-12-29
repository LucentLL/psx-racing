import sys; P=[int(x) for x in sys.argv[1].split(',')]; sys.argv=['x']; exec(open('rdplan.py').read().split("\nif __name__=='__main__':")[0])
for i in P: print(i,c.E[i]['name'],round(cum(c.P[i])[-1]),[(round(a),round(b),x,n[:30],f) for a,b,x,g,n,f in merge(i)])
