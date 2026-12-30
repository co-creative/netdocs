<!-- Generated from docs/CLI.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# The netpdf command

`netpdf` renders templates from JSON files, and splits and merges PDFs. Every command returns exit code 0 on
success and 1 on failure, with the message on stderr. `--help` on any command lists its options. For worked
commands, see the [command examples](https://co-creative.github.io/netdocs/CLI_EXAMPLES.md).

Install it with `dotnet tool install --global Net.Code.Pdf.Cli` (see
[install](INSTALL.md#the-netpdf-command)).

## Template render, validate, fix, explain, schema, cases, layout, check and snapshot

`netpdf template render` renders one PDF per record:

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template (`.md` or `.markdown`). Required. |
| `--data <file>` | A JSON array of records, or `-` to read it from standard input. Without it, one empty record (as `[{}]`): for a template without data, such as a book. |
| `--output <path>` | The PDF file for one record or with `--merged`, or the output directory for several records. Required. |
| `--name <pattern>` | The file name pattern for several records, with fields of the record: `"{invoiceNo}.pdf"` (or `"{{ invoiceNo }}.pdf"`, as in a template), or `"{$case}.pdf"` for [edge cases](#template-cases). Required with several records, except with `--merged`. |
| `--merged` | Render all records into [one PDF to print](LIBRARY_USAGE.md#one-pdf-to-print): `--output` is the file. It has no PDF/A, tags, links or bookmarks, so it can't be combined with `--conformance`, `--accessibility`, `--tagged`, `--report` or `--name`. |
| `--double-sided` | With `--merged`: add an empty page after a document with an odd number of pages, so every document starts on the front of a sheet. |
| `--assets <dir>` | The folder that image paths taken from the data must stay inside. Default: the template's folder. |
| `--conformance <level>` | `pdfa-2b`, `pdfa-3b` or `none`, for every output; overrides the template's `conformance`. |
| `--tagged` | Write tagged PDFs, with a structure tree from the template (see [Accessibility](TEMPLATE_FORMAT.md#accessibility)). Without it the template's `tagged` applies. |
| `--accessibility <standard>` | `pdfua-1` or `none`, for every output; overrides the template's `accessibility`. `pdfua-1` tags the PDF, adds the PDF/UA-1 identification and checks the PDF/UA rules first. |
| `--force` | Replace output files that already exist. |
| `--report <path>` | Also write each PDF's [layout report](LAYOUT_REPORT.md) (JSON): the report file for one record, or a directory for several, with one `<name>.layout.json` per PDF (`INV-1.pdf` gives `INV-1.layout.json`). |
| `--check` | First run the template's [checks](TEMPLATE_FORMAT.md#checks) on every record (see [Template check](#template-check)); when one fails, render nothing and return 1 with the failures on stderr. |

The reports are outputs like the PDFs: an existing report is replaced only with `--force` (otherwise nothing is
written), and they are written all or nothing together with the PDFs. The PDFs are the same with or without
`--report`.

When the template has [warnings](TEMPLATE_FORMAT.md#warnings) (text that parses but probably doesn't mean
what it looks like), `render` prints them on stderr once, however many records it renders, and renders as usual:
`Warning: quote.md line 4: SETEXT_HEADING ...`.

`netpdf template validate` checks a template without writing anything:

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | Optional sample data (a JSON array, or `-` for standard input): also checks every record. |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | Also checks that the template can be rendered as `pdfa-2b` or `pdfa-3b`. |
| `--accessibility <standard>` | Also checks the PDF/UA rules for `pdfua-1` (embedded fonts, `documentTitle`, heading levels), and reports images without alternative text as `DECORATIVE_IMAGE` warnings; overrides the template's `accessibility`. |
| `--warnings-as-errors` | Fails (exit code 1) when the template has warnings. |
| `--format <text\|json>` | `text` (default): the messages below. `json`: every error and warning, with its range and fixes, as one JSON document on stdout. |

After "Template is valid." it lists the template's warnings, each with its line and code, and still returns 0;
with `--warnings-as-errors` a warning fails the command, on stderr. When the template has errors, the warnings
follow them.

With `--format json` the exit code follows the same rules, and stdout is one document:

```json
{
  "diagnosticsVersion": 1,
  "template": "quote.md",
  "valid": true,
  "diagnostics": [
    {
      "severity": "warning",
      "code": "SETEXT_HEADING",
      "message": "The '---' line directly under 'Total due' makes it a level-2 heading; ...",
      "range": { "line": 4, "column": 1, "endLine": 4, "endColumn": 4 },
      "fixes": [
        {
          "title": "Write it as a level-2 heading ('## ...')",
          "safe": false,
          "edits": [
            { "range": { "line": 3, "column": 1, "endLine": 4, "endColumn": 4 }, "newText": "## Total due" }
          ]
        }
      ]
    }
  ]
}
```

`valid` is false when the template or a record has an error (warnings never make it false). Each diagnostic has a
`severity` (`error` or `warning`), a `code` (a [warning code](TEMPLATE_FORMAT.md#warnings), `TEMPLATE`
for a template error, `DATA` for an error in a record of `--data`, whose message names the record), a `message`
without the file name and line, a `range` and its `fixes`. Ranges are 1-based lines and columns, columns counted in
UTF-16 code units, the end exclusive; an error that names no line (a missing file, a bad data file) has
`"range": null`. A fix has a `title`, a `safe` flag and `edits`, each replacing its `range` with `newText` (`\n` for
a line break). A fix is safe only when it is a did-you-mean with one candidate; several candidates, and every fix of
a warning, are unsafe. `diagnosticsVersion` rises with every breaking change to this shape.

`netpdf template fix --template <file>` applies the template's safe fixes and writes the template in place:

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template; it is rewritten in place. Required. |
| `--unsafe` | Also apply the first fix of each diagnostic that has only unsafe fixes (so every warning gets its first fix). |
| `--dry-run` | Print a unified diff of the fixes and write nothing. |

It parses the template, applies the fixes of every diagnostic (edits that overlap wait for the next round), parses
again, and repeats until no fix applies or after 1,000 rounds; a template that fails on its first error shows the next
one once that is fixed. It prints each change with its line (`line 4: TEMPLATE Replace 'currncy' with 'currency'`),
then writes the file, keeping its byte order mark and line breaks, then lists the warnings that remain. It returns 0
when the result has no errors, and 1 with the remaining errors on stderr otherwise. `template fix` is the one
command that changes its input without `--force`: rewriting the template is its purpose; `--dry-run` writes nothing.

```text
$ netpdf template fix --template invoice.md --dry-run
line 1: TEMPLATE Replace 'rowsfrom' with 'rowsFrom'
line 4: TEMPLATE Replace 'currncy' with 'currency'
--- a/invoice.md
+++ b/invoice.md
@@ -1,5 +1,5 @@
-:::table rowsfrom=lines
+:::table rowsFrom=lines
 | A |
 |---|
-| {{ amount | currncy:EUR }} |
+| {{ amount | currency:EUR }} |
 :::
Dry run: 2 fix(es) not written.
```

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

With `--effective`, `explain` first prints the brand file the template uses (`none` without one) and every look key
in effect, with its value and its source: `template`, `brand <path>` (the path as written in `brand:`) or `default`.
The look keys come in a fixed order (`culture`, `page.*`, `theme.*`), then the `styles.*` the template or brand
sets, then the declared fonts (see [Brand files](TEMPLATE_FORMAT.md#brand-files)):

```text
Brand: ../brand/acme.yml
culture = invariant (default)
page.size = A4 (brand ../brand/acme.yml)
page.marginTop = 2 (brand ../brand/acme.yml)
...
theme.fontName = Lato (brand ../brand/acme.yml)
theme.fontSize = 11 (template)
theme.accentColor = #C8102E (brand ../brand/acme.yml)
theme.headerText = (none) (default)
...
fonts.Lato.regular = ../brand/fonts/Lato-Regular.ttf (brand ../brand/acme.yml)

 6  heading 1      Quote {{ number }}
```

`template validate` names the brand on success (`Brand: ../brand/acme.yml`), and a template value that overrides
the brand's is a `BRAND_OVERRIDE` warning.

`netpdf template schema` writes the JSON Schema (draft 2020-12) of the template's data, for whoever produces the
JSON: declared in the template's [data section](TEMPLATE_FORMAT.md#data-declaration), or, without one,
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

### Template cases

`netpdf template cases` writes edge-case records for a template: records generated from its data shape (its
[`data:` section](TEMPLATE_FORMAT.md#data-declaration), or the shape inferred from the template) that each vary one
field of a base record, so the template can be checked, rendered and reviewed on the records nobody thought to write.

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--sample <file>` | A JSON array of records, or `-` for standard input: its first record is the base of every case. Default: the minimal record (the shortest valid value of every required field, one item in every array, no optional fields). |
| `--output <file>` | The JSON file to write: the cases as a JSON array, the input of `render`, `check` and `snapshot`. Required; an existing file is replaced only with `--force`. |
| `--many <n>` | The number of items of the `many` cases. Default: 200. |
| `--force` | Replace the output file when it already exists. |

```text
netpdf template cases --template invoice.md --sample one-invoice.json --output cases.json
Created /home/me/invoices/cases.json with 70 case(s).
```

Each record carries its case name in a `$case` field (undeclared fields are allowed, so the records stay valid
input). Per field of the shape, in shape order:

| Field | Cases |
| --- | --- |
| string | `long <field>` (250 characters of words and spaces), `unbroken <field>` (120 characters without a space), `empty <field>` (not for a field formatted with `number`, `currency`, `percent` or `date`), `non-ASCII <field>` (Latin letters inside WinAnsi such as `é` and `ß`, outside it such as `Ł` and `ő`, Greek and Cyrillic), `CJK <field>` (Japanese characters, which few text fonts have) |
| number | `zero`, `negative` (-1234.56), `large` (1234567890.12), `decimals` (3.14159265358979) |
| integer | `zero`, `large` (1234567890) |
| date, datetime | `year start` (2024-01-01), `year end` (2024-12-31), `leap day` (2024-02-29) |
| array | `empty`, `single` (one item), `many` (`--many` items, repeating the base's items) |
| optional field | `missing`, `null` |
| `any` | as a number when the template formats it with `number`, `currency` or `percent`, as a date with `date`, not at all with both, else as a string |

A field the template only uses in a `:::if` condition or an image path prints no text, so it gets no value cases (an
optional one still gets `missing` and `null`).

A field of an array's items is named with `[]` and varied in every item: `negative items[].amount`. A case that would
equal the base is left out (`missing reference` when the base has no `reference`, `single items` when it has one
item). The same template and sample always give the same file.

### Template layout

`netpdf template layout` prints the [layout report](LAYOUT_REPORT.md) of one record to standard output,
without writing a PDF or any file: per page the blocks with their kind, box, template line, data paths and text, and
the layout events (overflow, page breaks, repeated table headers, widows and orphans).

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | A JSON array of records, or `-` for standard input. Without it, one empty record. |
| `--record <n>` | The record to lay out, counted from 1. Default: 1, the first. |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | As for `render`: lays out for that level. |

```text
netpdf template layout --template invoice.md --data invoices.json --record 2 > invoice-2.layout.json
```

A record outside the data, or a record that doesn't render, returns 1 with the message on stderr.

### Template check

`netpdf template check` runs the template's [checks](TEMPLATE_FORMAT.md#checks) (its `checks:` front
matter) on every record of the data, on the record's layout, without writing a PDF or any file.

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | A JSON array of records, or `-` for standard input. Without it, one empty record (with `--cases`, no base). |
| `--cases` | Check the template's [edge cases](#template-cases) instead of the records of `--data`; with `--data`, its first record is their base. |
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
  "checkVersion": 2,
  "template": "invoice.md",
  "records": [
    {
      "record": 3,
      "case": null,
      "pages": 2,
      "passed": false,
      "error": null,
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
  "summary": { "records": 12, "checks": 60, "passed": 57, "failed": 2, "skipped": 1, "errors": 0 }
}
```

Each record has its number, `record` (from 1, as `template layout --record` takes it), its `case` (the case name with
`--cases`, else `null`), its number of `pages`, whether it `passed`, its `error` (`null`,
or with `--cases` why the case couldn't be checked) and one result per check in template order:
`name` (its `name:` or its kind), `kind` (`pages`, `onPage`, `shown`, `noEvents`, `allFieldsShown`), the check's
`line`, `outcome` (`passed`, `failed` or `skipped`), `message` (for a failed check the first failure with where it
is, for a skipped one why; `null` when passed) and `failures`, each with `page`, `line` and `dataPath` (`null` where
they don't apply) and `message`. The summary counts records, the checks over all of them and the `errors` (records
that couldn't be checked).

With `--cases`, the command generates the edge cases in memory (as `template cases` writes them) and checks each
one. Lines name the case instead of the record. A case that fails data or font validation (a character outside
WinAnsi with a standard font, a glyph a declared font lacks, a value the data declaration or a block rejects) is a
failure of that case, with the problem, and the next case still runs; it has `pages` 0, no results and its `error`
in JSON. The command returns 1 when a check fails or a case is invalid:

```text
netpdf template check --template invoice.md --data one-invoice.json --cases
case "unbroken customer.name", check "no layout problems": OVERFLOW: A word is broken because it doesn't fit the line (page 1, line 59, customer.name)
case "CJK customer.name": invalid: Font Lato (Lato-Regular.ttf) has no glyph for '山' (U+5C71) in 'customer.name'; declare a font that has it in the fonts section and use it for this text. (in '/home/me/invoices/invoice.md' at line 59 for record 'CJK customer.name')
case "many totals", check "fits one page": 6 pages, max 1 (page 2, line 69)
70 case(s): 284 check(s) passed, 20 failed, 1 skipped, 9 case(s) invalid.
```

`template render` doesn't run the checks, so rendering stays as fast as it was; `render --check` runs them first.

### Template snapshot

`netpdf template snapshot` renders every record's pages as SVG and compares them, byte for byte, with the approved
pages in a folder (see [Reviewing changes](REVIEWING.md)). Each page is a file
`<name>.page-<n>.svg`, with the record's name from `--name` as `render` names its PDFs (without `.pdf`).

| Option | Meaning |
| --- | --- |
| `--template <file>` | The template. Required. |
| `--data <file>` | A JSON array of records, or `-` for standard input. Without it, one empty record (with `--cases`, no base). |
| `--cases` | Snapshot the template's [edge cases](#template-cases) instead of the records of `--data`; with `--data`, its first record is their base. |
| `--approved <dir>` | The folder of the approved pages. The received pages and `review.html` are written there too. Required. |
| `--name <pattern>` | The name pattern, with fields of the record: `"{invoiceNo}"`. Default: the template's file name (`invoice.md` gives `invoice.page-1.svg`), numbered with several records (`invoice-1.page-1.svg`), so give one when the order of the data can change. |
| `--approve` | Make the current pages the approved ones (see below). |
| `--assets <dir>` | As for `render`. |
| `--conformance <level>` | As for `render`: renders for that level. |

Each page is `unchanged` (the same bytes as its approved page), `changed`, `added` (no approved page of that name)
or `removed` (an approved page of the record past its last page, or of a record no longer in the data). The command prints one line per page that is not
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

The approved folder belongs to one template and data file: an approved page of a name the run doesn't render is a
record that left the data, so it is `removed`, and `--approve` deletes it. Give each template and data file (and
`--cases`) its own folder. Other files in the folder (not `<name>.page-<n>.svg` or `.received.svg`) are left alone.

With `--cases`, the pages of each case are named after it unless `--name` is given: `<template>.<case>`, with the
case name in lower case, `[]` dropped and anything other than letters, digits and dots made a `-`
(`invoice.negative-items.amount.page-1.svg`; a name already taken gets `-2`). A case that doesn't render (as for
`check --cases`) is printed as `case "<name>": invalid: <problem>`, has no pages, leaves its approved pages alone and
makes the command return 1, also with `--approve` (which still approves the other cases).

## MCP

`netpdf mcp [--root <dir>] [--allow-write]` runs a [Model Context Protocol](https://modelcontextprotocol.io) server
over stdin and stdout, until stdin closes, for agents such as Claude Code and VS Code. Stdout carries the protocol
only; messages go to stderr. Its tools mirror the template commands with JSON in and out: `validate`, `explain`,
`fix`, `schema`, `cases`, `layout`, `check`, `render`, `snapshot`, `snippets` and `complete`. See
[Agents](MCP.md) for the tools' arguments, the resources, the `author-template` prompt and how to connect.

| Option | Meaning |
|---|---|
| `--root <dir>` | The only folder the server reads (and writes). Paths are relative to it; a path outside it (through `..`, an absolute path or a symbolic link) is refused. Default: the current directory. |
| `--allow-write` | Lets `render` write PDFs, never overwriting a file unless its `force` argument is true. Without it the server writes no file. |

`snapshot` compares the pages in memory and returns the received SVGs: it writes no working files, and no tool
approves snapshots. `fix` returns the fixed text and leaves the file alone. Exit code 0 when stdin closes; 1 when the
root isn't an existing directory.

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
What the inputs have in common, such as a logo or the same font subset, is in the output once. Links stay, and a link to a page goes to
that page of its own document. Bookmarks don't stay.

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
- Links stay, except those to a page that isn't in the same output.

Neither command replaces an existing file without `--force`; see [outputs](#outputs).
