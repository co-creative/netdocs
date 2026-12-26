#!/usr/bin/env bash
# Compares the examples' pages with their approved snapshots (specs/page-snapshots); exit code 1 on any difference.
# Pass --approve to approve the current pages after reviewing them (review.html in each snapshots folder).
# Usage (from the repository root): tools/snapshot-examples.sh [--approve] [extra dotnet run options, e.g. -c Release --no-build]
set -uo pipefail

approve=()
if [ "${1:-}" = "--approve" ]; then
  approve=(--approve)
  shift
fi

# template | data | approved folder | name pattern (empty: the template's name)
examples=(
  "example/invoices/templates/invoice.md|example/invoices/data/invoices.batch.json|example/invoices/snapshots/batch|{invoiceNo}"
  "example/invoices/templates/invoice.md|example/invoices/data/invoices.single.json|example/invoices/snapshots/single|"
  "example/letterhead/templates/letterhead.md|example/letterhead/data/letter.json|example/letterhead/snapshots|"
  "example/markdown/templates/release-note.md|example/markdown/data/release.json|example/markdown/snapshots|"
  "example/accessible/templates/notice.md|example/accessible/data/notice.json|example/accessible/snapshots|"
  "example/typography/templates/typography-lato.md|example/typography/data/sample.json|example/typography/snapshots/lato|"
  "example/typography/templates/typography-helvetica.md|example/typography/data/sample.json|example/typography/snapshots/helvetica|"
  "example/typography/templates/typography-times.md|example/typography/data/sample.json|example/typography/snapshots/times|"
  "example/typography/templates/typography-courier.md|example/typography/data/sample.json|example/typography/snapshots/courier|"
  "example/helix-labs/templates/release-notes.md|example/helix-labs/data/release-notes.json|example/helix-labs/snapshots/release-notes|"
  "example/helix-labs/templates/quote.md|example/helix-labs/data/quote.json|example/helix-labs/snapshots/quote|"
  "example/aurora-studio/templates/proposal.md|example/aurora-studio/data/proposal.json|example/aurora-studio/snapshots/proposal|"
  "example/aurora-studio/templates/invoice.md|example/aurora-studio/data/invoice.json|example/aurora-studio/snapshots/invoice|"
  "example/maison-verte/templates/menu.md|example/maison-verte/data/menu.json|example/maison-verte/snapshots/menu|"
  "example/maison-verte/templates/invitation.md|example/maison-verte/data/invitation.json|example/maison-verte/snapshots/invitation|invitation-{id}"
  "example/van-dam-advocaten/templates/letter.md|example/van-dam-advocaten/data/letter.json|example/van-dam-advocaten/snapshots/letter|"
  "example/van-dam-advocaten/templates/fee-note.md|example/van-dam-advocaten/data/fee-note.json|example/van-dam-advocaten/snapshots/fee-note|"
  "example/book/templates/book.md|example/book/data/book.json|example/book/snapshots|"
  "example/booklet/templates/booklet.md|example/booklet/data/booklet.json|example/booklet/snapshots|"
)

status=0
for example in "${examples[@]}"; do
  IFS='|' read -r template data approved name <<< "$example"
  echo "$template with $data"
  options=(template snapshot --template "$template" --data "$data" --approved "$approved")
  if [ -n "$name" ]; then
    options+=(--name "$name")
  fi
  dotnet run --project Net.Code.Pdf "$@" -- "${options[@]}" "${approve[@]}" || status=1
done

exit $status
