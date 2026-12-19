#!/usr/bin/env bash
# Repeatedly builds, finds missing types (CS0246/CS0103) and imports their upstream declaring files when those files
# are free of native code (listed in /tmp/clean.txt). Prints the types it could not import.
UP=${UPSTREAM:-$(dirname "$0")/../../winforms}/src/System.Windows.Forms
SKIP_RE=${SKIP_RE:-'/Design/|/ActiveX/|/WebBrowser/|/Unsupported/|COM2Interop|/Printing/'}
cd "$(dirname "$0")/.."
for round in $(seq 1 ${ROUNDS:-6}); do
  $(dirname "$0")/errs.sh >/dev/null
  types=$( (grep -oE "CS0246: The type or namespace name '[A-Za-z0-9_]+'" /tmp/errs.txt; grep -oE "CS0103: The name '[A-Za-z0-9_]+'" /tmp/errs.txt) | awk -F"'" '{print $2}' | sort -u)
  imported=0; notfound=""
  for t in $types; do
    f=$(cd $UP && grep -rlE "^\s*(public|internal)?\s*(sealed |static |abstract |unsafe |readonly |ref )*(partial )?(class|struct|enum|interface|record|delegate [^(]*) $t\b" System --include=*.cs | grep -vE "$SKIP_RE" | head -1)
    if [ -n "$f" ] && grep -qx "$f" /tmp/clean.txt; then
      $(dirname "$0")/import.sh "$f"; imported=$((imported+1))
      # bring the type's other partial files that are clean as well
      base=$(basename $f .cs); dir=$(dirname $f)
      for p in $(cd $UP && ls $dir/$base.*.cs 2>/dev/null); do grep -qx "$p" /tmp/clean.txt && $(dirname "$0")/import.sh "$p"; done
    else
      notfound="$notfound $t${f:+[$f]}"
    fi
  done
  echo "round $round: imported $imported"
  [ $imported -eq 0 ] && break
done
$(dirname "$0")/errs.sh | head -1
echo "not imported:$notfound"
