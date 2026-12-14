# output-safety Specification

## Purpose
TBD - created by archiving change review-hardening. Update Purpose after archive.
## Requirements
### Requirement: No overwrite without force
A command SHALL NOT replace an existing output file unless `--force` is given, including a file that appears while
the command runs.

#### Scenario: File created during a render
- **WHEN** an output file is created by another process after the render started and before it commits, without `--force`
- **THEN** the command fails with exit code 1 and the other file is unchanged

### Requirement: All or nothing
When a command that writes several outputs fails, the files that existed before SHALL be unchanged, and no new
outputs, temporary files or created directories SHALL remain.

#### Scenario: A move fails halfway through the commit
- **WHEN** the second of three outputs cannot be moved into place
- **THEN** the first output is restored to its previous content, no temporary files remain, and the command fails

