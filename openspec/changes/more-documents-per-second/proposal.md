# More documents per second on a server

## Why
A server renders many documents at the same time, and then the garbage collector decides how many. While it works it stops every thread, and
a render gives it much to do. Rendering a 17-page report on 24 threads is hardly faster than on one with the default collector.

`tools/measure-memory/throughput.cs`, 24 processors (Ryzen 9 9900X3D), .NET 11, library 1.5.0:

| Document | Allocated | Collector | 1 thread | 4 | 12 | 24 | Pause at 24 | Peak heap at 24 |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| Invoice, 1 page | 0.82 MB | workstation | 504/s | 2,804/s | 5,686/s | 5,585/s | 21% | 55 MB |
| | | server | 609/s | 2,718/s | 5,606/s | 6,228/s | 12% | 43 MB |
| Report, 17 pages | 9.6 MB | workstation | 158/s | 281/s | 210/s | 166/s | 66% | 109 MB |
| | | server | 153/s | 372/s | 798/s | 1,117/s | 38% | 215 MB |
| Table, 10,000 rows, 400 pages | 271 MB | workstation | 3.5/s | 4.8/s | 5.7/s | 5.1/s | 65% | 986 MB |
| | | server | 3.8/s | 11.4/s | 17.9/s | 24.7/s | 50% | 2,109 MB |

Runs differ by up to about 30%, most on one thread. "Pause" is the share of the time in which every thread stands still.

## Where it comes from
Allocations sampled by the runtime, by the method that makes them:

| | Invoice | Report | Table |
|---|---:|---:|---:|
| Binding the data | 8% | 10% | 31% |
| Layout | 29% | 75% | 58% |
| Writing the PDF | 54% | 12% | 10% |

- **Invoice:** embedding its fonts. Making the subsets 22%, compressing streams 11%, and reading the same font file again for each render 7%.
- **Report:** splitting text into words and lines, 52%. `TextLayouter.SplitWords` alone is 30%: a string and an object for every word and every space.
- **Table:** the same text code 30%, binding cells and their data paths about 30%.
- **All three:** `PdfNumber.Format` makes a string for each number, about 5% of the report and the table.

## What Changes
Nothing in templates, API or output: every step keeps every byte. In this order, each step measured and committed by itself:

1. **Words as ranges** of the text they come from, made into strings only for the finished line (report, table).
2. **Parsed fonts kept with the template**, which is immutable and shared between threads already (invoice).
3. **Font subsets and compressed streams** written into reused buffers instead of new arrays and copies (invoice).
4. **Numbers** written straight into the page content (all).
5. **Binding:** a cell's placeholders parsed once per template instead of per row, and data paths made only where the layout report asks
   for them (table).
6. **Documentation:** a section about servers. The server collector already gives 5 to 7 times as many reports and tables per second on 24 threads,
   and ASP.NET Core uses it by default; a worker service or a console program has to turn it on.

**Goal:** about a third less allocated for each of the three: invoice 0.55 MB, report 6 MB, table 170 MB. These are estimates from the shares
above, not promises. A step that gains less than 3% for every document isn't worth its code and is left out.

## Result
Allocated per render, as `AllocationTests` measures it (Release), and the documentation has the documents per second:

| After step | Invoice | Report | Table |
|---|---:|---:|---:|
| Before | 857 KB | 10.1 MB | 285 MB |
| 1. Words as ranges | 838 KB | 7.4 MB | 230 MB |
| 2. Fonts kept (72 KB more per template) | 719 KB | 7.4 MB | 230 MB |
| 3. Reused buffers | 385 KB | 7.2 MB | 226 MB |
| 4. Numbers | 339 KB | 6.4 MB | 202 MB |
| 5. Binding | 254 KB | 6.2 MB | 129 MB |

Runs of `throughput.cs` differ too much to compare one step with the next. Old and new library in turns, server collector: 726 to 780 reports
per second before and 920 to 966 after, on 24 threads; on one thread 7.2 to 8.4 ms before and 6.5 to 6.7 ms after.

## Compared: writing page by page

| | Fewer allocations (this change) | Page by page |
|---|---|---|
| Invoice | Up to about a third less | Nothing: one page is held anyway |
| Report | The largest gain | Little |
| Table | A third less for the collector | Up to 23 MB of the 36 MB held by a render, and less for the collector to keep |
| Who benefits | Every caller, without a change | Only who chooses it: no `{pages}`, no table of contents, and a failing render has written part of its PDF |
| Risk | Slower or less clear code in a step, seen by measuring | Output in another order, a second path through layout and writer |

So fewer allocations first. Page by page is worth another look for tables of thousands of rows on a busy server (2 GB at 24 threads), with
these numbers taken again afterwards. It stays on the roadmap.

## Decisions
- **No pool that callers must return to**, and no new option.
- **Reused buffers have a limit** (1 MB), so one large document doesn't hold memory for good.
- **Kept fonts** hold their parsed tables as long as the template lives. The bytes are already kept; what is added is to be measured.
- **Tests guard allocations, not speed:** allocated bytes hardly differ between machines, documents per second do.

## Impact
- Patch or minor version. Public API, CLI, dependencies and targets: none. Everything also has to run in the browser, on one thread.
