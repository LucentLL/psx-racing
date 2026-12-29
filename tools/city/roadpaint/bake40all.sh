# bake40all.sh TAG BIN : the 44 tiles of the forty in one run after the other, together in sim/<TAG>/tiles, then the yellow check and the rims
export MSYS2_ARG_CONV_EXCL='*'; S=C:/Users/mcgee/PSXWork/lanes145/sim; R="D:/Claude Code/scratch_1224/batch1/root40"; RW='D:\Claude Code\scratch_1224\batch1\root40'
export OV=ov40
[ "$3" = collect ] || { bash bake30.sh $1b $2 "$RW" "$(cat tl40b.txt);$(cat tl40c.txt | cut -d';' -f7-)" > $1b.log 2>&1; bash bake30.sh $1a $2 "$RW" "$(cat tl40a.txt);$(cat tl40c.txt | cut -d';' -f1-6)" > $1a.log 2>&1; }
mkdir -p $S/$1/tiles; cp -f $S/$1a/tiles/*.bin $S/$1/tiles/; cp -f $S/$1b/tiles/*.bin $S/$1/tiles/; ls $S/$1/tiles | wc -l
export PAINT_ZONES="$R/traces"; py -3 -B C:/Users/mcgee/PSXWork/medians145/cs/yelstep.py $S/$1/tiles $(cat keys40.txt) > tmp/yel_$1.txt 2>&1; tail -1 tmp/yel_$1.txt
py -3 yelcls.py tmp/yel_$1.txt | cut -c1-200; date +%H:%M
