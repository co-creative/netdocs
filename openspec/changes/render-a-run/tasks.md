## 1. Images (1.5.1)
- [x] 1.1 A test with a provider that counts its reads, for one document and for a run of `netpdf`
- [x] 1.2 One read per document: the check passes the image on to the drawing
- [x] 1.3 Images kept for a run of `netpdf template render`, only those the template names; tests for the release, and for images from the record

## 2. Allocations (1.5.1), each step with `tools/compare-output` identical, measured, and a lower limit in the test
- [ ] 2.1 Reused lists in line breaking
- [ ] 2.2 Table cells and rows without LINQ and closures

## 3. Finish 1.5.1
- [ ] 3.1 Release notes, and the new numbers in "On a server"
- [ ] 3.2 A line in "On a server": with an `InMemoryAssetProvider`, `Render` reads nothing from disk
- [ ] 3.3 Measure how often two documents of a run use the same characters of a font, and record whether keeping subsets is worth a change

## 4. `RenderAll` (1.6.0, after 1.5.1 is released)
- [ ] 4.1 `RenderAll` with settings per record, with tests for the order, stopping early, a failing record and equal bytes
- [ ] 4.2 `LIBRARY_USAGE.md` ("Parse Once, Render Many"), `FOR_AGENTS.md` and the skill made from it, release notes
