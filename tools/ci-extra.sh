#!/usr/bin/env bash
# The checks of this repository that the library kit's CI does not run; ci.yml and release.yml run it after the build
# and the tests (see RELEASING.md). Run it from the repository root after a Release build:
#
#   dotnet build Net.Code.Pdf.slnx -c Release && bash tools/ci-extra.sh
#
# The PDF/A and PDF/UA conformance check (veraPDF in Docker) is a workflow of its own: .github/workflows/conformance.yml.
set -euo pipefail
cd "$(dirname "$0")/.."

# The playground editor's preview logic.
node tools/playground-editor/preview.test.cjs

# specs/template-checks: every example with checks passes them on its data (exit code 1 on a failed check).
examples=(
  "example/invoices/templates/invoice.md example/invoices/data/invoices.batch.json"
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
for example in "${examples[@]}"; do
  read -r template data <<< "$example"
  echo "$template with $data"
  dotnet run --project Net.Code.Pdf -c Release --no-build -- template check --template "$template" --data "$data"
done
# A new example with checks must be added to the list above.
for template in $(grep -rl --include='*.md' '^checks:' example); do
  if ! printf '%s\n' "${examples[@]}" | grep -q "^$template "; then
    echo "::error::$template has checks but isn't checked here; add it to the list in tools/ci-extra.sh."
    exit 1
  fi
done

# specs/edge-case-records: the edge cases of every example with checks fail only where the example records a known
# limit (<template>.known-cases.txt next to the template).
tools/check-example-cases.sh -c Release --no-build

# specs/page-snapshots: every example's pages, as SVG, are byte-identical to its approved snapshots in
# example/<name>/snapshots/ (exit code 1 on a changed, added or removed page). CI never approves; on a difference, run
# the script yourself and open the review.html it writes in the snapshots folder.
tools/snapshot-examples.sh -c Release --no-build

# specs/package-release: the library's .NET 10 build renders the same bytes as its .NET 11 build, which the tests use.
net10=$(mktemp -d)
for example in "example/invoices/templates/invoice.md example/invoices/data/invoices.single.json" \
  "example/book/templates/book.md example/book/data/book.json"; do
  read -r template data <<< "$example"
  echo "$template on .NET 10"
  dotnet run tools/render-net10.cs -- "$template" "$data" "$net10/net10.pdf"
  dotnet run --project Net.Code.Pdf -c Release --no-build -- template render --template "$template" --data "$data" \
    --output "$net10/net11.pdf" --force
  if ! cmp "$net10/net10.pdf" "$net10/net11.pdf"; then
    echo "::error::$template doesn't render the same on .NET 10."
    exit 1
  fi
done
rm -rf "$net10"

# specs/pdf-writer and specs/package-release: the templating package writes PDFs itself, so its .nuspec lists no
# package dependency, and it declares the MIT licence.
packages=$(mktemp -d)
trap 'rm -rf "$packages"' EXIT
dotnet pack Net.Code.Pdf.Templating/Net.Code.Pdf.Templating.csproj -c Release --no-build -o "$packages" -v q -nologo
nuspec=$(unzip -p "$packages"/Net.Code.Pdf.Templating.*[0-9].nupkg '*.nuspec')
if echo "$nuspec" | grep -q '<dependency '; then
  echo "$nuspec"
  echo "::error::Net.Code.Pdf.Templating has a package dependency."
  exit 1
fi
if ! echo "$nuspec" | grep -q '<license type="expression">MIT</license>'; then
  echo "$nuspec"
  echo "::error::Net.Code.Pdf.Templating does not declare the MIT licence."
  exit 1
fi

for framework in net10.0 net11.0; do
  if ! unzip -Z1 "$packages"/Net.Code.Pdf.Templating.*[0-9].nupkg | grep -qx "lib/$framework/Net.Code.Pdf.Templating.dll"; then
    echo "::error::Net.Code.Pdf.Templating has no build for $framework."
    exit 1
  fi
done

# specs/package-release: the CLI's package is a tool that installs from a folder and runs, MIT, with the notices of
# what it contains and no package dependency.
dotnet pack Net.Code.Pdf/Net.Code.Pdf.csproj -c Release --no-build -o "$packages" -v q -nologo
tool=("$packages"/Net.Code.Pdf.Cli.*[0-9].nupkg)
nuspec=$(unzip -p "${tool[0]}" '*.nuspec')
if echo "$nuspec" | grep -q '<dependency ' || ! echo "$nuspec" | grep -q '<license type="expression">MIT</license>' ||
  ! echo "$nuspec" | grep -q '<packageType name="DotnetTool" />'; then
  echo "$nuspec"
  echo "::error::Net.Code.Pdf.Cli must be a .NET tool with the MIT licence and no package dependency."
  exit 1
fi
contents=$(unzip -Z1 "${tool[0]}")
for notice in THIRD-PARTY-NOTICES.txt ADOBE-CORE14-NOTICE.txt sRGB2014-LICENSE.txt ENTITIES-NOTICE.txt HYPHENATION-NOTICE.txt; do
  if ! grep -qx "$notice" <<< "$contents"; then
    echo "::error::Net.Code.Pdf.Cli doesn't contain $notice."
    exit 1
  fi
done
# A configuration of its own: the repository's maps package sources, which excludes a folder.
cat > "$packages/nuget.config" <<'CONFIG'
<configuration>
  <packageSources>
    <clear />
    <add key="packed" value="." />
  </packageSources>
</configuration>
CONFIG
version=$(dotnet msbuild Net.Code.Pdf/Net.Code.Pdf.csproj -getProperty:Version)
# NuGet's cache would keep an earlier build of the same version, so this install gets a cache of its own.
NUGET_PACKAGES="$packages/cache" dotnet tool install Net.Code.Pdf.Cli --version "$version" --tool-path "$packages/tool" \
  --configfile "$packages/nuget.config"
installed=$("$packages/tool/netpdf" --version)
if [ "${installed%%+*}" != "$version" ]; then
  echo "::error::The installed netpdf reports version '$installed', not '$version'."
  exit 1
fi
"$packages/tool/netpdf" template render --template example/invoices/templates/invoice.md \
  --data example/invoices/data/invoices.single.json --output "$packages/invoice.pdf"
test -s "$packages/invoice.pdf"
echo "tools/ci-extra.sh: every check passed."
