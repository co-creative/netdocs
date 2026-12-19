param(
    [string] $Output = '_site'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Resolve paths from the repository root, even when invoked from another directory.
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    function Invoke-DotNet {
        & dotnet @args
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet failed with exit code $LASTEXITCODE"
        }
    }

    function Invoke-NetPdf {
        Invoke-DotNet run --no-build --project Net.Code.Pdf/Net.Code.Pdf.csproj -c Release -- @args
    }

    $outputPath = if ([System.IO.Path]::IsPathRooted($Output)) {
        [System.IO.Path]::GetFullPath($Output)
    } else {
        [System.IO.Path]::GetFullPath((Join-Path $repo $Output))
    }
    $examples = Join-Path $outputPath 'examples'
    $playground = Join-Path $outputPath 'playground'
    if (Test-Path -LiteralPath $examples) { Remove-Item -LiteralPath $examples -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $examples | Out-Null

    Invoke-DotNet build Net.Code.Pdf/Net.Code.Pdf.csproj -c Release -v q -nologo
    Invoke-NetPdf template render --template example/invoices/templates/invoice.md --data example/invoices/data/invoices.batch.json --output (Join-Path $examples 'invoices') --name '{invoiceNo}.pdf'
    Invoke-DotNet run example/archiving/render-pdfa.cs -- (Join-Path $examples 'archiving')

    $renders = @(
        @('letterhead', 'letterhead', 'letter', 'letter.pdf'),
        @('markdown', 'release-note', 'release', 'release-note.pdf'),
        @('accessible', 'notice', 'notice', 'notice.pdf'),
        @('helix-labs', 'release-notes', 'release-notes', 'release-notes.pdf'),
        @('helix-labs', 'quote', 'quote', 'quote.pdf'),
        @('aurora-studio', 'proposal', 'proposal', 'proposal.pdf'),
        @('aurora-studio', 'invoice', 'invoice', 'invoice.pdf'),
        @('maison-verte', 'menu', 'menu', 'menu.pdf'),
        @('van-dam-advocaten', 'letter', 'letter', 'letter.pdf'),
        @('van-dam-advocaten', 'fee-note', 'fee-note', 'fee-note.pdf')
    )
    foreach ($render in $renders) {
        $folder, $template, $data, $file = $render
        Invoke-NetPdf template render --template "example/$folder/templates/$template.md" --data "example/$folder/data/$data.json" --output (Join-Path (Join-Path $examples $folder) $file)
    }
    Invoke-NetPdf template render --template example/maison-verte/templates/invitation.md --data example/maison-verte/data/invitation.json --output (Join-Path $examples 'maison-verte') --name 'invitation-{id}.pdf'
    foreach ($font in @('lato', 'helvetica', 'times', 'courier')) {
        Invoke-NetPdf template render --template "example/typography/templates/typography-$font.md" --data example/typography/data/sample.json --output (Join-Path $examples "typography/typography-$font.pdf")
    }

    $publish = Join-Path ([System.IO.Path]::GetTempPath()) ("netpdf-site-" + [guid]::NewGuid().ToString('N'))
    try {
        Invoke-DotNet publish Net.Code.Pdf.Playground/Net.Code.Pdf.Playground.csproj -c Release -v q -nologo --output $publish
        if (Test-Path -LiteralPath $playground) { Remove-Item -LiteralPath $playground -Recurse -Force }
        Move-Item -LiteralPath (Join-Path $publish 'wwwroot') -Destination $playground
    }
    finally {
        if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
    }

    Invoke-DotNet run --project Net.Code.Pdf.Site/Net.Code.Pdf.Site.csproj -c Release -- docs $outputPath --keep examples --keep playground
}
finally {
    Pop-Location
}
