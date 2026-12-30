<!-- Generated from docs/MCP.md by: dotnet run --project Net.Code.Pdf.Site -- docs --skill plugins/netdocs/skills/netdocs/SKILL.md. Do not edit. -->

# The netpdf MCP server

`netpdf mcp` runs a [Model Context Protocol](https://modelcontextprotocol.io) server over stdin and stdout. An agent
(Claude Code, GitHub Copilot in VS Code, Codex and other MCP clients) connects to it and calls the engine directly:
it validates a template and gets every error with its range and fixes, applies the safe fixes, lays out a record,
runs the template's checks on its edge cases and compares the pages with the approved ones. Results are JSON, the
same JSON the CLI prints. A person still approves the pages and decides what to render.

## Configure a host

Install the CLI, a .NET tool (see [install](INSTALL.md#the-netpdf-command)):

```bash
dotnet tool install --global Net.Code.Pdf.Cli
```

To use a build from a clone instead, run `dotnet publish Net.Code.Pdf -c Release -o <folder>` and give the path of the
executable in that folder as the command. Don't use `dotnet run` as the server command: it writes build messages to
stdout, which is the protocol's channel.

### Claude Code

Add the server to `.mcp.json` at the root of the project that holds your templates:

```json
{
  "mcpServers": {
    "netpdf": {
      "type": "stdio",
      "command": "netpdf",
      "args": ["mcp", "--root", "."]
    }
  }
}
```

Add `"--allow-write"` to the arguments to let the agent render PDFs. When the client can't find `netpdf`, its `PATH`
lacks the .NET tools folder: give the full path, `~/.dotnet/tools/netpdf` (on Windows
`%USERPROFILE%\.dotnet\tools\netpdf.exe`), written out.

### VS Code

Add it to `.vscode/mcp.json`:

```json
{
  "servers": {
    "netpdf": {
      "type": "stdio",
      "command": "netpdf",
      "args": ["mcp", "--root", "${workspaceFolder}"]
    }
  }
}
```

## Tools

Every tool but `snippets` takes the template as text (`template`) or as a file (`templatePath`), and data as JSON (`data`: an array
of records, or its JSON text) or as a file (`dataPath`). With both `template` and `templatePath`, the text is used
and the path names it and gives the folder its images and fonts are read from; text alone is named `template.md` in
the root. `conformance` (`none`, `pdfa-2b`, `pdfa-3b`), `accessibility` (`none`, `pdfua-1`) and `assets` (the asset
folder) work as on the CLI; `render` also takes `tagged` (`true` for a tagged PDF).

| Tool | Arguments | Result (JSON) |
|---|---|---|
| `validate` | template, data (optional) | As `template validate --format json`: every error and warning with its range and fixes. |
| `explain` | template | The `brand` the template uses, the `effective` look (every look key with its `value` and `source`: `template`, `brand <path>` or `default`), the body outline (`line`, `depth`, `kind`, `detail`, `warnings`) and the warnings. |
| `fix` | template, `includeUnsafe` | The fixed `text`, the fixes `applied` (with their edits), and the `diagnostics` left. Writes no file. |
| `schema` | template, `record` | The JSON Schema of the data file, or of one record. |
| `cases` | template, `sample` or `samplePath`, `many`, `case` | The edge-case records, as `template cases` writes them; with `case` only the one of that name. |
| `layout` | template, data, `record` or `case`, `pages`, `eventsOnly` | The [layout report](LAYOUT_REPORT.md) of one record (counted from 1), or of the edge case named `case`; its `record` is the number and its `case` the name; `pages` keeps only those pages (and their events), `eventsOnly` drops the pages. |
| `check` | template, data, `cases`, `failuresOnly` | As `template check --format json`. With `cases: true`, data is optional (the base of the cases). `failuresOnly` keeps only the records or cases that fail and their failed checks; the summary counts all. |
| `render` | template, data, `output`, `name`, `force`, `check` | The files written. Only with `--allow-write`. `name` is a pattern such as `invoice-{invoiceNo}.pdf`. |
| `snapshot` | template, data, `approved`, `name`, `cases`, `statesOnly` | Every page's state (`unchanged`, `changed`, `added`, `removed`) and the received SVG of each changed or added page (not with `statesOnly`). |
| `snippets` | none | The snippet catalogue. |
| `complete` | template, `line` and `column` (or `offset`), `data` | The completions at that position. For a brand file (`templatePath` ending in `.yml` or `.yaml`), the keys a brand takes and their values. |
| `review` | `review` or `reviewPath`, template (optional) | A person's [review from the playground](https://co-creative.github.io/netdocs/PLAYGROUND.md#comments-for-an-agent) (`review.json`): its fields; `layout` takes its `record`. With a template, each comment's `source` holds the `text` of each of its lines (`null` past the end). A review that can't be read completely is an error naming the field. |

A problem with the template, the data, an argument or a path is a tool result marked as an error, with the message
and, for a template, its diagnostics in the shape of `validate`.

The server also offers four resources, read from this documentation: `netpdf://docs/template-format` (the
[template format](TEMPLATE_FORMAT.md)), `netpdf://docs/checks` (its
[checks section](TEMPLATE_FORMAT.md#checks)), `netpdf://docs/layout-report` (the
[layout report](LAYOUT_REPORT.md)) and `netpdf://docs/author-template`; and one prompt, `author-template`,
the loop below. The last resource is the prompt's text, for clients that don't give an agent the prompts of a server.

Records are counted from 1 everywhere: in `layout`, in the results of `check`, `snapshot` and `review`, and in messages. The
edge cases are counted the same way, and every result also gives a case's name. A tool refuses an argument it doesn't
know.

## The authoring loop

The prompt `author-template` gives an agent this text:

<!-- prompt: author-template -->
You are writing a netpdf template: Markdown with YAML front matter that renders PDFs from JSON records. Read the
resources `netpdf://docs/template-format` and `netpdf://docs/checks` first. Then work in this order:

1. Declare the data and the checks. Write the front matter: the `data:` section with every field the document uses
   (types, optional fields, arrays of items), and the `checks:` the document must pass (page count, fields that must
   be shown, no overflow, no single line left alone on a page). Call `schema` to see the data shape as JSON
   Schema; `snippets` lists ready-made pieces.
   When there is a brand file, name it with `brand:` and leave the look to it: don't set `page`, `fonts`, `theme`,
   `styles` or `culture` in the template (a `BRAND_OVERRIDE` warning means you did; its fix removes the key).
   `explain` shows the look in effect.
2. Write the body: headings, paragraphs, tables and directives with `{{ placeholders }}` for the data. Call
   `complete` at a position when unsure what fits there.
3. Validate and fix. Call `validate` with the template and a sample record. When it reports errors or warnings,
   call `fix` to apply the safe fixes, read the remaining diagnostics, and edit the text yourself. Repeat until
   `validate` reports no errors.
4. Check with cases. Call `check` with `cases: true` and `failuresOnly: true` (and the sample as `data`): the
   template's checks run on its edge cases (long and empty strings, many items, missing fields, extreme numbers). For
   a failing case, call `layout` with its name as `case` (and the same `data`) and `eventsOnly: true` to see where it
   goes wrong, then change the template and check again. Not every case can pass: a 120-character word without a space
   (`unbroken`) is always broken, an empty required field (`empty`) isn't shown, and few fonts have Chinese or
   Japanese characters (`CJK`). Fix what real data could contain: a wider column for `large` and `decimals`, a
   declared font for `non-ASCII`. Don't weaken a check to silence a case. Stop when only `unbroken`, `empty` and
   `CJK` cases are left, and report them to the person with the reason for each.
5. Snapshot. Call `snapshot` with the approved folder: it compares the pages with the approved ones in memory and
   returns the changed pages as SVG. Describe what changed and why. You don't approve: a person reviews and runs
   `netpdf template snapshot --approve`.

When a person gives you a review of the pages (a `review.json` from the playground), call `review` with it and the
template. For each comment, read its `text`, its `source` lines and its data paths; call `layout` with the review's
`record` to see the box's page. The lines are those of the template the person reviewed: when they don't match the
comment, find the text by its data paths, and ask when you can't tell. Change the template, then validate and check
it again as in steps 3 and 4. Report per comment what you changed, or why you didn't.

Paths are relative to the server's root. The server writes nothing unless a person started it with
`--allow-write`, and `render` never overwrites a file unless you pass `force: true`.
<!-- /prompt -->

## Safety

- **Confined to a root.** `--root` (default: the current directory) is the only folder the server reads or writes.
  Every path, including the fonts and images a template refers to, is resolved against it; a path outside it,
  through `..` or through a symbolic link or junction, is refused and nothing is read.
- **Read-only by default.** Without `--allow-write` the server writes no file and `render` fails, saying that writing
  is disabled. With it, `render` still never overwrites an existing file unless its `force` argument is true.
- **No approval.** `snapshot` compares in memory and writes nothing, not even the received pages or the review page.
  No tool approves snapshots: that is a person's sign-off, with
  [`template snapshot --approve`](CLI.md#template-snapshot).
- **Logs on stderr.** stdout carries the protocol only.

See [The netpdf command](CLI.md#mcp) for the command's options.
