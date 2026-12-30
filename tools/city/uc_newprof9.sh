# uc/newprof9.sh DATAOLD DATANEW P E R JSET LANESDIR : LANES' lane plan and profile on the street file with 25,626 pieces: data folder, edge field, the lap's crossings solved again, outline set. CUTP=1: his profile still has the old pieces.
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowme.sh; T="/d/Claude Code/scratch_1224/ground/t145"; O=$1; N=$2; P=$3; E=$4; Q=$5; W=$6; L=$7; R=Assets/PSXRacing/Resources; H=C:/Users/mcgee/PSXWork/ground/j145
[ ! -e uc/$W ] && [ ! -e uc/r$Q ] || { echo "$W or r$Q is there"; exit 1; }; (cd $L; md5sum -c md5.txt 2>&1 | grep -v ": OK")
[ -e "$T/data$N" ] || cp -r "$T/data$O" "$T/data$N"; if [ -z "$CUTP" ]; then cp $L/charlotte_laneplan_read.bytes "$T/data$N/$R/"; cp $L/profile_c7.tsv uc/profile$P.tsv; else py -3 uc/cutprof.py $L/profile_c7.tsv uc/profile$P.tsv uc/set9b.json; fi; cp $L/medians_c7.json uc/medians_$P.json 2>/dev/null
printf 'export JEDGE=%s/uc/E%s.npz JM="D:/Claude Code/scratch_1224/ground/t145/data%s/Assets/PSXRacing/Resources/charlotte_city.bytes" TR=%s/uc/curbtrace_uc6.bytes RG=%s/uc/islands_uc6.json PROF=%s/uc/profile%s.tsv\nexport JLEFT=$PROF JRINGS=$RG\n' $H $E $N $H $H $H $P > uc/env$P.sh; . uc/env$P.sh; echo $PROF $JEDGE $JM
py -3 -W ignore uc/edgeline.py uc/profile$P.tsv C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv uc/E$E.npz 2>&1 | tail -4 | cut -c1-200
J="2342 3336 11022 3471 2266 2638 4434 251 11025 250 11027"; mkdir -p uc/r$Q; ONLY=$(echo $J | tr ' ' ',') py -3 -W ignore uc/resolve.py uc/j24m uc/r$Q/t uc/lap_c7.npy 3 > uc/r$Q.log 2>&1; cut -c1-220 uc/r$Q.log
FC="25583:33" bash uc/solve4.sh n$Q-leg "3473+20573"; FC="0:0" bash uc/solve4.sh n$Q-ne "3339+3499"; FC="25586:26,10113:16.6" bash uc/solve4.sh n$Q-old "5550"
JW=""; [ -n "$HARRIS" ] && { FC="$HARRIS" bash uc/solve4.sh n$Q-jw "13361+13362+13501+13502"; grep -q "^REFUSED" uc/qn$Q-jw.log || JW=uc/qn$Q-jw; }; grep -h "REFUSED\|Error" uc/qn$Q-*.log | cut -c1-300
X=""; for j in $J; do X="$X uc/r$Q/t_$j"; done
CUTS="2272:395.85:25596 2269:322.75:25598 13222:460.75:25600 2272:227.05:25610 13222:305.60:25612 25596:81.10:25614 4046:52.25:25616 13222:171.60:25618 2272:110.60:25620" bash uc/makeset9.sh uc/$W uc/j24 25626 20613 "$(echo $J 3339 5550 3473 | tr ' ' ',')" "$X uc/qn$Q-leg uc/qn$Q-ne uc/qn$Q-old $JW uc/c9m" 2>&1 | cut -c1-420
for t in smoothedge.py hooks.py uc/mouthbad.py; do echo "== $t"; py -3 -W ignore $t uc/$W/outlines145.json 2>&1 | tail -3 | cut -c1-200; done
cp uc/$W/charlotte_outlines.bytes "$T/data$N/CityPlan/"; date +%H:%M; echo "set $W ready in data$N"
