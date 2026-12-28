# Workflows

Two tiers for getting work done. Pick the cheapest one that fits.

| Tier | Use when | Agents | Rough cost | Invoke |
|---|---|---|---|---|
| **Direct** | Small or well-scoped: single-area fix, a few files, a tweak, a quick investigation | none (or one pinned `sonnet` helper) | minutes | just do it in the main session |
| **Quick** (`quick`) | Most 1-6 file changes with a testable or visible result: a feature slice, a fix, a tuning change, a content batch | 1 Opus does (plans, implements, updates its docs, writes the test and the scenario), 1 Sonnet builds, runs the targeted tests and films the change; on failure one Opus fix round and a re-verify | 2 agents happy path, 3-4 on failure | `args`: string or `{task, extraContext?, fullTests?}`; it stops with `too-big` if the task is larger |

Larger work: split it into quick-sized slices, or do it directly in the main session one phase at a time.

`cleanup-campaign` is separate: it runs the next task of `plans/CLEANUP.md`.

## The rule that always holds
**Codebase scouting is always Sonnet.** Whatever model the main session or the planner or implementers use, anything that only reads the code to map it (scouts, question answerers, surveys, fact-checks) is pinned to `model: 'sonnet'`. Any ad-hoc agent you spawn must also pass `model` explicitly; unpinned agents inherit the session model.

`quick` makes no commits.

## Tips
- Build with `dotnet build VoxelEngine.sln -c Release`; tests with `dotnet test OpenGLTest.Tests/VoxelEngine.Tests.csproj -c Release`.
