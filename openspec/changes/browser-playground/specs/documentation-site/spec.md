## ADDED Requirements

### Requirement: Playground on the site
The site build SHALL publish the playground under `/playground/` and link it from the site navigation. A docs build
without the playground SHALL still pass its link check.

#### Scenario: Site with playground
- **WHEN** `tools/build-site.sh` builds the site
- **THEN** `/playground/` serves the playground and the navigation links to it

#### Scenario: Docs-only build
- **WHEN** the site generator builds `docs/` without the playground folder
- **THEN** links to the playground are not reported as broken
