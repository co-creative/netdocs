# Net.Code.Pdf.Cli

`netpdf`, a .NET tool that renders PDFs from Markdown templates and JSON data, checks those templates, and splits and
merges PDFs. It needs the .NET 11 runtime and runs on Windows, Linux and macOS.

```shell
dotnet tool install --global Net.Code.Pdf.Cli --prerelease
netpdf template render --template quote.md --data quote.json --output quote.pdf
```

The data is a JSON array: one record gives one file, several give a folder of files named with `--name`. No command
replaces a file without `--force`.

| Command | What it does |
| --- | --- |
| `netpdf template validate`, `fix`, `explain` | Find errors in a template, apply the safe fixes, show its outline and look |
| `netpdf template render` | Render one PDF per record, also as PDF/A and PDF/UA |
| `netpdf template check`, `cases`, `layout` | Run the template's checks, also on generated edge cases; report the layout |
| `netpdf template snapshot` | Compare the pages with approved ones |
| `netpdf template schema` | The JSON Schema of a template's data |
| `netpdf split`, `netpdf merge` | Split and merge PDFs |
| `netpdf mcp` | Serve the template commands to coding agents (Model Context Protocol) |

## For agents

Add the server to `.mcp.json` (Claude Code) in the folder that holds your templates:

```json
{
  "mcpServers": {
    "netpdf": { "type": "stdio", "command": "netpdf", "args": ["mcp", "--root", "."] }
  }
}
```

It reads only files under `--root`, and writes only with `--allow-write`.

## Documentation

- [CLI reference](https://co-creative.github.io/netdocs/CLI.html)
- [Agents (MCP server)](https://co-creative.github.io/netdocs/agents.html)
- [Template format](https://co-creative.github.io/netdocs/templating/template-format.html)

To render from .NET code, use the library
[Net.Code.Pdf.Templating](https://www.nuget.org/packages/Net.Code.Pdf.Templating). MIT licensed; the licences of the
packages the tool contains are in `THIRD-PARTY-NOTICES.txt`.
