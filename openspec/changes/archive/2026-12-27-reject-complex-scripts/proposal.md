# Reject scripts the layout can't set

## Why
With a font that has the letters, Arabic and Hebrew printed in reverse order and unjoined, and Indic and Thai text with
misplaced signs, without an error or a warning. The library promises an error instead of a wrong document.

## What Changes
- Text in a right-to-left or complex script fails validation or rendering, naming the script, the character, the field and the
  line, whatever font is declared, fallback fonts included.
- Currency signs from the blocks of these scripts (`฿`, `៛`) still print.

## Non-goals
- Setting these scripts: `ROADMAP.md` has the steps. Line breaking for Chinese and Japanese.

## Impact
- **A visible change**: such documents rendered (wrongly) and now fail. In the release notes.
- API and CLI: none. Specs: `pdf-rendering`.
