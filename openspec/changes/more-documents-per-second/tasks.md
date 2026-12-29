## 1. Before
- [x] 1.1 A test per document (invoice, report, table) with its allocated bytes as the limit, 10% above the current number

## 2. Steps, each with `tools/compare-output` identical, `throughput.cs` run before and after, and a lower limit in the test
- [x] 2.1 Words as ranges in `TextLayouter`
- [x] 2.2 Parsed fonts kept with the template, with a test that renders in parallel
- [ ] 2.3 Reused buffers for font subsets and streams
- [ ] 2.4 `PdfNumber` into the content buffer
- [ ] 2.5 Placeholders parsed once, data paths only for the layout report

## 3. Afterwards
- [ ] 3.1 The table of `throughput.cs` again, on both collectors, in the documentation with the machine it ran on
- [ ] 3.2 "On a server" in the library's guide: one template for all threads, the server collector, a limit on parallel large documents
- [ ] 3.3 Release notes; the numbers in the roadmap's memory item, and a decision about page by page
