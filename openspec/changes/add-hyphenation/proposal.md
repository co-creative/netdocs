# Automatic hyphenation

## Why
Issue #4, item 2. Justified text in a narrow column gets wide gaps when words can't break, most of all in Dutch and
German with their long compounds. Today only a soft hyphen typed in the text breaks a word.

## What Changes
- **`theme.hyphenate`:** `true` hyphenates paragraphs, list items, quotes, captions and notes in the language of
  `culture`; a language (`nl`, `fr`, `de`, `en-US`, `en-GB`) does so in that language; `false`, the default, doesn't.
- **`hyphenate` in a text style** (`styles.paragraph`, `styles.quote`, `styles.h1`, ...) takes the same values and wins
  over the theme. Headings are hyphenated only when their own style says so.
- Break points come from the TeX (Liang) hyphenation patterns of the hyph-utf8 project, embedded in the library.
- A word with a soft hyphen keeps its own break points only. At most three lines in a row end in a hyphen.

## Non-goals
- Table cells, code, the table of contents, the header and footer and SVG text: they keep whole words.
- Other languages; more can be added with their patterns when asked for, if the licence allows it.
- Several languages in one document beyond one per style, a user dictionary, and paragraph-wide line breaking
  (Knuth-Plass): lines are still filled one by one.

## Impact
- Template format: two new optional keys, not breaking. CLI and public API: no change. Output without the key: unchanged.
- Specs: `markdown-templates` (the keys), `pdf-rendering` (where words break).
- Dependencies: none. Bundled data: the patterns, MIT (nl, fr, de, en-GB) and a permissive notice (en-US), with
  `HYPHENATION-NOTICE.txt` packed in both packages. They add about 0.4 MB to the library before compression.
