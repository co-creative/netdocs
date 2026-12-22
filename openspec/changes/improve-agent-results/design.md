## Context

The library is a preview without a stable CLI or MCP contract, so a breaking change is cheap now and expensive after
1.0.

## Decisions

- **Records count from 1.** Messages, the playground's `review.json` and people already do. The alternative, 0
  everywhere, would change more and read worse. The old name `index` goes, so an old call fails instead of giving
  another record.
- **`failuresOnly` is an argument, not the default.** The full result stays equal to the CLI's; the prompt tells an
  agent to use the argument.
- **A case by name, not by number.** Names are what `check` reports, and they stay the same when a field is added. A
  wrong name suggests the closest one.
- **A separate CJK case** rather than dropping the characters: a document for Japanese customers must be able to test
  them, and the others shouldn't fail because of them.
- **Limits are reported, not configured.** A template that can't pass `unbroken` isn't wrong; the prompt tells the
  agent to say so to the person instead of weakening the check.

## Risks

- Scripts that read `index` or the case name in `record` break: the release notes say so and `checkVersion` rises.
- Numbered snapshot names shift when a record is inserted: the docs advise a pattern.
