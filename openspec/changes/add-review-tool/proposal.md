## Why

A person can pin comments to boxes on the playground's pages and download them as `review.json`, but `netpdf mcp`
doesn't know that file. An agent with a file tool can read the JSON; it then has to find each template line itself,
know that `record` counts from 1 while the `layout` tool's `index` counts from 0, and guess what to do next. This was
left as a follow-up when the playground review was designed.

## What Changes

- **A read-only MCP tool, `review`:** takes the review as JSON (`review`) or as a file (`reviewPath`), and optionally
  the template. It checks the file, returns the comments with the `index` to pass to `layout`, and with a template adds
  the text of each commented line.
- **The `author-template` prompt** gains a short section: when there is a review, read it, change the template for
  each comment, check again, and report per comment what changed.
- **Docs:** `agents.md` and `playground.md` describe the way from a comment to a fixed template.

**CLI surface:** no new command or option; `netpdf mcp` lists one more tool. **Template format:** unchanged.
**`review.json`:** unchanged (`reviewVersion` 1). **Non-breaking.**

**Non-goals:** writing, resolving or answering comments; sending a result back to the playground; fetching share links;
a `template review` command; detecting that the template changed since the review (the file doesn't record its text).

## Capabilities

### New Capabilities

(none)

### Modified Capabilities

- `agent-tools`: the `review` tool, and its place in the prompt.

## Impact

- `Net.Code.Pdf/Mcp/` (the tool and a reader), `docs/agents.md`, `docs/templating/playground.md`, tests, release notes.
- **Dependencies:** none. The templating library and the playground don't change.
- **Security:** `reviewPath` goes through the existing confinement to `--root`; the tool writes nothing. The comments
  are a person's text passed on to an agent, returned as data in a JSON field.
- **Order:** independent of `package-cli-tool`, but it reaches users only once the CLI is published.
