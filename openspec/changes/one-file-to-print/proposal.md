# One file to print

## Why
A mail merge that is printed goes to the printer as one file, not as 500. Today that takes two steps: render every document, then join them
with `netpdf merge` or another tool. For 500 one-page invoices of the example, with two customers:

| | Size | Fonts | Logos | Time |
|---|---:|---:|---:|---:|
| `template render`, then `merge` of 1.5.1 | 10.1 MB | 1,000 | 500 | about 6 s |
| The same with the `merge` that writes identical objects once (1.6.0) | 1.7 MB | 122 | 1 | about 4.3 s |
| One file written by the library | 0.7 MB | 2 | 1 | about 1 s |

10,000 of these invoices in one file take 5 s and 350 MB of memory, for a PDF of 14 MB.

Joining can only share what is identical. A font subset depends on the characters of a document, so with more customers more of them stay.

An application that uses only the library can't join PDFs at all. And on a double-sided printer, an invoice of one or three pages puts the next customer's first page
on its back.

## What changes
**`DocumentTemplate.RenderMerged`** renders all records into one PDF:

```csharp
byte[] pdf = template.RenderMerged(
    invoices,
    invoice => new RenderSettings { RecordId = invoice.Number },
    new MergeSettings { DoubleSided = true });
```

**`netpdf template render --merged`** does the same. `--output` is then the file:

```bash
netpdf template render --template invoice.md --data invoices.json --merged --double-sided --output print.pdf
```

- Every document starts on a new page and keeps its own page numbers ("Page 1 of 2"), header and footer.
- `DoubleSided` adds an empty page after a document with an odd number of pages, so the next one starts on the front of a sheet. The last
  document gets none.
- Each font and each image is in the file once.

## Decisions
- **A file for the printer, not an archive.** It has no PDF/A, PDF/UA, tags, bookmarks, attachments or clickable links, also when the template asks
  for them: those belong to one customer's document. The pages look the same as those of the separate PDFs. Settings that ask for one of them
  explicitly are an error, so nobody thinks they have an archive file.
- **One subset per font for the whole file.** The painter draws all documents with one PDF writer and writes the fonts at the end. So the
  subsetting that takes about half of an invoice's time happens once per file.
- **All or nothing.** A record that fails ends the call with an exception that names it, and there is no file. The PDF is built in memory, as
  for one document; the layout of a document is released once its pages are written.
- **`MergeSettings` is separate from `RenderSettings`:** the creation date and double-sided printing belong to the file, the culture and the record
  identifier to a record.
- **No records is an error:** a PDF needs a page.
- **Separate PDFs as well as the print file** takes two calls, `RenderAll` and `RenderMerged`. Usually those are different customers: some get e-mail,
  others get paper.

## Not in this change
- Different templates in one file, or an existing PDF between the documents (terms and conditions): `netpdf merge` joins those.
- Splitting a large run into several print files: the application divides its records.
- Marks for a folding or inserting machine, and PDF/X.
- The MCP server: an agent reviews documents, it doesn't send them to the printer.

## Impact
- **Breaking:** no. `RenderAll`, `Render` and `template render` without `--merged` don't change, and neither do their bytes.
- **API:** `RenderMerged<T>` and the record `MergeSettings` (`DoubleSided`, `CreationDate`). A minor version: 1.6.0, together with `RenderAll`.
- **CLI:** `--merged` and `--double-sided` (only with `--merged`). `--name` and `--report` can't be combined with `--merged`. The rule "several records
  give a directory" stays for every call without it.
- **Template format, dependencies, targets, trimming:** no change.
