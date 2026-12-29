# LAKE LURE, 10,880 to 11,000 m: Saylor Lane and the church drive in one wide mouth with a grass strip between drive and road, the gravel strip in front of the hedge on the left (the game: one plain mouth). View: 10960 150 110 10
import os; os.environ['MTN_ST']='lure'; os.environ['MTN_YR']='10770,11110'
from jlib import *
V=view(10960,150,110,10); t=Tr(2723,2753); MDIR='jn/lu10940/'
Rw=V((1500,588),(1400,578),(1300,566),(1200,556),(1075,547),(940,533),(850,521),(750,512),(650,503),(550,494),(450,486),(350,476),(250,464),(150,456),(0,446)); Lw=V((1500,652),(1400,640),(1300,630),(1200,619),(1100,608),(1000,599),(900,590),(800,583),(700,575),(600,567),(500,558),(400,549),(300,540),(200,527),(100,514),(0,505)); t.edges(rel(Lw),rel(Rw),mid(rel(Lw),rel(Rw)),wide=.3)
M_=V((930,532),(953,512),(968,475),(955,430),(935,395),(905,350),(860,305),(893,285),(930,335),(950,362),(975,395),(1000,425),(1012,452),(1080,451),(1150,451),(1300,461),(1495,467),(1495,497),(1300,490),(1200,486),(1130,488),(1090,498),(1068,520),(1080,547)); G_=V((1130,609),(1130,640),(1000,632),(880,620),(760,610),(640,598),(560,590),(560,563))
ARMS={'Saylor Lane':(1,M_+between(M_[-1],M_[0],1)),'church drive':(1,M_+between(M_[-1],M_[0],1)),'gravel strip':(-1,G_+between(G_[-1],G_[0],-1))}; GRAVEL=['gravel strip']
FAR={'Saylor Lane':V((860,305),(893,285))}; GOES={'Saylor Lane':('Saylor Lane','service',None,3.8,'10960.4',0)}; DROP=[10960.4]
t.main(); t.out(globals())
