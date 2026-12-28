---
name: co-creative-library-specs
description: "Spec-driven workflow for the co-creative .NET libraries with OpenSpec: when a change needs a spec, and how to propose, apply and archive it. WHEN: starting a feature, changing public API or behaviour, adding a dependency or a target framework, or when the user mentions specs, proposals, openspec or /opsx."
metadata:
  author: co-creative
---

# Spec-driven work with OpenSpec

A material change starts as a **change proposal** in `openspec/changes/<name>/` before code: proposal (why, what,
impact), design (decisions, risks), specs (requirements with scenarios) and tasks. When the work is done, the change is
archived and its requirements merge into `openspec/specs/`, the living description of what the library does.

## When to use it

| Use a change | Skip it |
|---|---|
| New feature, or new public API beyond an overload | Bug fix that restores documented behaviour |
| Breaking change, or different results for the same input | Refactoring or faster code with the same behaviour |
| New dependency, or a target framework added or dropped | Dependency updates |
| New command, MCP tool or output format | Documentation, tests and playground texts |

## Workflow

1. **Propose:** `openspec new change <kebab-name>`, then write the artifacts (`openspec instructions <artifact>
   --change <name>` gives the template). Keep it short, and state:
   - the call a user will write, as a code example;
   - whether it is breaking, and so the version it needs;
   - the effect on dependencies, targets, trimming and AOT;
   - what it leaves out.
2. **Validate:** `openspec validate <name>`. Requirements use `SHALL` or `MUST` and have at least one `#### Scenario:`.
3. **Agree** with the user before you implement it.
4. **Apply:** task by task; tick `- [x]` in `tasks.md` as you go, and update the design when reality differs.
   Documentation and `## Unreleased` are tasks too.
5. **Archive:** `openspec archive <name> -y` when all tasks are done or explicitly moved to another change.

`openspec/config.yaml` holds the context of the repository. If the command is missing: `npm install -g
@fission-ai/openspec`.
