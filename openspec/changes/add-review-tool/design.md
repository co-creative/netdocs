## Context

`PlaygroundReview.ToReviewJson` writes `{ reviewVersion, template, sample, record, comments: [{ page, box, lines,
dataPaths, text }] }`. `template` is a name, not a path or the text. The playground's own reader skips bad comments,
which suits a share link but would hide lost comments from an agent.

## Goals / Non-Goals

**Goals:** an agent gets from a review to the template lines and the right record in one call.

**Non-Goals:** as in the proposal.

## Decisions

- **A tool, not a resource.** The playground design suggested a resource. The server's resources are fixed
  documentation pages; a review is a file the caller chooses, and the tools already take text or a confined path.
- **Arguments:** `review` (JSON object or its text) or `reviewPath`; optional `template`/`templatePath`. The template is
  never looked up from the review's `template` name: it's a label from the playground, and guessing could pick the
  wrong file.
- **Result:** the fields of `review.json`, plus `index` (`record` - 1). With a template, each comment also gets
  `source`: `[{ line, text }]`, with `text: null` for a line past the end of the template. That null is the only sign of
  a changed template; the documentation says lines are those of the reviewed version.
- **Strict reading.** A `reviewVersion` other than 1, a missing field or a wrong type is a tool error naming the field
  (`comments[2].page`). Unknown fields are ignored, so version 1 can gain optional ones.
- **A reader in the CLI,** not shared with the playground: the CLI can't reference the WebAssembly app, and moving the
  type to the library would put a playground format there. A test feeds `ToReviewJson` output to the tool, so the
  writer and the reader can't drift apart.

## Risks / Trade-offs

- [The template was edited after the review, so `source` shows other lines] → the comment also has data paths, page
  and box; the prompt tells the agent to compare them and ask when they disagree.
- [Little gain over reading the file] → the gain is validation, line text, the record index and a documented loop. The
  tool stays this small on purpose.

## Open Questions

- None.
