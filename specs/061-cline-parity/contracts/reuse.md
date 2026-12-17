# Contract — reuse inventory

**Scope**: the FR-100 audit. Every row names what this program reuses instead of rebuilding, the file that
uses it, and the test that would fail if the reuse were replaced by a second implementation.

| Capability | Source (existing) | Used by | Proof |
|---|---|---|---|
| Unified diff text | `Domain/Text/UnifiedDiff.cs` | `DiffRenderer` over a `ToolCallItem` (P0 phase 5) | `SyntaxAndDiffTests` and `UnifiedDiffTests` parse the existing format; no second diff algorithm in `src/` (audited T063a) |
| Event stream and port | `Domain/Agents/AgentEvent.cs`, `IAgentObserver` | `TranscriptBuilder`, `TuiObserver` (`WebObserver` is P5) | `TranscriptBuilderTests`; `ArchitectureTests.ThePresenterImplementsTheObserverPort…` |
| Approval vocabulary | `Domain/Agents/Approval.cs` | `ApprovalItem`, `TuiApprover` (phase 7) | `TranscriptBuilderTests.AnApprovalStaysOpenUntilItIsAnswered` |
| Session format | `Infrastructure/Sessions/JsonFileSessionStore.cs` | history/fork/export (P4) | `SessionStoreTests` stays green; no second writer |
| Model metadata | `Infrastructure/Providers/ModelCatalog.cs` | model picker (phase 7), status bar | `ModelCatalogTests` |
| Pricing | `Infrastructure/Providers/ModelPricing.cs`, `CostReport.cs` | status bar, `/cost` | `ModelPricingTests`; one price table |
| Tool catalogue | `Application/ToolRegistry.cs`, `ITool.Definition` | palette, help, web list (P5) | `ToolRegistryTests`; no hand-written list |
| Path safety | `Domain`/`Infrastructure` `PathSafety` | `@file` completion (P1) | `PathSafetyTests` stays green |
| Ignore rules | `Domain/GitIgnoreMatcher.cs` | completion and the scanner | `GitIgnore`/index tests; one matcher |
| Scripted providers | `Infrastructure/Providers/DemoChatModel.cs`, recorded frames | every UI test | No test needs a key or a socket |
| Test fixtures | `GitSandbox`, `ToolTestWorkspace`, `CliBinary` | TUI/web tests | Reused, not copied |
| Durable stores | SharpCoreDB (already referenced by the index) | schedules/teams/history index (P4–P6) | No new package in `Directory.Packages.props` |

## Rules

- A capability in this table is **composed**, not copied. A second implementation needs a paragraph in
  `plan.md` §10 (Complexity Tracking) and a line here saying why.
- A row moves from "planned" to "used by" only when the file that uses it exists; the audit at T063a is
  checked against this table, not against memory.
