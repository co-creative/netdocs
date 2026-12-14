#!/usr/bin/env bash
# Builds the documentation site (specs/documentation-site): renders every example with the CLI into
# <output>/examples, then builds the pages from docs/ with Net.Code.Pdf.Site, which checks every link, including the
# links to the rendered PDFs. Fails when a render or a link fails. Usage, from the repository root:
#
#   tools/build-site.sh [output folder, default _site]
set -euo pipefail

output="${1:-_site}"
examples="$output/examples"
rm -rf "$examples"
mkdir -p "$examples"

dotnet build Net.Code.Pdf/Net.Code.Pdf.csproj -c Release -v q -nologo
netpdf() { dotnet run --no-build --project Net.Code.Pdf/Net.Code.Pdf.csproj -c Release -- "$@"; }

netpdf template render --template example/invoices/templates/invoice.md \
  --data example/invoices/data/invoices.batch.json --output "$examples/invoices" --name "{invoiceNo}.pdf"
netpdf template render --template example/fiscal-certifications/templates/fiscal-certificate.md \
  --data example/fiscal-certifications/data/certificates.batch.json --output "$examples/fiscal-certifications" \
  --name "{certificateNumber}.pdf"
dotnet run example/archiving/render-pdfa.cs -- "$examples/archiving"
for font in lato helvetica times courier; do
  netpdf template render --template "example/typography/templates/typography-$font.md" \
    --data example/typography/data/sample.json --output "$examples/typography/typography-$font.pdf"
done

dotnet run --project Net.Code.Pdf.Site/Net.Code.Pdf.Site.csproj -c Release -- docs "$output" --keep examples
