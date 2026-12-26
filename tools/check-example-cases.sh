#!/usr/bin/env bash
# specs/edge-case-records: runs 'netpdf template check --cases' on every example with checks, with the example's data as
# the base of the cases, and compares the cases that fail with the known limits recorded next to the template
# (<template>.known-cases.txt: one '<case> | <check>' or '<case> | invalid' per line, '#' comments). A new failure,
# or a known limit that no longer fails, fails the run: fix the template, or record (or remove) the limit with why.
#
#   tools/check-example-cases.sh [dotnet run options, e.g. -c Release --no-build]
set -euo pipefail
cd "$(dirname "$0")/.."

examples=(
  "example/invoices/templates/invoice.md example/invoices/data/invoices.single.json"
  "example/letterhead/templates/letterhead.md example/letterhead/data/letter.json"
  "example/helix-labs/templates/release-notes.md example/helix-labs/data/release-notes.json"
  "example/helix-labs/templates/quote.md example/helix-labs/data/quote.json"
  "example/aurora-studio/templates/proposal.md example/aurora-studio/data/proposal.json"
  "example/aurora-studio/templates/invoice.md example/aurora-studio/data/invoice.json"
  "example/maison-verte/templates/menu.md example/maison-verte/data/menu.json"
  "example/maison-verte/templates/invitation.md example/maison-verte/data/invitation.json"
  "example/van-dam-advocaten/templates/letter.md example/van-dam-advocaten/data/letter.json"
  "example/van-dam-advocaten/templates/fee-note.md example/van-dam-advocaten/data/fee-note.json"
  "example/book/templates/book.md example/book/data/book.json"
  "example/booklet/templates/booklet.md example/booklet/data/booklet.json"
)

status=0
for example in "${examples[@]}"; do
  read -r template data <<< "$example"
  known="${template%.md}.known-cases.txt"
  echo "$template: edge cases with $data as the base"
  # The command exits 1 when a case fails; what fails is compared below. Without its summary line it didn't run.
  output=$(dotnet run --project Net.Code.Pdf "$@" -- template check --template "$template" --data "$data" --cases | tr -d '\r' || true)
  if ! grep -q -E '^[0-9]+ case\(s\): ' <<< "$output"; then
    echo "$output"
    echo "::error::$template: 'template check --cases' didn't run to its summary."
    status=1
    continue
  fi
  actual=$(sed -n -E -e 's/^case "([^"]*)", check "([^"]*)":.*/\1 | \2/p' -e 's/^case "([^"]*)": invalid:.*/\1 | invalid/p' <<< "$output" \
    | LC_ALL=C sort -u || true)
  expected=""
  if [[ -f "$known" ]]; then
    expected=$(tr -d '\r' < "$known" | grep -v -E '^[[:space:]]*(#|$)' | LC_ALL=C sort -u || true)
  fi

  if ! diff <(printf '%s\n' "$expected") <(printf '%s\n' "$actual"); then
    echo "::error::$template: the failing edge cases differ from $known ('>' fails now but isn't recorded, '<' is recorded but passes now)."
    status=1
  fi
done

# A new example with checks must be added to the list above.
for template in $(grep -rl --include='*.md' '^checks:' example); do
  if ! printf '%s\n' "${examples[@]}" | grep -q "^$template "; then
    echo "::error::$template has checks but its edge cases aren't checked here; add it to the list."
    status=1
  fi
done

exit $status
