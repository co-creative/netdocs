# CLI reference

`netpdf` renders templates from JSON files, and splits and merges PDFs. Every command returns exit code 0 on
success and 1 on failure, with the message on stderr. `--help` on any command lists its options. For worked
commands, see the [CLI examples](templating/cli-examples.md).

The CLI isn't published as a package yet: run it from a clone of the repository with
`dotnet run --project Net.Code.Pdf -- <command>` (see [install](INSTALL.md#the-command-line-tool)).

## Template render, validate, explain, schema, layout, check and snapshot

`netpdf template render` renders one PDF per record:

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template (`.md` or `.markdown`). Required. |
| `--data <file>` | A JSON array of records, or `-` to read it from standard input. Required. |
| `--output <path>` | The PDF file for one record, or the output directory for several. Required. |
| `--name <pattern>` | The file name pattern for several records, with fields of the record: `"{invoiceNo}.pdf"`. Required with several records. |
| `--assets <dir>` | The folder that image paths taken from the data must stay inside. Default: the template's folder. |
| `--conformance <level>` | `pdfa-2b`, `pdfa-3b` or `none`, for every output; overrides the template's `conformance`. |
| `--force` | Replace output files that already exist. |
| `--report <path>` | Also write each PDF's [layout report](templating/layout-report.md) (JSON): the report file for one record, or a directory for several, with one `<name>.layout.json` per PDF (`INV-1.pdf` gives `INV-1.layout.json`). |
| `--check` | First run the template's [checks](templating/template-format.md#checks) on every record (see [Template check](#template-check)); when one fails, render nothing and return 1 with the failures on stderr. |

The reports are outputs like the PDFs: an existing report is replaced only with `--force` (otherwise nothing is
written), and they are written all or nothing together with the PDFs. The PDFs are the same with or without
`--report`.

When the template has [warnings](templating/template-format.md#warnings) (text that parses but probably doesn't mean
what it looks like), `render` prints them on stderr once, however many records it renders, and renders as usual:
`Warning: quote.md line 4: SETEXT_HEADING ...`.

`netpdf template validate` checks a template without writing anything:

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | Optional sample data (a JSON array, or `-` for standard input): also checks every record. |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | Also checks that the template can be rendered as `pdfa-2b` or `pdfa-3b`. |
| `--warnings-as-errors` | Fails (exit code 1) when the template has warnings. |

After "Template is valid." it lists the template's warnings, each with its line and code, and still returns 0;
with `--warnings-as-errors` a warning fails the command, on stderr. When the template has errors, the warnings
follow them.

`netpdf template explain --template <file>` shows how the body was read: one line per block with its template
line, its kind indented by nesting (heading with its level, paragraph, list with its type, items and tight or
loose, item, quote, code block, thematic break, image, table with its columns and rows, and each directive with its
attributes), and the codes of its warnings; then the warnings. A template that doesn't parse returns 1 with the
error.

```text
 4  heading 1      Quote {{ number }}
 6  paragraph      warning UNDEFINED_REFERENCE
 8  list           bullet, 2 items, tight
 8    item
 8      paragraph
13  :::table       rowsFrom=lines, 2 columns, 1 row
19  :::if          condition=paid
20    heading 2    Total due  warning SETEXT_HEADING

Warnings (2):
- line 6: UNDEFINED_REFERENCE '[note]' prints as text: ...
- line 21: SETEXT_HEADING The '---' line directly under 'Total due' makes it a level-2 heading; ...
```

`netpdf template schema` writes the JSON Schema (draft 2020-12) of the template's data, for whoever produces the
JSON: declared in the template's [data section](templating/template-format.md#data-declaration), or, without one,
inferred from the fields the template uses.

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--output <file>` | The schema file. Default: standard output. |
| `--force` | Replace the output file when it already exists. |
| `--record` | Write the schema of one record instead of the data file (a JSON array of records). |

```text
netpdf template schema --template invoice.md --output invoice.schema.json
```

With a data section, `render` and `validate` check every record against it before binding, and report all problems
of a record at once, each with the path of its value (`'items[1].amount' should be a number, but is the string
"ten"`).

The data is always a JSON array: one record gives one file, several give a directory of files named with `--name`.
Two records whose names differ only in case
(`INV-1.pdf` and `inv-1.pdf`) are a duplicate on every OS, also on Linux: the command fails before writing
anything, so a batch never depends on the file system's case rules, stays portable to Windows and macOS, and can't
overwrite one of its own outputs on a case-insensitive file system.
Image and font paths written in the template resolve against the template's directory and may leave it
(`../assets/logo.png`). An image path that comes from the data (`path="{{ logo }}"`) must stay inside the asset
root, by default the template's directory; `--assets <dir>` (on `template render` and `template validate`) chooses
another root, such as the parent of `templates/`. A data path that escapes it (`..`, an absolute path, a drive
letter, a UNC path, a symbolic link pointing outside) fails validation naming the record and the path, so the data
can't read arbitrary files. `data:` URIs are unaffected.

### Template layout

`netpdf template layout` prints the [layout report](templating/layout-report.md) of one record to standard output,
without writing a PDF or any file: per page the blocks with their kind, box, template line, data paths and text, and
the layout events (overflow, page breaks, repeated table headers, widows and orphans).

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | A JSON array of records, or `-` for standard input. Required. |
| `--index <n>` | The record to lay out, counted from 0. Default: 0, the first. |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | As for `render`: lays out for that level. |

```text
netpdf template layout --template invoice.md --data invoices.json --index 1 > invoice-2.layout.json
```

An index outside the data, or a record that doesn't render, returns 1 with the message on stderr.

### Template check

`netpdf template check` runs the template's [checks](templating/template-format.md#checks) (its `checks:` front
matter) on every record of the data, on the record's layout, without writing a PDF or any file.

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | A JSON array of records, or `-` for standard input. Required. |
| `--format <format>` | `text` (the default): one line per failed check, then a summary; `json`: the results as JSON. |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | As for `render`: lays out for that level. |

The results are the command's output, on stdout; it returns 0 when no check fails and 1 when one does. Errors that
stop it (a file it can't read, a template or record that doesn't parse or bind) go to stderr and return 1 too. A
template without checks prints so and returns 0. Records are numbered from 1, as in other messages; a failure names
the page, template line and data path where they apply:

```text
netpdf template check --template invoice.md --data invoices.json
record 3, check "fits one page": 2 pages, max 1 (page 2, line 46)
record 5, check "no layout problems": OVERFLOW: A word is broken because it doesn't fit its table column (page 1, line 52, customer.name); and 1 more
12 record(s): 57 check(s) passed, 2 failed, 1 skipped.
```

With `--format json` it prints one object (`checkVersion` rises with every breaking change of this format; new
properties may be added without one):

```json
{
  "checkVersion": 1,
  "template": "invoice.md",
  "records": [
    {
      "index": 2,
      "record": null,
      "pages": 2,
      "passed": false,
      "results": [
        {
          "name": "fits one page",
          "kind": "pages",
          "line": 41,
          "outcome": "failed",
          "message": "2 pages, max 1 (page 2, line 46)",
          "failures": [
            { "page": 2, "line": 46, "dataPath": null, "message": "2 pages, max 1" }
          ]
        }
      ]
    }
  ],
  "summary": { "records": 12, "checks": 60, "passed": 57, "failed": 2, "skipped": 1 }
}
```

Each record has its `index` in the data (from 0, as `template layout --index` takes it), its `record` identifier
(`null` from the CLI), its number of `pages`, whether it `passed`, and one result per check in template order:
`name` (its `name:` or its kind), `kind` (`pages`, `onPage`, `shown`, `noEvents`, `allFieldsShown`), the check's
`line`, `outcome` (`passed`, `failed` or `skipped`), `message` (for a failed check the first failure with where it
is, for a skipped one why; `null` when passed) and `failures`, each with `page`, `line` and `dataPath` (`null` where
they don't apply) and `message`. The summary counts records and the checks over all of them.

`template render` doesn't run the checks, so rendering stays as fast as it was; `render --check` runs them first.

### Template snapshot

`netpdf template snapshot` renders every record's pages as SVG and compares them, byte for byte, with the approved
pages in a folder (see [Reviewing changes](templating/reviewing.md)). Each page is a file
`<name>.page-<n>.svg`, with the record's name from `--name` as `render` names its PDFs (without `.pdf`).

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | A JSON array of records, or `-` for standard input. Required. |
| `--approved <dir>` | The folder of the approved pages. The received pages and `review.html` are written there too. Required. |
| `--name <pattern>` | The name pattern, with fields of the record: `"{invoiceNo}"`. Required with several records; for one record the default is the template's file name (`invoice.md` gives `invoice.page-1.svg`). |
| `--approve` | Make the current pages the approved ones (see below). |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | As for `render`: renders for that level. |

Each page is `unchanged` (the same bytes as its approved page), `changed`, `added` (no approved page of that name)
or `removed` (an approved page of the record past its last page). The command prints one line per page that is not
unchanged, then a summary, on stdout:

```text
netpdf template snapshot --template invoice.md --data invoices.json --approved snapshots --name "{invoiceNo}"
changed   INV-2026-001.page-1.svg
added     INV-2026-001.page-2.svg
3 page(s): 1 unchanged, 1 changed, 1 added, 0 removed.
Review: /home/me/invoices/snapshots/review.html
```

It returns 0 when every page is unchanged and 1 otherwise. For each changed or added page it writes
`<name>.page-<n>.received.svg` next to the approved one, and it writes `review.html`: approved and received pages
side by side, an overlay that shows the differences, the layout events of each changed page, added and removed
pages, and the unchanged pages folded. When nothing changed it writes nothing. Errors that stop it (a file it can't
read, a template or record that doesn't render, several records without `--name`) go to stderr and return 1.

With `--approve` the command writes the changed and added pages as the approved ones, deletes the removed ones,
deletes the received pages and `review.html`, and returns 0. It renders the pages again for that, so it approves
what the template renders now.

`snapshot` only touches files of the names it renders, so one folder can hold the pages of several runs, but each
run then writes the same `review.html`: give each template and data file its own folder.

## Outputs

`merge`, `split`, `template render` and `template snapshot` write their outputs all or nothing:

- Every output is first written to a temporary file next to it. The files are moved into place only when all of
  them are complete.
- An existing file is replaced only with `--force`. This also holds for a file that appears while the command runs:
  the command then fails (exit code 1) and leaves that file as it is. Two exceptions, without `--force`:
  `template snapshot` replaces its own working files (`*.received.svg` and `review.html`) on every run, and
  `template snapshot --approve` replaces and deletes approved pages, because that is what it is for. Without
  `--approve`, `snapshot` never changes an approved page.
- If a move fails halfway, the outputs already moved are removed and the files they replaced are restored. With
  `--force` an existing output is first moved aside to a backup next to it, which is deleted after a successful commit.
- On failure, the temporary files and the directories the command created are removed. A directory that is not
  empty stays.
- Ctrl+C (or SIGTERM) is checked before every input, page, range, record and laid-out block and before the files are
  moved into place, not in the middle of one step: writing out one finished PDF can't be interrupted. The command then
  cleans up the same way, writes `Cancelled.` to stderr and returns 1, and the process waits for that however long the
  current step takes. Once the moves have started they run to the end. A second Ctrl+C ends the process at once.
- The cleanup is best effort and not crash-safe. If the process is killed (a second Ctrl+C, `kill -9`, closing the
  console window), temporary files (`.<name>.<id>.tmp`) can remain. If that happens while the files are being moved,
  or a restore itself fails, a backup file (`.<name>.<id>.bak`) can remain next to the output.

## Split and merge

`merge <inputs...> --output <file> [--force]` joins two or more PDFs, in the order given, into one file. An output
without an extension gets `.pdf`; another extension is an error. The output can't be one of the inputs, even with
`--force`. A token starting with `-` before `--` is an unknown option (so a misspelled `--outptu` isn't taken for a
file name); inputs whose names start with `-` go after `--`: `merge --output all.pdf -- -draft.pdf report.pdf`.

`split <input> --ranges <ranges> [--output <file>] [--suffixes <list>] [--force]` writes one PDF per range:

- `--ranges` is a comma-separated list of ranges, each one of `N` (one page), `N-M` (pages N to M), `-M` (pages 1
  to M), `N-` (page N to the last page) or `-` (every page). Page numbers are ASCII digits, starting at 1, without a
  sign; spaces around numbers and commas are ignored. Ranges may not overlap and must lie within the document. The
  outputs follow the order of the ranges, so `5-,1-4` puts the last pages in the first file.
- Output names are `<base>.<suffix>.pdf` in the directory of `--output` (default: next to the input), where `<base>`
  is the file name of `--output` without its extension (default: the input's name). Without `--suffixes` the suffixes
  are the range numbers `1`, `2`, ...: `split report.pdf --ranges 1-2,3-` writes `report.1.pdf` and `report.2.pdf`.
- `--suffixes` is a comma-separated list with one suffix per range, for example `--ranges 1,2- --suffixes
  cover,body` gives `report.cover.pdf` and `report.body.pdf`. Suffixes must be non-empty and unique (ignoring case);
  invalid file name characters become `_` and trailing dots and spaces are removed.
- `--output`, when given, must end in `.pdf` or have no extension.

Neither command replaces an existing file without `--force`; see [outputs](#outputs).
