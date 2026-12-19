## 1. Server

- [ ] 1.1 Check the MCP C# SDK licence and dependencies; choose SDK or own JSON-RPC (record in design)
- [ ] 1.2 `netpdf mcp` (`--root`, `--allow-write`), stdio transport, logs to stderr
- [ ] 1.3 Path confinement (`..`, symlinks) and write rules; tests

## 2. Tools, resources, prompt

- [ ] 2.1 Tools over the library (text or path inputs), JSON results; contract tests per tool against the CLI's JSON output
- [ ] 2.2 Resources (format, checks, layout report) and the `author-template` prompt

## 3. Docs

- [ ] 3.1 `docs/agents.md` (connect, the loop, safety), `.mcp.json` example, `CLI.md`, `docs/site.json`, release notes
