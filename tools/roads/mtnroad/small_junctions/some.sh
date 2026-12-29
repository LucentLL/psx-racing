# some.sh <n> <trace> ... : several junctions one after the other, the lines that matter
cd $PSX_MTN_WORK; n=$1; shift; for z in $*; do echo "== $z"; bash jn/make.sh $z $n 60 | grep "FULL\|steepest\|holes\|\[(\|rror\|room\|sharp\|pit [1-9]\|paint beside\|gravel border\|land over\|step in the\|faults at" | cut -c1-230; done; echo "some done $(date +%H:%M:%S)"
