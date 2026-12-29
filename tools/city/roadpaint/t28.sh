# t28.sh TAG BIN OVERLAY : lanes of the traffic of the ten streets, plan from batch1/OVERLAY before root40's copy; ends with an error when no lanes came out
export MSYS2_ARG_CONV_EXCL="*"; S=/c/Users/mcgee/PSXWork/lanes145/sim/$1; rm -f $S/ways.txt; RT="$3;D:\\Claude Code\\scratch_1224\\batch1\\ten" CF=${CF:-cars_t922.txt} sh cars10.sh $1 $2 ${PP:-1} > $1.log 2>&1
grep "^STOP" $1.log && exit 2; [ -s $S/ways.txt ] || { echo "NO LANES $1"; tail -5 $1.log | cut -c1-300; exit 3; }; cat $S/roots.txt | cut -c1-200; wc -l $S/ways.txt; grep -h "closed stretches" $S/u.log; date +%H:%M
