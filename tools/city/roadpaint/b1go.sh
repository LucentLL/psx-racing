# b1go.sh PLACE.. : px -> trace, snap, dashes, bars of the crosswalks, pictures with the traced paint
export PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1; mkdir -p $PAINT_ZONES/raw
for p in "$@"; do
py -3 pxtr.py b1px/$p.px && cp $PAINT_ZONES/$p.txt $PAINT_ZONES/raw/$p.txt && py -3 paintplan.py snap $PAINT_ZONES/$p.txt $PAINT_ZONES/raw/${p}_s.txt > b1px/${p}_snap.log 2>&1; py -3 paintplan.py dashes $PAINT_ZONES/raw/${p}_s.txt $PAINT_ZONES/raw/${p}_f.txt > b1px/${p}_dash.log 2>&1; tail -4 b1px/${p}_dash.log; cp $PAINT_ZONES/raw/${p}_f.txt $PAINT_ZONES/$p.txt && py -3 rungs.py $PAINT_ZONES/$p.txt
grep -v "off -\?0\.[0-2]" b1px/${p}_snap.log | head -12
TRACE=$PAINT_ZONES py -3 b1sheets.py $p; mv C:/Users/mcgee/PSXWork/lanes145/paint/v/${p}_m.jpg C:/Users/mcgee/PSXWork/lanes145/paint/v/${p}_mt.jpg; mv C:/Users/mcgee/PSXWork/lanes145/paint/v/${p}_l.jpg C:/Users/mcgee/PSXWork/lanes145/paint/v/${p}_lt.jpg; TRACE=$PAINT_ZONES py -3 b1mid.py $p 0 0 17 44 $p ${p}_ct.jpg; done
