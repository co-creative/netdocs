# output-safety Specification

## Purpose
TBD - created by archiving change review-hardening. Update Purpose after archive.
## Requirements
### Requirement: No overwrite without force
A command SHALL NOT replace an existing output file unless `--force` is given, including a file that appears while
the command runs. Three exceptions SHALL apply, each only to files the command names in its documentation: a command's
own working files (`template snapshot`'s `*.received.svg` and `review.html`), which it replaces on every run;
approval (`template snapshot --approve`), which replaces and deletes approved pages because that is what it is for;
and `template fix`, which rewrites the template it is given in place because that is its purpose, prints every
change it makes, and with `--dry-run` writes nothing.

#### Scenario: File created during a render
- **WHEN** an output file is created by another process after the render started and before it commits, without `--force`
- **THEN** the command fails with exit code 1 and the other file is unchanged

#### Scenario: Snapshot replaces its own working files
- **WHEN** `template snapshot` runs twice on a changed template without `--force`
- **THEN** the second run replaces the `*.received.svg` files and `review.html` and leaves every approved page unchanged

#### Scenario: Fix rewrites its template
- **WHEN** `template fix --template t.md` runs without `--force` on a template with a safe fix
- **THEN** `t.md` is rewritten with the fix, the change is printed, and no other file is written

#### Scenario: Fix dry run writes nothing
- **WHEN** `template fix --template t.md --dry-run` runs
- **THEN** `t.md` is unchanged and the diff is printed

### Requirement: All or nothing
When a command that writes several outputs fails, the files that existed before SHALL be unchanged, and no new
outputs, temporary files or created directories SHALL remain.

#### Scenario: A move fails halfway through the commit
- **WHEN** the second of three outputs cannot be moved into place
- **THEN** the first output is restored to its previous content, no temporary files remain, and the command fails

