## MODIFIED Requirements

### Requirement: No overwrite without force
A command SHALL NOT replace an existing output file unless `--force` is given, including a file that appears while
the command runs. Two exceptions SHALL apply, each only to files the command names in its documentation: a command's
own working files (`template snapshot`'s `*.received.svg` and `review.html`), which it replaces on every run, and
approval (`template snapshot --approve`), which replaces and deletes approved pages because that is what it is for.
`template fix` rewrites its template in place because that is what it is for, and SHALL show the change
(`--dry-run` writes nothing).

#### Scenario: File created during a render
- **WHEN** an output file is created by another process after the render started and before it commits, without `--force`
- **THEN** the command fails with exit code 1 and the other file is unchanged

#### Scenario: Snapshot replaces its own working files
- **WHEN** `template snapshot` runs twice on a changed template without `--force`
- **THEN** the second run replaces the `*.received.svg` files and `review.html` and leaves every approved page unchanged
