## Context

The CLI is System.CommandLine over the library. Every capability an agent needs exists (or will, after the earlier
changes) as a library call with a structured result. MCP is the protocol agent hosts use for local tools: JSON-RPC
over stdio, with tools, resources and prompts.

## Goals / Non-Goals

**Goals:** one interface for agents with structured in/out; safe by default; no change to the templating library.

**Non-Goals:** remote server, model calls, approval by agents.

## Decisions

### In the CLI, not the library

The templating library stays free of protocol dependencies (and runs in the browser). `netpdf mcp` is a command like
the others, so one install gives humans the CLI and agents the server.

### SDK or own JSON-RPC

Preferred: the official `ModelContextProtocol` C# SDK, if its licence is permissive and it brings no native code;
check the licence and its dependency tree first (task 1.1). Fallback: implement `initialize`, `tools/list`,
`tools/call`, `resources/list`, `resources/read`, `prompts/list`, `prompts/get` over `System.Text.Json` ourselves
(a few hundred lines; the protocol subset is small and stable).

**Decision (task 1.1): the SDK, `ModelContextProtocol.Core` 2.5.0, pinned.** Checked on 2026-12-19:

- **Licence.** The nuspec declares `Apache-2.0`. The repository's LICENSE at the package's commit (`4e4544d`) is
  Apache-2.0, with a note that contributions not yet relicensed stay MIT. Both are permissive.
- **Maturity.** It is a stable release (2.x), not a prerelease.
- **Core package only.** `ModelContextProtocol` (the meta package) adds the hosting and dependency-injection
  extensions (`Microsoft.Extensions.Hosting.Abstractions`, `Caching.Abstractions`); the CLI doesn't need them and
  uses `McpServer.Create` with its own handlers over `StreamServerTransport`.
- **Dependencies for net11.0** (`project.assets.json` of a probe project): `Microsoft.Extensions.AI.Abstractions`
  11.1.0 (MIT, no further dependencies on net11.0). `Microsoft.Extensions.Logging.Abstractions` is pruned: it ships in
  the shared framework (`Microsoft.NETCore.App` 11). No `runtimes/` or native assets; the package carries a Roslyn
  analyzer (build time only).
- **Behaviour checked in a spike.** `initialize` advertises tools, resources and prompts when only their handlers
  are set; `RunAsync` returns when the input ends; an exception in a tool handler becomes a generic
  `isError` result ("An error occurred invoking ..."), so our dispatcher catches every exception itself and returns
  the real message. The SDK ends the session as soon as the input ends, dropping requests in progress, so the server
  holds back the input's end until every request read has its response (`DrainingStreams`, 30 s at most).

The templating library gains no dependency: it got an internal constructor `TemplateRenderService(ITemplateFileSystem)`
(the server passes its `ConfinedFileSystem`) and a compare-only snapshot (`SnapshotOptions.CompareOnly`, the received
pages in `SnapshotPage.Received`), both internal.

### Text or path

Agents often hold the template in memory while editing; accepting text avoids writing temporary files. Assets are
still resolved from the root (or the template's folder when a path is given).

### Read-only default, humans approve

An agent can validate, lay out, check and compare without any write. Writing PDFs needs an explicit flag at server
start, chosen by the person who configures the agent. Snapshot approval is deliberately not a tool: it is the human
sign-off.

## Risks / Trade-offs

- [Protocol churn] → pin the SDK version; contract tests over the JSON of each tool.
- [Large results (layout report of 50 pages)] → `layout` takes `pages` and `eventsOnly` arguments.

## Migration Plan

Additive.

## Open Questions

- Ship a `.mcp.json` example in `example/` for Claude Code? Decided: in `docs/agents.md` only (Claude Code and VS Code
  configurations). An `example/` folder would be rendered by `tools/build-site.sh` and listed in `docs/EXAMPLES.md`,
  and there is nothing to render.
