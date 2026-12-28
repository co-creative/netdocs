#!/usr/bin/env bash
# Shows that a change to the library doesn't change its output: renders about 3,000 documents (the examples with their
# data, edge cases and many page heights, and stress.md) with the library as it is now and as it was at a baseline, and
# compares the PDFs, layout reports, SVG pages and errors byte by byte. For a refactoring; not run in CI. From the
# repository root:
#
#   bash tools/compare-output/compare.sh [baseline]     # a tag or commit; default: the latest release
#
# The results (old.txt, new.txt) and the baseline's build stay in the temporary folder, for a look and for the next run.
# Exit code 0 when everything is identical, 1 when something differs. It complements the tests and doesn't replace them:
# to see whether it covers the code you change, put a bug in there first.
set -euo pipefail
cd "$(dirname "$0")/../.."
tool=tools/compare-output

baseline=${1:-$(git describe --tags --abbrev=0 --match 'v*')}
commit=$(git rev-parse --verify --quiet "$baseline^{commit}") || { echo "'$baseline' is no tag or commit here." >&2; exit 1; }
work="${TMPDIR:-/tmp}/netdocs-compare-output/$commit"
mkdir -p "$work/source" "$work/new"

build() { # <folder of the repository> <output>
  local log="$2.log"
  dotnet build "$1/Net.Code.Pdf.Templating" -c Release -f net11.0 -o "$2" > "$log" 2>&1 || { grep -E 'error' "$log" | sort -u | head >&2; exit 1; }
}

echo "Baseline: $baseline (${commit:0:7})"
if [ ! -f "$work/built" ]; then
  git archive "$commit" | tar -x -C "$work/source"
  build "$work/source" "$work/old-library" && touch "$work/built" & old=$!
else
  true & old=$!
fi
build . "$work/new-library" & new=$!
wait "$old"
wait "$new"

COMPARE_LIBRARY="$work/old-library/Net.Code.Pdf.Templating.dll" dotnet build "$tool" -c Release -o "$work/old" > "$work/tool.log" 2>&1 ||
  { grep -E 'error' "$work/tool.log" | sort -u | head >&2; exit 1; }
cp -r "$work/old/." "$work/new/"
cp "$work/new-library/Net.Code.Pdf.Templating.dll" "$work/new/"

# What the baseline doesn't know can't be compared: stress-new.md counts once the baseline has it too.
recent=()
if [ -f "$work/source/$tool/stress-new.md" ]; then recent=("$tool/stress-new.md"); fi

dotnet "$work/old/CompareOutput.dll" . "$tool/stress.md" "$work/old.txt" "${recent[@]}" & old=$!
dotnet "$work/new/CompareOutput.dll" . "$tool/stress.md" "$work/new.txt" "${recent[@]}" & new=$!
wait "$old"
wait "$new"

echo "$(wc -l < "$work/new.txt") documents, of which $(grep -c ' => error ' "$work/new.txt" || true) with an error"
if cmp -s "$work/old.txt" "$work/new.txt"; then
  echo "IDENTICAL"
  exit 0
fi

diff "$work/old.txt" "$work/new.txt" > "$work/diff.txt" || true
echo "$(grep -c '^>' "$work/diff.txt" || true) DIFFER; the first ones (< baseline, > now):"
grep '^[<>]' "$work/diff.txt" | sort -s -t'=' -k1.3,1 | head -20
echo "All of them: $work/diff.txt"
exit 1
