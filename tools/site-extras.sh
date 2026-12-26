#!/usr/bin/env bash
# The part of the documentation site that kit site doesn't build (specs/documentation-site): renders every example with
# the CLI into <output>/examples, which the site's pages link to and its link check covers (kit.json site.keep). kit
# site runs it after publishing the playground and before building the pages; a failing render fails the site. Usage,
# from the repository root:
#
#   tools/site-extras.sh <output folder>
set -euo pipefail

output="${1:?usage: tools/site-extras.sh <output folder>}"
examples="$output/examples"
rm -rf "$examples"
mkdir -p "$examples"

dotnet build Net.Code.Pdf/Net.Code.Pdf.csproj -c Release -v q -nologo
netpdf() { dotnet run --no-build --project Net.Code.Pdf/Net.Code.Pdf.csproj -c Release -- "$@"; }

netpdf template render --template example/invoices/templates/invoice.md \
  --data example/invoices/data/invoices.batch.json --output "$examples/invoices" --name "{invoiceNo}.pdf"
dotnet run example/archiving/render-pdfa.cs -- "$examples/archiving"
netpdf template render --template example/letterhead/templates/letterhead.md \
  --data example/letterhead/data/letter.json --output "$examples/letterhead/letter.pdf"
netpdf template render --template example/markdown/templates/release-note.md \
  --data example/markdown/data/release.json --output "$examples/markdown/release-note.pdf"
netpdf template render --template example/accessible/templates/notice.md \
  --data example/accessible/data/notice.json --output "$examples/accessible/notice.pdf"
netpdf template render --template example/helix-labs/templates/release-notes.md \
  --data example/helix-labs/data/release-notes.json --output "$examples/helix-labs/release-notes.pdf"
netpdf template render --template example/helix-labs/templates/quote.md \
  --data example/helix-labs/data/quote.json --output "$examples/helix-labs/quote.pdf"
netpdf template render --template example/aurora-studio/templates/proposal.md \
  --data example/aurora-studio/data/proposal.json --output "$examples/aurora-studio/proposal.pdf"
netpdf template render --template example/aurora-studio/templates/invoice.md \
  --data example/aurora-studio/data/invoice.json --output "$examples/aurora-studio/invoice.pdf"
netpdf template render --template example/maison-verte/templates/menu.md \
  --data example/maison-verte/data/menu.json --output "$examples/maison-verte/menu.pdf"
netpdf template render --template example/maison-verte/templates/invitation.md \
  --data example/maison-verte/data/invitation.json --output "$examples/maison-verte" --name "invitation-{id}.pdf"
netpdf template render --template example/van-dam-advocaten/templates/letter.md \
  --data example/van-dam-advocaten/data/letter.json --output "$examples/van-dam-advocaten/letter.pdf"
netpdf template render --template example/van-dam-advocaten/templates/fee-note.md \
  --data example/van-dam-advocaten/data/fee-note.json --output "$examples/van-dam-advocaten/fee-note.pdf"
for font in lato helvetica times courier; do
  netpdf template render --template "example/typography/templates/typography-$font.md" \
    --data example/typography/data/sample.json --output "$examples/typography/typography-$font.pdf"
done
netpdf template render --template example/book/templates/book.md \
  --data example/book/data/book.json --output "$examples/book/book.pdf"
netpdf template render --template example/booklet/templates/booklet.md \
  --data example/booklet/data/booklet.json --output "$examples/booklet/booklet.pdf"
