# sheets0.sh FRAME[:HALF[:MID]] .. : every reading sheet of a place at once: rd3 of the main frame in two halves, the middle, the side frames, colour crops along the middle
export MSYS2_ARG_CONV_EXCL='*' PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1 CHAIN_ROOT="D:/Claude Code/scratch_1224/batch1/root20"; M=C:/Users/mcgee/PSXWork/batch1/from_medians; R="rows=$M/curbs_ten5.txt chains=$M/chains_ten5.txt"
for a in "$@"; do IFS=: read z h m <<< "$a"; m=${m:-0}; h=${h:-9}
case $z in ??) py -3 lo.py py -3 rd3.py $z -102 -8 ${z}_1.jpg mid=$m half=$h k=26 L=48 $R | tail -1; py -3 lo.py py -3 rd3.py $z 8 102 ${z}_2.jpg mid=$m half=$h k=26 L=48 $R | tail -1; py -3 lo.py py -3 b1mid.py $z 0 0 18 38 | tail -1
 py -3 lo.py py -3 crops.py $z "-104 -68 $m 5" "-70 -34 $m 5" "-44 -8 $m 5" "8 44 $m 5" "34 70 $m 5" "68 104 $m 5" ${z}_3.jpg k=36;;
*) py -3 lo.py py -3 rd3.py $z 6 98 ${z}_1.jpg mid=$m half=$h k=28 L=48 $R | tail -1;; esac; done
