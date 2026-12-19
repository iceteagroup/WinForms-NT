#!/usr/bin/env bash
# Builds the core project and summarizes compiler errors: errs.sh [project] -> /tmp/errs.txt (unique errors)
export PATH=/root/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
cd "$(dirname "$0")/.."
P=${1:-src/System.Windows.Forms}
dotnet build "$P" -v q -clp:NoSummary 2>&1 | grep -E ": error " | sed -E 's# \[/[^]]*\]$##; s#^.*/src/[^/]+/##' | sort -u > /tmp/errs.txt
echo "errors: $(wc -l < /tmp/errs.txt)"
echo "missing types:"; grep -oE "CS0246: The type or namespace name '[A-Za-z0-9_]+'" /tmp/errs.txt | awk -F"'" '{print $2}' | sort | uniq -c | sort -rn | awk '{printf "%s(%s) ", $2, $1}'; echo
echo "missing names:"; grep -oE "CS0103: The name '[A-Za-z0-9_]+'" /tmp/errs.txt | awk -F"'" '{print $2}' | sort | uniq -c | sort -rn | awk '{printf "%s(%s) ", $2, $1}'; echo
echo "by file:"; awk -F'(' '{print $1}' /tmp/errs.txt | sort | uniq -c | sort -rn | head -${TOPF:-15}
