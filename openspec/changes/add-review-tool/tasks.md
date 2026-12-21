## 1. Tool

- [ ] 1.1 Strict reader for `reviewVersion` 1 in `Mcp/`, with errors naming the field; tests
- [ ] 1.2 `review` tool (text or path, optional template, `index`, `source`); add it to the tool list; tests, including a path
  outside the root
- [ ] 1.3 Round-trip test: the playground's `ToReviewJson` output through the tool

## 2. Prompt and docs

- [ ] 2.1 Review section in the `author-template` prompt (`docs/agents.md`), and the tool in its table
- [ ] 2.2 `docs/templating/playground.md`: hand `review.json` to an agent with the MCP server
- [ ] 2.3 Release notes under `## Unreleased`
