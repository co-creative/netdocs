## Context

The kit fixes most choices; these are the ones this repository had to make.

## Decisions

**D1. Assertions keep xUnit's meaning.** The tests were converted by a Roslyn rewriter, checked per test method
against the xUnit run (2,687 before and after). Collections are compared with
`IsEquivalentTo(expected, CollectionOrdering.Matching)` (same items, same order, as `Assert.Equal`), exceptions with
`Assert.ThrowsExactly<T>` (as `Assert.Throws<T>`; `Assert.ThrowsAny<T>` became `Assert.Throws<T>`), string
comparisons, comparers and messages (`Because`) are kept, and `Assert.Null`/`NotNull` stay synchronous where the
compiler needs the null-state. The two classes that redirect `Console` were one xUnit collection with
`DisableParallelization = true`, which runs alone; they are `[NotInParallel]` without a key, which TUnit also runs
apart from every other test.

**D2. The site host has no extension.** The old builder had nothing DocSite lacks. The docs link playground samples
with `playground/?sample=<name>`, and the site has no `sampleFolder` (the samples are embedded in the playground), so
DocSite doesn't check those names: `PlaygroundTests.Docs_PlaygroundSampleLinks_NameAPlaygroundSample` does.

**D3. The examples' PDFs are part of the site.** `tools/site-extras.sh` renders every example with the CLI into
`examples/`, kept by `kit site` (`site.keep`). The examples page links them with site links, which DocSite checks
when the folder is there; `examples` is an optional folder like `playground`, so a docs-only build passes.

**D4. Conformance stays out of `ci-extra.sh`.** The veraPDF check needs Docker and takes minutes; it runs in its own
workflow (`conformance.yml`) on every push to `master`, weekly and by hand, instead of in every CI and release run.

**D5. Names.** The repository and the README heading are `netdocs`; the site title, the package, the namespaces and
the `netpdf` command keep their names.

## Risks

- `kit check` runs with the latest kit, weekly too: a new kit release fails CI here until `kit update` is run. That
  is the signal, by design.
- The page snapshots in `tools/ci-extra.sh` no longer upload a review artifact when they fail in CI; run
  `tools/snapshot-examples.sh` locally to review.
