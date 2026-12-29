# Read each image once per run

## Why
A mail merge renders one template for many records. Today every document reads its images from the asset provider again, and twice: once to
check them (`DocumentTemplate.ValidateImages`) and once to draw them (`DocumentResources.LoadImage`). A run of 1,000 invoices reads and
decodes the same logo 2,000 times, and when somebody replaces the file halfway, the documents of one run have different logos.

A profile after [more-documents-per-second](../archive/2026-12-29-more-documents-per-second/proposal.md) also shows what is left to allocate:

| | Invoice | Report | Table |
|---|---:|---:|---:|
| Allocated per render | 254 KB | 6.2 MB | 129 MB |
| Of which `Word[]`: line breaking's lists, new for every paragraph and cell | 6% | 29% | 12% |
| Time spent checking images | 8% | - | - |

## What Changes
**1.5.1, without new API:**

1. **One read per document.** The check and the drawing use the same bytes.
2. **One read per run in `netpdf template render`.** An image that the template names is read, checked and decoded for the first document that uses it. The images
   are released when the run ends.
3. **Line breaking reuses its lists** within a render (report, table).
4. **No LINQ or closures per table cell and row** (table).

**1.6.0, with one new method:**

5. **`RenderAll`** gives an application the same run:

```csharp
foreach (var document in template.RenderAll(invoices, invoice => new RenderSettings { RecordId = invoice.Number }))
{
    await Send(document.Pdf);
}
```

Steps 3 and 4 follow the rules of more-documents-per-second: the same bytes, measured and committed by themselves, a lower limit in
`AllocationTests`, and left out when they gain less than 3% for every document.

## Result of 1.5.1
| Allocated per render | Before | 1. and 2. Images | 3. Lists | 4. Cells |
|---|---:|---:|---:|---:|
| Invoice | 254 KB | 253 KB | 230 KB | 218 KB |
| Report | 6.2 MB | 6.2 MB | 4.0 MB | 3.7 MB |
| Table | 129 MB | 129 MB | 91 MB | 75 MB |

Version 1.5.0 and this one in turns, server collector: 830 to 894 reports per second before and 1,229 to 1,404 after on 24 threads, and 18
tables before and 30 to 33 after on 12 threads.

## Decisions
- **A run ends, a template doesn't.** The images are kept for the run and not with the `DocumentTemplate`, which a server keeps for days.
  So a new logo is used by the next run, no memory stays behind, and a provider that gives each tenant another logo keeps working.
- **`RenderAll` is lazy and in order.** It renders a document when the loop asks for it, so a run of 10,000 doesn't hold 10,000 PDFs. The
  images are released when the loop ends, stops early or fails.
- **Not `async`:** rendering waits for nothing. `RenderAsync` is only asynchronous where it writes to the stream.
- **Settings per record**, as a function: the record identifier and the attachments differ per document.
- **The first record that fails ends the run**, with an exception that names it. Documents already given stay valid.
- **Only images the template names are kept** (`logo.png`), so what a run holds doesn't depend on the number of records, and there is no limit or
  eviction to choose. A path with a placeholder (`{{ photo }}`, `logos/{{ brand }}.png`) usually differs per record: it is read once per
  document. The compiler already marks those (`ImagePathFromData`).
- **`netpdf template render` still reads an image from the data twice.** It checks every record before it writes anything, so a bad record leaves no
  partial batch. Holding those images from the check to the drawing would hold the photos of all records at once. `RenderAll` checks and
  draws one record after the other, so it reads them once.

## Not in this change
- Keeping an image that several records name, such as one of five brands' logos. An application's own asset provider can keep those files.
- `Render` in a loop still reads the images for every call: the library can't know that another call follows.
- Rendering a run in parallel. An application can divide its records over several runs.
- Keeping font subsets between documents. They take about 48% of an invoice's time, but can only be used again for exactly the same characters.
  Of 2,000 invoices to made-up customers (names and addresses from short lists), 82% of the subsets were the same as an earlier one: worth a
  change of its own, measured with real names first.

## Impact
- **Breaking:** no. Templates, output bytes, CLI options, dependencies, targets, trimming: no change.
- **Version:** steps 1 to 4 are a patch (1.5.1), step 5 is new public API and so a minor version (1.6.0).
- **Visible:** an image replaced during a `netpdf` run is used from the next run on.
