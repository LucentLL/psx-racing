# trace1.sh NAME : mk_name.py -> raw -> snap -> rungs -> usnap -> b1/NAME.txt, then the sheet of traces over the photo
export MSYS2_ARG_CONV_EXCL='*' PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1; B=$PAINT_ZONES; X=$1
py -3 $(ls mk_$(echo $X | tr A-Z a-z).py) || exit 1
py -3 lo.py py -3 paintplan.py snap $B/raw/$X.txt $B/raw/${X}_s.txt | tail -${2:-14} | cut -c1-170
cp $B/raw/${X}_s.txt $B/$X.txt; py -3 lo.py py -3 rungs.py $B/$X.txt | tail -6 | cut -c1-170; py -3 lo.py py -3 usnap.py $B/$X.txt write | tail -8 | cut -c1-220
