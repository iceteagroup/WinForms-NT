#!/usr/bin/env bash
# Reports the public API coverage against the .NET 10 Windows Forms surface (tools/api/PublicAPI.Shipped.txt).
cd "$(dirname "$0")/.."
export PATH=/root/.dotnet:$PATH DOTNET_NOLOGO=1
OUT=${1:-/tmp/api-status}
mkdir -p $OUT
dotnet build src/System.Windows.Forms -p:ApiCheck=true -p:RunAnalyzers=true --no-incremental -v q -clp:NoSummary 2>&1 > $OUT/build.log
grep -oE "warning RS0017: Symbol '[^']+'" $OUT/build.log | sed -E "s/warning RS0017: Symbol '//; s/'$//" | sort -u > $OUT/missing.txt
grep -oE "warning RS0016: Symbol '[^']+'" $OUT/build.log | sed -E "s/warning RS0016: Symbol '//; s/'$//" | sort -u > $OUT/extra.txt
total=$(grep -cv '^#' tools/api/PublicAPI.Shipped.txt)
missing=$(wc -l < $OUT/missing.txt)
echo "Public API entries: $total, missing: $missing ($(( (total - missing) * 100 / total ))% implemented), extra: $(wc -l < $OUT/extra.txt)"
echo "Missing by type (top 40):"
sed -E 's/^(static |virtual |override |abstract |const |readonly )*//; s/^([A-Za-z0-9_.]+)\.[A-Za-z0-9_<>]+(\(|\.get|\.set| ->| =).*/\1/' $OUT/missing.txt | sed -E 's/\.(get|set)$//' | sort | uniq -c | sort -rn | head -40
