# runcity.sh TAG "Street|Street" (empty = all main streets): plan by program, numbers, slips eased, joints and curb jumps
cd "/d/Claude Code/scratch_1224/lanes"; . ./stopif.sh; S=C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources; W0="D:/Claude Code/scratch_1224/lanes/tmp"
export CITYNAME="$2" STAY0="$(cat tmp/alb_stay0.txt)" CITYOUT=tmp/cr_$1 LAP=citymod LAPCITY=$S/charlotte_city.bytes CPLAN=$S/charlotte_laneplan_read.bytes CURBS=C:/Users/mcgee/PSXWork/batch1/from_ground/wholecity/curb_main.tsv PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1
unset HO SHOP; [ -n "$VERB" ] && export VERB; py -3 lo.py py -3 -u -W ignore prof2plan.py $CPLAN $LAPCITY "$W0/pl_$1.bytes" < /dev/null > tmp/pl_$1.log 2>&1; r=$?; echo exit $r; grep -n "^laid\|^joints\|^streets\|^approaches\|^lanes that\|^stay as\|^turn roads\|^halves\|Error\|^WARN\|pieces from" tmp/pl_$1.log | cut -c1-600; [ $r = 0 ] || { tail -5 tmp/pl_$1.log | cut -c1-300; exit $r; }
. ./stopif.sh; unset LAP LAPCITY; py -3 -W ignore - "$1" <<'P'
import sys; sys.path[:0]=['.']; import street as St
t=sys.argv[1]; S='C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/'; a=St.Lanes(S+'charlotte_laneplan_read.bytes'); b=St.Lanes('tmp/pl_%s.bytes'%t)
import collections; f=lambda l:(lambda d:[d[q[0]].append(tuple(q)) for q in St.rules(l)[0]] and d or d)(collections.defaultdict(list)); A,B=f(a),f(b); D=[i for i in range(len(a.r)) if a.r[i]!=b.r[i] or A[i]!=B[i]]; open('tmp/pcs_%s.txt'%t,'w').write('\n'.join(map(str,D))+'\n'); print('pieces changed',len(D))
P
py -3 -W ignore easeside.py tmp/pl_$1.bytes $S/charlotte_city.bytes tmp/pl_$1s.bytes tmp/pcs_$1.txt | tail -4 | cut -c1-300; py -3 -W ignore jointstep.py tmp/pl_$1s.bytes $S/charlotte_city.bytes tmp/j_$1.tsv tmp/pcs_$1.txt | head -12; py -3 -W ignore edgestep.py tmp/pl_$1s.bytes $S/charlotte_city.bytes tmp/e_$1.tsv tmp/pcs_$1.txt | tail -8 | cut -c1-300; md5sum tmp/pl_$1s.bytes
