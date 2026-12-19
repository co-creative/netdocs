## Why

An agent can already drive netpdf through the CLI: it runs `template validate`, reads the text output and tries
again. That works, but it costs a shell round trip per step, parses prose, and gives the agent no way to discover what
the engine can tell it. The previous changes make the engine's knowledge structured (layout report, checks, edge
cases, snapshots, fixes). This change gives agents one direct interface to all of it, using the Model Context
Protocol (MCP), which agent tools (Claude Code, Copilot, Codex and others) speak.

## What Changes

- **`netpdf mcp`:** a new command that runs an MCP server over stdio. Its tools wrap the library with JSON in and
  out, each mirroring a CLI command:
  - `validate` (diagnostics with ranges and fixes), `explain` (the body outline), `fix` (apply safe fixes to text,
    returns the new text and the edits);
  - `schema` (the data shape as JSON Schema), `cases` (edge-case records);
  - `layout` (the layout report of one record), `check` (check results for records or cases);
  - `render` (writes PDFs; only with `--allow-write`), `snapshot` (compares with approved pages and returns the
    states and changed SVGs in the result; writes no file and never approves);
  - `snippets` (the snippet catalogue), `complete` (completions at a position).
  Tools take either template **text** or a template **path**; data as JSON text or a path.
- **Resources and a prompt:** the template-format reference, the checks reference and the layout-report format as MCP
  resources; a prompt `author-template` that states the loop (declare data and checks, write, validate, fix, check
  with cases, snapshot) so an agent that connects knows how to work.
- **Safety:** file access is confined to a root folder (`--root`, default the current directory); paths outside it,
  links and `..` escapes are refused. The server writes nothing unless `--allow-write` is given, and then never
  overwrites without the tool's `force` argument. Approval of snapshots stays a human CLI action.
- **Agent guide:** `docs/agents.md` explains how to connect the server (Claude Code, VS Code) and the loop, and the
  repository ships it as the prompt's text.

**CLI surface:** one new command (`mcp`). **Template format:** unchanged. **Non-breaking.**

**Non-goals:** an HTTP/remote server or authentication; a hosted service; tools for split and merge (they can be added
later); calling a language model from netpdf; approving snapshots through MCP.

## Capabilities

### New Capabilities

- `agent-tools`: the MCP server, its tools, resources and prompt, and its file-access rules.

### Modified Capabilities

(none)

## Impact

- `Net.Code.Pdf`: `Commands/McpCommand`, `Mcp/` (tool handlers over the library). Only the CLI changes; the
  templating library gets no MCP dependency.
- **Dependency:** the official MCP C# SDK (`ModelContextProtocol` on NuGet) in the CLI only, if its licence (stated
  as MIT/Apache-2.0 in its repository; to confirm for the pinned version) and its dependency tree are permissive and
  managed-only. Otherwise a minimal stdio JSON-RPC implementation of the MCP
  subset we need, with no dependency.
- Docs: `docs/agents.md`, `CLI.md`, `docs/site.json`, release notes.
- Cost: none at runtime unless `netpdf mcp` runs.

## Order

Last of the engine changes: after `add-layout-report`, `add-template-checks`, `add-edge-case-records`,
`add-page-snapshots` and `add-diagnostic-fixes`. Tools for changes not yet applied are left out until they are.
