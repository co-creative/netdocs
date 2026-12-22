## 1. Implementation

- [x] 1.1 Name patterns with `{{ field }}`, numbered snapshot names, messages for a missing name
- [x] 1.2 Record numbers from 1 in the CLI, the check JSON and the MCP tools
- [x] 1.3 `failuresOnly`, `case` and `statesOnly`
- [x] 1.4 The CJK case; the examples' known limits
- [x] 1.5 Messages: missing glyph, undeclared field, inline template; filters that suit the field in completion
- [x] 1.6 Prompt, the prompt as a resource, docs, release notes
- [x] 1.7 From the retest: unknown arguments refused, `record` and `case` in every result, data paths in font errors,
      an example review, hints for name patterns

## 2. Verification

- [x] 2.1 Tests, `tools/ci-extra.sh`, `kit check`, the site build
- [x] 2.2 An agent repeats its test with the new build (items 1.7 came from it)
- [x] 2.3 The agent confirms the fixes of 1.7; `validate` now also finds a glyph a declared font lacks
