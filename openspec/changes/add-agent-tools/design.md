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

- Ship a `.mcp.json` example in `example/` for Claude Code? Proposed: yes, in `docs/agents.md` and the example.
