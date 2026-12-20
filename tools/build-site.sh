#!/usr/bin/env bash
# Builds the documentation site (specs/documentation-site): renders every example with the CLI into
# <output>/examples, publishes the playground into <output>/playground, then builds the pages from docs/ with
# Net.Code.Pdf.Site, which checks every link, including the links to the rendered PDFs. Fails when a render, the
# publish or a link fails. Usage, from the repository root:
#
#   tools/build-site.sh [output folder, default _site]
set -euo pipefail

output="${1:-_site}"

# The latest version of Net.Code.Pdf.Templating on nuget.org, shown on the site and put in place of {{version}} in the pages.
# release.yml builds the site again once nuget.org serves a new version. SITE_VERSION overrides it (offline).
version="${SITE_VERSION:-$(curl -fsS --retry 3 https://api.nuget.org/v3-flatcontainer/net.code.pdf.templating/index.json | grep -o '"[^"]*"' | tail -1 | tr -d '"')}"
[ -n "$version" ] || { echo "No version of Net.Code.Pdf.Templating found on nuget.org." >&2; exit 1; }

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

# The playground (specs/playground): the Blazor WebAssembly app, published into <output>/playground. Its base href
# is relative, so it works under any path.
publish=$(mktemp -d)
dotnet publish Net.Code.Pdf.Playground/Net.Code.Pdf.Playground.csproj -c Release -v q -nologo --output "$publish"
rm -rf "$output/playground"
mv "$publish/wwwroot" "$output/playground"
rm -rf "$publish"

dotnet run --project Net.Code.Pdf.Site/Net.Code.Pdf.Site.csproj -c Release -- docs "$output" --keep examples --keep playground --version "$version"
