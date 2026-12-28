---
name: co-creative-library-coding
description: "Design and coding guidelines for the co-creative .NET libraries on nuget.org: public API design, compatibility and versioning, target frameworks, trimming and AOT, dependencies, performance claims, errors and tests. WHEN: adding or changing public API, writing or reviewing library code, adding a dependency or a target framework, optimizing, or deciding whether a change is breaking."
metadata:
  author: co-creative
---

# Coding guidelines for libraries

A library runs in programs its author never sees. Optimize for a **small API that is hard to misuse and that can stay
the same for years**; the code behind it may change freely. The repository's own rules (`AGENTS.md`) go first where
they say something else.

## Public API

- **Everything public is a promise.** Make types and members `internal` until a user needs them, and classes `sealed`
  unless inheritance is designed and tested.
- **Start from the call.** Write the example for `docs/` first; if it needs explaining, change the API. The common case
  takes one call, options come after it with sensible defaults.
- **Options grow, signatures don't.** Put settings that will multiply in an immutable options record. Adding an
  optional parameter to a public method breaks compiled callers: add an overload.
- **Results are immutable** and safe to share between threads. Say so in the XML docs when a type is not thread-safe.
- **Follow .NET:** the names, `Try...` and `...Async` patterns, `CancellationToken` last, `IEnumerable<T>` for lazy and
  `IReadOnlyList<T>` for materialized results, and the disposal rules a .NET developer expects.
- **Leave out what callers can do themselves.** No logging, configuration or dependency injection of its own unless
  that is what the library is for.
- Mark API that may still change with `[Experimental]` and its own diagnostic ID, and explain it on a page.

## Compatibility

| Change | Version |
|---|---|
| Remove or rename public API, change a signature, a return type or a default value | Major |
| Different results or exceptions for the same valid input | Major, unless it fixes a bug the documentation contradicts |
| Add a member to a public interface that users implement | Major, unless it has a default implementation |
| Drop a target framework | Major |
| New API, new overload, new target framework | Minor |
| Fix, faster code, documentation | Patch |

- Before a removal, mark the member `[Obsolete]` with what to use instead, in a minor version when there is one.
- Package validation finds binary breaks, not changed behaviour: tests that pin the behaviour do.
- Never silence package validation to get a release out. If the break is meant, it is a major version with a
  `MIGRATING_TO_<N>.md` page.

## Targets, trimming and AOT

- Add a target framework only for users who need it or for an API that pays for itself, and test every target that
  ships. Keep `#if` in few places, behind one internal method.
- Prefer source generators and static code over reflection. Where reflection stays, annotate it
  (`[RequiresUnreferencedCode]`, `[RequiresDynamicCode]`) and offer a way without it.
- Code the playground uses also runs in the browser: no threads, files or operating system calls on that path.

## Dependencies

- Every dependency becomes the user's. Prefer the framework, then a few lines of own code, then a package.
- A new dependency needs a reason in an OpenSpec change, a permissive licence, and no types of its own in the public API.
- Tools, tests, the site and the playground may use more; what ships in the library package may not.

## Errors

- Check arguments at the public edge (`ArgumentNullException.ThrowIfNull` and the like), before any work starts and
  also for lazy results.
- Say what is wrong, where (line, field, position) and what to do. Users search for these texts and agents act on them:
  add the frequent ones to "Errors and their fixes" in `docs/FOR_AGENTS.md`.
- Offer a `Try...` method or a result for failures that are part of normal use. Never swallow an exception or write to
  the console.

## Performance

- Measure first, with BenchmarkDotNet, against the last release. No claim in the README, the docs or the package without
  a result in the repository.
- Look at allocations as well as time: work on spans and ranges, and create strings once, for the result.
- Readable code first; keep the fast version where a benchmark shows it matters, with a comment that says why.
- Use `ConfigureAwait(false)` in library code.

## Tests

- Test through the public API. Every bug fix starts with the test that shows it.
- Compare with a reference where one exists (a specification's examples, another implementation, the previous version),
  and use property tests for round trips such as read and write.
- The examples in `docs/` compile and run in the tests; a new feature comes with one.
- Results are the same on every operating system and in every culture: pass `CultureInfo` on purpose, and fix the order
  of anything written.

## Before you finish

1. Is anything public that needn't be? Does every public member have XML docs?
2. Is it breaking? Then ask before going on.
3. Do the page in `docs/`, `docs/FOR_AGENTS.md` (and the skill made from it) and `## Unreleased` say what changed?
4. Do the command and the MCP server need the same change?
