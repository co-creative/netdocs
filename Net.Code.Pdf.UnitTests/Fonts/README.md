# Test fonts

Made by `tools/make-test-fonts.py` from fonts in `example/fonts`, under the SIL Open Font License 1.1. Both
source fonts reserve their names, so the modified fonts are renamed:

- `TestWeb-Regular.ttf`, `.woff`, `.woff2`: a subset of Lato Regular (`OFL-Lato.txt`), named "Test Web".
- `TestCff-Regular.otf`: a subset of Source Sans 3 Regular (`OFL-SourceSans3.txt`) with CFF outlines, named
  "Test Cff".
- `TestCffSubrs-Regular.otf`: the same characters of Adobe's Source Sans 3 `.otf` (3.052R, `OFL-SourceSans3.txt`), with its
  own hinted CFF outlines and subroutines, named "Test Cff Subrs".

Test data only: never packed.
