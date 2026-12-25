# Design

- **Glyph ids stay**, as in the TrueType subset, so text, `/W` and `ToUnicode` don't change. An outline that isn't used
  becomes a lone `endchar`, a subroutine that isn't called a lone `return`; subroutine numbers and their bias stay.
- **Which subroutines are used** is found by running each kept outline: its operand stack, its hint count (for the length of
  `hintmask`) and its calls, nothing else.
- **When in doubt, whole.** An outline that computes a subroutine number, uses the deprecated accent form of `endchar`, or
  can't be read gives no subset: the font is embedded as before. A subset is never a guess.
- The CFF table is written anew with its Top DICT, strings, charset and Private DICT; the encoding (unused in OpenType) and
  unique ids (invalid after a change) are left out. The OpenType wrapper and `FontFile3 /OpenType` stay, since veraPDF and
  viewers accept them today.
