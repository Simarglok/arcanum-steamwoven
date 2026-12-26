#!/bin/zsh
set -e
B=$1;W=$B/work/ARC-UI-5793;K=$2;C=$3;shift 3;ids=($@);I=${(j:,:)ids}
busy(){ if ps -axo comm=,args= | grep -iE '^[^ ]*python' | grep -E 'kit_install|bake\.py'; then echo BUSY; exit 1; fi }
snap(){ (cd $1; find masters baked -type f -print0 | sort -z | xargs -0 shasum -a 256) }
test ! -e $K; busy
snap $B > $W/tmp/kit-before.txt
mkdir $K; cp -cRp $B/masters $B/baked $K/
snap $K | cmp - $W/tmp/kit-before.txt; echo "backup equals kit: $(wc -l < $W/tmp/kit-before.txt) files"
sleep 5; snap $B | cmp - $W/tmp/kit-before.txt; echo "kit is quiet"; busy
for i in $ids; do cp $C/masters/$i.png $B/masters/$i.png; done
python3 -B tools/steamwoven_ui/bake.py bake --only $I --dry-run | tail -2
python3 -B tools/steamwoven_ui/bake.py bake --only $I | tail -2
snap $B > $W/tmp/kit-after.txt
echo "changed or removed:"; diff $W/tmp/kit-before.txt $W/tmp/kit-after.txt | grep '^<' | awk '{print $3}' || true
echo "changed or new:"; diff $W/tmp/kit-before.txt $W/tmp/kit-after.txt | grep '^>' | awk '{print $3}' || true
