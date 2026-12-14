## MODIFIED Requirements

### Requirement: Platform independence
Rendering the same template and data SHALL produce the same layout on Windows, Linux and macOS, and in the browser
(Blazor WebAssembly), without native libraries. The library SHALL use no API that the browser doesn't support.

#### Scenario: Linux CI renders the examples
- **WHEN** the test suite runs on a Linux runner
- **THEN** the shipped examples render and their text reads back correctly

#### Scenario: Browser renders the same bytes
- **WHEN** the invoice example is rendered in Blazor WebAssembly with the same template, data and assets
- **THEN** the PDF is byte-identical to the one rendered on the desktop

#### Scenario: Browser-unsupported API
- **WHEN** library code calls an API that is unsupported on the browser platform
- **THEN** the build fails
