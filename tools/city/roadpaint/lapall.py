# lapall.py PREFIX [notiles] : the whole lap in stretches of 250 m, photo | today | new, with the check of the drawing
import sys,os; PRE=sys.argv[1]; NT='notiles' in sys.argv; sys.argv=['x']; import lapview as V,lap7; from PIL import Image
O,c,_=lap7.final(True); g=None if NT else V.tiles(); D='C:/Users/mcgee/PSXWork/lanes145/paint/v/'
for nm,y0,y1 in(('Harris out',-12,34),('University west',-14,34),('Tryon north',-14,44)):
    r=O[nm]; a=0; k=0
    while a<r.L-20:
        b=min(a+250,r.L); b=r.L if r.L-b<60 else b; s,y,X=V.frame(r,a,b,y0,y1); P=[Image.fromarray(V.photo(X))]; L=['PHOTO   '+{'Harris out':'W.T. Harris Boulevard','University west':'University City Boulevard','Tryon north':'North Tryon Street'}[nm]]
        if g: P.append(Image.fromarray(V.game(X,s,g))); L.append('GAME TODAY (PC148)')
        P.append(V.new(O,r,s,y,X,c)); L.append('NEW PROFILE'); k+=1; V.stack(P,L,s,D+'%s_%s%d.jpg'%(PRE,nm[0].lower(),k)); a=b
