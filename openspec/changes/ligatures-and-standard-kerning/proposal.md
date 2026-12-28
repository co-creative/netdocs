# Ligatures, and kerning for the standard fonts

## Why
Two gaps against other tools: `fi` and `fl` collide in many book fonts, and text in Helvetica or Times isn't kerned while declared
fonts are.

## What Changes

```yaml
theme:
  ligatures: true             # fi, fl, ffi, ffl of declared fonts
  kernStandardFonts: true     # Helvetica and Times
```

## Decisions
- **Both off by default**: each changes the look or the line breaks of existing documents. Kerning can become the default in 2.0.
- **Ligatures** come from the font's `GSUB` `liga` feature, for Latin letters only; a font without them prints as before. Not in code, not in
  fixed-pitch fonts, not across a change of style, and never over a place where a word is broken. Copied and searched text keeps its letters.
- A glyph that stands for several characters goes through `IFontMetrics.Shape`, the one place that makes glyphs. The SVG pages get the
  same ligatures in their font subsets.
- **Kerning pairs** come from the same Adobe AFM files as the widths, reduced to the WinAnsi characters. Their licence is already in the
  package and allows this; the notice says what was taken. Courier is fixed-pitch and has none. No kerning beside a space.

## Impact
- Not breaking. Template format: two theme properties. CLI and API: none. No dependency; the pairs add to the assembly's size (measured).
- Left out: other features (`dlig`, `smcp`, `onum`), ligatures in the standard fonts, whose encoding has none, and a setting per style.
