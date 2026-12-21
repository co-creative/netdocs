## 1. Package

- [ ] 1.1 Agree the package ID with the owner and check that it is free on nuget.org
- [ ] 1.2 Make the CLI's types `internal`
- [ ] 1.3 `IsPackable`, `PackAsTool`, `ToolCommandName`, `PackageId`, description, tags and MIT licence in the project file
- [ ] 1.4 `Net.Code.Pdf/README.md`: install, the main commands, connecting `netpdf mcp`
- [ ] 1.5 `THIRD-PARTY-NOTICES.txt` and the library's data notices in the package; test against the redistributed packages

## 2. Release and CI

- [ ] 2.1 Add the package to `kit.json`, run `kit sync`, review the generated changes; `kit check` passes
- [ ] 2.2 `tools/ci-extra.sh`: pack, check licence and notices, install from a local source, run `--version` and a render

## 3. Docs and rules

- [ ] 3.1 `INSTALL.md`, `QUICKSTART.md`, `CLI.md`, `agents.md`, `FOR_AGENTS.md`, `templating/cli-examples.md`, both READMEs
- [ ] 3.2 Release notes under `## Unreleased`
- [ ] 3.3 `.apm/instructions/netdocs.instructions.md` (then `apm compile`) and `openspec/config.yaml`

## 4. Before the first release with the tool

- [ ] 4.1 Owner: confirm that the nuget.org trusted publishing policy covers the new package ID
