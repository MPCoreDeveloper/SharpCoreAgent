# Implementation Plan: Cline parity — the look, the feel, the capabilities

**Feature**: `061-cline-parity`
**Status**: planned 2026-12-16. No production code has been written; this document is the decision
record and the execution plan for P0–P8.
**Companions**: [`spec.md`](spec.md) (what and why), [`tasks.md`](tasks.md) (P0: 63 tasks across 11 phases;
P1–P8 generate theirs when their spec is approved), [`../000-parity-roadmap.md`](../000-parity-roadmap.md)
(rounds 0–23 and the decision record this program extends).

---

## 1. How this plan was made

Two codebases were read on 2026-12-16, not recalled.

**`D:\cline-main`** (Apache-2.0). What was read and what it established:

| Read | Established |
|---|---|
| `README.md`, `apps/cli/README.md` | Four surfaces, one core: VS Code webview (React), CLI (OpenTUI + React 19), Tauri desktop, Node SDK. CLI flags, modes, connectors, schedules, zen/hub. |
| `apps/cli/package.json` | `@opentui/core`/`@opentui/react` 0.4.3, React 19.2.4, `@clack/prompts`, `fzf`, `marked`, `commander`, `zod`. |
| `apps/cli/src/tui/**` (≈120 files) | A real application shell: `root.tsx`, `views/chat-view.tsx`, `home-view.tsx`, `history-view.tsx`, `config-view.tsx`, `components/{input-bar,status-bar,chat-message-list,tool-output,inline-tool-response,queued-prompts,toast,robot-animation}.tsx`, `components/dialogs/*` (approval, palette, provider, theme, MCP, skills, checkpoints, help, config, account, ask-question), `utils/{diff,syntax-style,image-paste,pasted-snippets,hydrate-messages,terminal-title}.ts`. |
| `apps/cli/src/tui/themes.ts`, `palette.ts` | Eleven themes; accents `act #79b8ff`, `plan #ffea7f`, `success #99e89b`, `error #ef4444`; dark background `#14161b`, light `#ffffff`; OKLAB-derived diff tint, input background, selection contrast. |
| `apps/cli/src/tui/components/status-bar.tsx` | Exact status model: model name, 6-cell `█` context bar, `(tokens) $cost`, workspace + `(branch)`, `N files +A -D`, `● Plan / ○ Act (Tab)`, auto-approve `⏵⏵ … (Shift+Tab)`. |
| `apps/cli/src/tui/components/input-bar.tsx` | Composer: `❯`, top/bottom single-line rules, 1–5 row growth, word wrap, Enter submits, Shift/Ctrl/Meta+Enter newline, Ctrl+V image paste, atomic markers for large paste. |
| `docs/usage/tui.mdx`, `docs/core-workflows/*`, `docs/features/*`, `docs/customization/*`, `docs/tools-reference/*` | Key map (Tab, Shift+Tab, Ctrl+C, Ctrl+D, Ctrl+L, Ctrl+K), slash commands, plan/act, auto-approve categories, rules sources and `paths:` conditionals, skills progressive loading, checkpoints, subagents, multi-root, Jupyter. |
| `docs/resources/deprecations.mdx` | Focus Chain and `.clineignore` are deprecated by Cline itself — not to be ported. |
| `docs/sdk/events.mdx`, `docs/sdk/architecture/overview.mdx` | Host-facing event taxonomy (`content_*`, `iteration_*`, `usage`, `notice`, `done`, `error`) and the package layering (`core → agents → llms → shared`). |
| `apps/vscode/webview-ui/src/components/**` | The webview information architecture: `chat/{chat-view,task-header,auto-approve-menu}`, `settings/sections/*`, `mcp`, `cline-rules`, `history`, `marketplace`, `account`, `workflows`, `common/{MarkdownBlock,CodeBlock,MermaidBlock,Thumbnails,ScreenReaderAnnounce}`. |

**`D:\repos\MPCoreDeveloper\SharpAgent`**. What exists today, measured:

| Area | Files | Size |
|---|---|---|
| `SharpCoreAgent.Domain` | 60 | conversation, tools, model, index, agents, sessions — BCL only |
| `SharpCoreAgent.Application` | 13 | `CodingAgent.cs` 1,089 lines, `AgentSession.cs`, `PromptLibrary.cs`, `ToolRegistry.cs`, `VerifyGate.cs` |
| `SharpCoreAgent.Infrastructure` | 90+ | providers (DeepSeek, Grok, OpenAI-compatible, demo), tools (29+), MCP client/server, index bridge, sessions, checkpoints, web |
| `SharpCoreAgent.Cli` | 40+ | `CliOptions.cs` 2,802 lines, `ChatCommand.cs` 1,737, `ConsoleObserver.cs` 564, `AnsiTheme.cs` 147, `Ui/` (index panel), `Serve/` (chat page) |
| Tests | 130+ classes | xUnit v3 on Microsoft.Testing.Platform, ~1,900 cases |
| Specs | 61 folders | `000-parity-roadmap.md` (1,059 lines), constitution 1.2.0 |

The gap is therefore not engine capability. It is presentation, context and the surfaces that make
capability usable: a session that looks alive, a prompt that knows the repository, a review that
shows the change, and a project that brings its own rules.
---

## 2. What Cline does that is worth porting — and what is not

### 2.1 The five things that make Cline feel like Cline

1. **A session is a place, not a printout.** Alt-screen, a transcript you can scroll, a composer that
   stays put, a status bar that never moves. The eye learns where to look once.
2. **Mode is visible everywhere.** Plan and Act are not a flag you remember; they are a colour, a
   glyph and a word in the status bar, the composer frame, and the input placeholder. Per-mode models
   make the colour honest.
3. **Every action is reviewable before it lands.** A destructive call raises a panel with a diff; a
   change that landed can be restored from a checkpoint; a task can be forked. The transcript keeps
   the decision, not just the outcome.
4. **The prompt is a workspace object.** `@file`, `@folder`, `@problems`, `@git`, `/commands`, image
   paste. Typing a path is the slow path.
5. **The clone carries its conventions.** Rules files, conditional rules, skills, workflows. The agent
   arrives already knowing the house style, and the developer can see and toggle what is loaded.

### 2.2 What is deliberately not ported

| Cline thing | Why not |
|---|---|
| React/Ink/OpenTUI renderer | A Node runtime inside a .NET tool; it is the stack, not the design. |
| VS Code webview + extension host | A TypeScript product; the capability (a rich chat panel) is delivered as a loopback SPA instead. |
| Tauri desktop app as Cline builds it | Native shell + Next.js + Bun sidecar: three runtimes. Replaced in P8 by a C# shell that hosts the same SPA. |
| Cloud sandboxes, Kanban, marketplace backend, Cline account | Server products; nothing local depends on them. |
| Focus Chain, `.clineignore` | Deprecated by Cline itself (`docs/resources/deprecations.mdx`). |
| Robot animation, brand artwork | Decoration that costs frames and ships assets this repository does not own. |
| Plugin loading (`Assembly.Load`, sandbox subprocess) | Principle III; tools and MCP are the seam. |
| Telemetry (PostHog) | Principle VIII. |

### 2.3 What SharpCoreAgent already does better and must keep

- **Verification gate.** `VerifyGate` + `IVerificationTool` (`dotnet_verify`, `python_verify`,
  `node_verify`) refuses to call a turn done after an edit it cannot prove. Cline monitors problems; it
  does not gate. Keep the gate and surface it in the UI as a verification row, never weaken it.
- **Evidence index with citations** (`path:start-end` + `sha256:`), the seven retrieval tools, the
  served evidence MCP server. Cline has search; this is evidence.
- **Budget as a first-class outcome** (`BudgetExhausted`, `/budget`, paused prompt). Keep it in the
  status bar and the resume flow.
- **Deterministic providers**: demo provider, scripted model, recorded HTTP stubs. Every new UI test
  rides on them, so no test needs a key.
- **Constitution**: proposition-shaped rules, public API snapshots, zero warnings, no telemetry. The new
  surfaces must not become the exception.

---

## 3. Principles for the port

1. **Port the contract, not the code.** Every Cline behaviour is restated in this repository's terms:
   an `ITool`, an `AgentEvent`, a setting, a spec.
2. **One loop, many renderers.** The loop never writes to a stream. Renderers consume events; a new
   surface adds no branch inside `CodingAgent`.
3. **No new runtime.** BCL + the three `Microsoft.Extensions` packages. A TUI library or a web
   framework is a decision, not a convenience (see Complexity Tracking).
4. **Determinism is a feature.** A key script plus a scripted model produces the same frames on every
   run; that is what makes a UI testable by someone who is not sitting in front of it.
5. **Accessibility before decoration.** Glyph or word for every colour; `NO_COLOR`; ASCII fallback;
   contrast computed in a test.
6. **Security at the surface.** The web UI is loopback + token + CSP; the TUI never executes text; rules
   are context, never authority.
7. **Small rounds.** Each round merges on its own, reverts on its own, and leaves a working binary.
8. **Reuse before build.** If this repository already has the capability, the round composes it instead
   of writing a second one. A second implementation needs a reason in this document, not a preference.
9. **SOLID is enforced, not promised.** Every boundary below has a test that fails when it is crossed;
   a design rule without a failing test is a comment.

---

### 3.1 Reuse before build — what already exists

The engine has spent 23 rounds accumulating exactly the primitives a UI needs. None of them is
rewritten in P0–P8; each is *composed*.

| Need | Already in this repository | How it is reused |
|---|---|---|
| Unified diff text | `Domain/Text/UnifiedDiff.cs`, `FragmentFinder.cs` | `DiffBlock` parses the existing output; it never diffs again |
| Path confinement | `PathSafety`, `Workspace` | `@file` completion and every dialog path goes through it |
| Ignore rules | `Domain/GitIgnoreMatcher.cs`, `GitIgnoreRule.cs` | file completion and the scanner share one matcher |
| Tool catalogue and schemas | `ToolRegistry`, `ITool.Definition`, `ToolNames` | palette, help and the web list are generated, never hand-copied |
| Model metadata | `ModelCatalog`, `ModelDescriptor` | model picker, capability checks, status bar |
| Cost | `ModelPricing`, `ModelPrice`, `CostReport` | `/cost`, the status bar and the web view read one source |
| Sessions | `JsonFileSessionStore`, `SessionSnapshot` | history/fork/export sit on the format that already resumes |
| Turn checkpoints | `ITurnCheckpoint`, `TurnCheckpointStore` | P2 makes the existing store persistent; the gate is unchanged |
| Streaming pipeline | `Channel<T>`, `IAgentObserver`, `AgentEvent` | one fold, every surface |
| Composition root | `SharpCoreAgent.DependencyInjection` | TUI, dialogs, web host and connectors register here |
| Scripted providers | `DemoChatModel`, recorded HTTP frames | every UI test, no key, no network |
| Test fixtures | `GitSandbox`, `ToolTestWorkspace`, `CliBinary`, `ScriptedMcpServer` | TUI/web tests reuse them instead of inventing harnesses |
| Evaluation | `eng/SharpCoreAgent.Evaluation` | scenario transcripts become frame goldens |
| Storage engine | SharpCoreDB (already referenced by the index) | new durable stores in P4–P6, no new package |

**Sibling repositories, reviewed** (the owner's C# family). Adoption is a decision with a reason, not a
default:

| Repository | Decision | Reason |
|---|---|---|
| **SharpCoreDB** | **Adopt (already in use)** for the index, and reuse for the new durable stores (schedule, team, history index). Transcripts stay JSON: people read them. | It is already a shipped dependency, ACID, one file, cross-platform — no new package and no invented persistence layer. |
| **SharpDispatch** | **Not adopted.** Take its idea — a handler registry over DI — not its package. | A dictionary-based registry plus the existing DI container is ~30 lines and keeps the BCL-only rule; `SharpDispatch` would be a new dependency for dispatch that is not hot. Revisit if hub dispatch becomes a bottleneck. |
| **ServiceMq** | **Not adopted.** | The hub already speaks HTTP + SSE and no cross-process queue exists in the design; durable replay is a connector concern, not an agent one. |
| **SharpCorePDF** | **Not adopted for P0–P8.** A "session as PDF" export is a possible P4 extension with its own decision. | No requirement in this program; `history export` is markdown/JSON. |
| **Posseth.UlidFactory** | **Not adopted.** | .NET 11 has `Guid.CreateVersion7()`: time-sortable, BCL, no package. |
| **SafeWebCore** | **Not adopted.** | `WebAddressPolicy` + `WebFetchHandler` already implement the SSRF and redirect rules this program needs; a second policy engine would be a second behaviour. |
| **posseth.maui.web.ui** | **Not applicable.** | P8 is Avalonia; MAUI would add a second UI stack for the same window. |

### 3.2 SOLID, mapped to this codebase

| Principle | Where it shows up | How it is enforced |
|---|---|---|
| **S**ingle responsibility | `TranscriptBuilder` folds only; each `IBlockRenderer` renders one item type; `Screen` owns cells and nothing else; `TerminalSession` is the only type that touches `Console`; `TuiChatLoop` orchestrates and renders nothing. `ConsoleObserver`'s ten-way `switch` is what this round removes. | An architecture test asserts no `System.Console` use outside `Cli/Tui/TerminalSession.cs`, and that `Application` contains no rendering type. |
| **O**pen/closed | A theme is data (`ThemeDefinition`); a block is `TranscriptItem` + `IBlockRenderer` registered for it; a tool is an existing `ITool`; a connector is `IConnector`; a highlighter is `ISyntaxHighlighter`. Adding one changes no host, no loop, no `switch`. | A test asserts every `TranscriptItem` subtype has exactly one registered renderer and that the renderer host contains no type test on a concrete block. |
| **L**iskov | Every `IAgentObserver`, `ITool`, `ITerminal` and `IConnector` is substitutable: one shared contract test runs against `NullAgentObserver`, `ConsoleObserver`, `TuiObserver` and `WebObserver` alike. | The contract test is parameterised by implementation; a reflection test asserts no shipped type throws `NotImplementedException`. |
| **I**nterface segregation | Narrow, consumer-owned ports: `IStatusProvider` (what the status bar reads), `ICompleter` (what the composer asks), `ISyntaxHighlighter` (one method), `IApprovalPrompt` (the dialog's whole contract), `IRenderTarget` (what a block may paint on). A dialog never receives `TuiHost`. | A test asserts each dialog constructor's parameters are interfaces or value types, never a host/root object. |
| **D**ependency inversion | `Application` depends on `Domain` abstractions; the TUI depends on `IStatusProvider`/`ICompleter`/`ITerminal`; `TimeProvider` is injected; nothing constructs an `HttpClient`, a `Console` or a `File` inside a feature. Composition happens once in `ServiceCollectionExtensions`. | An architecture test asserts `Application` has no `System.Net.Http`, `System.IO.File` or `System.Console` reference; a second asserts no `new HttpClient(` in `Application`/`Cli/Tui`. |

The architecture tests live in `tests/SharpCoreAgent.Tests/Architecture/ArchitectureTests.cs` and use
reflection over the built assemblies — no new package, no metaphor: a violation is a red test in the
build everyone already runs.

### 3.3 C#-native choices (the advantage of not porting TypeScript)

| Need | The C# answer | Why not a package or a hand-rolled copy |
|---|---|---|
| Sortable ids (sessions, checkpoints, schedules) | `Guid.CreateVersion7()` | Time-ordered by construction; no ULID dependency |
| Time in the spinner, budget clock and tests | `TimeProvider` + a hand-written `ManualTimeProvider` in tests | Deterministic frames without a testing package |
| Escape and markdown scanning | `[GeneratedRegex]` | Compiled at build, allocation-free, AOT-friendly |
| Keymap, keyword and palette lookups | `FrozenDictionary`, `SearchValues<char>` | O(1) with no allocation on the hot path |
| UI state guard | `System.Threading.Lock` (.NET 9+) | Purpose-built lock type; no `object` boxing idiom |
| Wrapping and rendering | `Span<char>`, `ArrayPool<char>`, `Rune` | The 16 ms budget is a measurement, not a hope |
| Event coalescing | `Channel<T>` with drop-oldest, as `ServeHub` already does | One pattern across TUI and web |
| Streaming | `IAsyncEnumerable<T>`, `await foreach` | The turn is already a stream; no callback pyramid |
| JSON (dump, API, session) | `System.Text.Json` source generation | Trimming/AOT-safe and fast, already the repo's pattern |
| Resize on Unix | `PosixSignalRegistration` for `SIGWINCH`; size poll on Windows | No polling loop where the OS can tell us |
| Richer C# highlighting | Optional `RoslynSyntaxHighlighter` behind `ISyntaxHighlighter`; Roslyn is already linked for `uses_at`/`signature_at` | A better highlighter is an adapter, not a package; the regex one stays the default so startup does not pay for Roslyn |
| Desktop window | Avalonia (P8, separate artifact) | C# UI, one language, OS webview |

### 3.4 Modern C# 15 on .NET 11 — the house rules

The floor already exists and is enforced by the build: `SCA0001` refuses any target below `net11.0`, and
`src/Directory.Build.props` pins `LangVersion=preview`, `runtime-async=on`,
`AnalysisLevel=latest-recommended` and `WarningsAsErrors=nullable`. This program keeps every new line at
that level and turns "modern" into a checklist instead of a taste.

Verified on 2026-12-16 with SDK **11.0.101**: a `net11.0` project declaring `LangVersion=15` builds clean,
and this repository reports `LangVersion=preview`, `TargetFramework=net11.0`,
`AnalysisLevel=latest-recommended`, `Features=;runtime-async=on`.

| Area | Rule for every new file | Enforced by |
|---|---|---|
| Language level | File-scoped namespaces; primary constructors for services; `record`/`record struct` for messages; `required` + `init` for data; collection expressions (`[..]`); pattern matching over `if` chains; target-typed `new`; raw string literals; `field`-backed properties where they remove a backing field; `nameof` | The C# 15 compiler plus `.editorconfig` severities for the IDE rules this program relies on |
| Async | `async Task`/`ValueTask`, never `async void`; no `.Result`, `.Wait()` or `GetAwaiter().GetResult()` outside a documented top-level entry; `CancellationToken` last and honoured; `ConfigureAwait(false)` in libraries; `IAsyncEnumerable` for streams; `Channel<T>` for queues | CA2007/CA1849/CA2012 and `LanguageConventionTests` |
| Nullability | Nullable enabled and warnings are errors; `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrWhiteSpace`, `ObjectDisposedException.ThrowIf`; `!` only with a comment and a test that proves the invariant | `WarningsAsErrors=nullable` |
| Shape and immutability | `sealed` by default; `readonly struct`; `init` instead of a setter; no public mutable fields; `IReadOnlyList<T>` on the surface; `FrozenDictionary` for static lookups | Review plus CA rules |
| Performance | `Span<char>`/`Memory<T>` and `ArrayPool<char>` on the wrap/render path; no LINQ in the frame loop; no `string.Format` in a loop; `[GeneratedRegex]`; `SearchValues<char>`; no boxing in the key path | The frame-budget tests (T055) |
| Platform | `OperatingSystem.IsWindows()`/`IsLinux()`, never `#if WINDOWS`; P/Invoke only where the BCL has no answer, via `[LibraryImport]`, guarded and documented | `LanguageConventionTests` (no platform `#if` blocks in `src/`) |
| Reflection and AOT | No `dynamic`, no `Activator.CreateInstance` in product code, no reflection outside `ArchitectureTests`; source-generated JSON; no `MakeGenericType` on a hot path | `LanguageConventionTests` |
| Errors | Typed results for expected failures (the existing `ITool` pattern); exceptions only for programmer errors; no exception as control flow; no `catch (Exception)` without a rethrow or a typed report | Review plus Sonar |
| Analyzers | Keep `latest-recommended`, Sonar and PublicApiAnalyzers; add `.editorconfig` severities only for the rules this program depends on, so a violation is a build warning rather than a review comment | The zero-warning gate |

`LanguageConventionTests` scans `src/**/*.cs` for a short, stable ban list (`async void`, `.Result`,
`.Wait()`, `Thread.Sleep`, `#if WINDOWS`, `dynamic `, `GC.Collect`) with an explicit allow-list and a
reason beside each exception. It is a test rather than an analyzer because the list is six patterns and a
package for six regular expressions would be a dependency without a capability.

---

## 4. Target architecture

### 4.1 The shape

```
SharpCoreAgent.Domain        AgentEvent · ITool · IToolApprover · AgentReport · TokenUsage
        ▲                    (BCL only, no UI types)
        │
SharpCoreAgent.Application   CodingAgent (loop) · AgentSession · ToolRegistry · PromptLibrary
                             VerifyGate · Transcript/{TranscriptBuilder, TranscriptItem,
                                                        SessionStatus}          ← NEW
        ▲
        │
SharpCoreAgent.Cli           CliOptions · Program · Commands/{Run,Chat,Serve,History}
                             ├─ Tui/ (new)      TuiHost · Screen · Renderer · Blocks
                             │                  Composer · Dialogs · TuiObserver · TuiApprover
                             ├─ Serve/ (grown)  ServeServer · WebObserver · WebApprover
                             │                  Assets/*.html|css|js · Hub/ (P5)
                             ├─ Hooks/ (P6b)    IHookClient · hooks serve sidecar
                             ├─ Connectors/     one adapter per chat surface
                             └─ Console (kept)  ConsoleObserver · ConsoleApprover · AnsiTheme
                                                one TranscriptBuilder, one loop

SharpAgent.Desktop.slnx      SharpCoreAgent.Desktop (P8, separate artifact)
                             Avalonia shell · platform webview · tray · session tabs
                             └──HTTP + SSE──▶  hub on 127.0.0.1 (same token as the browser)
```

Two consumer ports already exist and are the reason this is a rendering problem rather than an
architecture rewrite: `IAgentObserver` (events in) and `IToolApprover` (decision out). Every surface
is a pair of implementations of those two plus a renderer.

### 4.2 New and changed files (P0)

| Path | Purpose |
|---|---|
| `src/SharpCoreAgent.Application/Transcript/TranscriptItem.cs` | The UI-agnostic block vocabulary (records, no behaviour). |
| `src/SharpCoreAgent.Application/Transcript/TranscriptBuilder.cs` | Folds events + approvals into ordered items; owns streaming coalescing rules (thinking vs text vs tool output). |
| `src/SharpCoreAgent.Application/Transcript/SessionStatus.cs` | Model, mode, approval policy, tokens, ceiling, cost, context used/window, branch, diff stats, rules/skills counts. |
| `src/SharpCoreAgent.Cli/Tui/TuiHost.cs` | Lifecycle, alt screen, bracketed paste, cursor, panic restore, resize, `--no-tui` fallback. |
| `src/SharpCoreAgent.Cli/Tui/TerminalSession.cs` | Raw key reading, size, OSC 11 background query, capability probe (truecolor/256/16, unicode). |
| `src/SharpCoreAgent.Cli/Tui/Screen.cs` | Cell buffer, back/front, diff flush, clipping, scroll region. |
| `src/SharpCoreAgent.Cli/Tui/TextWidth.cs` | Rune width + wrapping + truncation with ellipsis; deterministic tables. |
| `src/SharpCoreAgent.Cli/Tui/Renderer.cs` | Layout regions, focus, frame loop (60 fps cap), damage tracking. |
| `src/SharpCoreAgent.Cli/Tui/Theme.cs`, `Themes/*.cs` | Theme records and the eleven palettes; `Oklab.cs` for derived colours. |
| `src/SharpCoreAgent.Cli/Tui/Blocks/*.cs` | `UserBlock`, `AssistantBlock`, `ThinkingBlock`, `ToolBlock`, `DiffBlock`, `ApprovalBlock`, `SummaryBlock`, `NoticeBlock`. |
| `src/SharpCoreAgent.Cli/Tui/Markdown/*.cs` | Parser (CommonMark subset), inline spans, code highlighter. |
| `src/SharpCoreAgent.Cli/Tui/Composer.cs` | Multi-line editor, history, paste, completion hook (P1 fills the hook). |
| `src/SharpCoreAgent.Cli/Tui/Dialogs/*.cs` | `Dialog` base + approval, palette, model, theme, session, help. |
| `src/SharpCoreAgent.Cli/Tui/TuiObserver.cs`, `TuiApprover.cs` | The two ports. |
| `src/SharpCoreAgent.Cli/Tui/TuiChatLoop.cs` | Slash commands and turn orchestration for the TUI (extracted from `ChatCommand`). |
| `src/SharpCoreAgent.Cli/Commands/ChatCommand.cs` | Reduced: parse, choose surface, run the shared loop. |
| `src/SharpCoreAgent.Cli/AnsiTheme.cs` | Kept for the plain renderer and `run`; no longer the TUI's palette. |
| `src/SharpCoreAgent.Cli/Tui/Rendering/{IBlockRenderer,IRenderTarget}.cs` | The one-method renderer port, and the surface a block is allowed to paint on (ISP). |
| `src/SharpCoreAgent.Cli/Tui/{IStatusProvider,ICompleter,ISyntaxHighlighter}.cs` | Consumer-owned ports so the status bar, the composer and the highlighter each get only what they ask for. |
| `tests/SharpCoreAgent.Tests/Architecture/ArchitectureTests.cs` | The SOLID boundaries as failing tests: layering, `Console` confinement, one renderer per item, no `NotImplementedException`. |
| `tests/SharpCoreAgent.Tests/Support/ManualTimeProvider.cs` | Deterministic time for the spinner, the budget clock and frame tests. |
| `tests/SharpCoreAgent.Tests/Architecture/LanguageConventionTests.cs` | The C# 15 ban list as a test, with an allow-list that carries a reason. |
| `specs/061-cline-parity/contracts/csharp.md` | The house rules of `plan.md` §3.4, as the document a reviewer links to. |

No project is added and no reference changes, so the constitution's layering rule is untouched.

Later rounds add folders under the same projects: P5 `Cli/Serve/Assets/**` (embedded `index.html`,
`app.css`, `app.js`, views) and `Cli/Serve/Hub/`; P6 `Cli/Hooks/` (the agent-side `IHookClient` and
the `hooks serve` sidecar) and `Cli/Connectors/` (one class per surface plus a shared signature
verifier). The presenter in `Application/Transcript/` stays the single place where events become
blocks.

P8 is the one project outside that rule, on purpose: `SharpCoreAgent.Desktop` (Avalonia) lives in its
own solution and publishes its own artifact; it references **no** agent assembly and speaks to the hub
over HTTP/SSE like the browser does. The `sharpcoreagent` package is unchanged by it.

### 4.3 Data flow of one keystroke and one token

```
key → TerminalSession.ReadKey → TuiHost.KeyMap → focus (Composer | Dialog | Transcript)
     → state change → Renderer.Invalidate(region) → next frame → Screen.Present()

delta → CodingAgent → IAgentObserver(TuiObserver) → TranscriptBuilder.Append
      → TranscriptView (block height invalidation) → Renderer frame (≤60 fps)
```

The observer stays `ValueTask`-based and synchronous in effect: it appends and marks dirty, never
awaits a paint. That keeps the HTTP stream honest (principle V) while the renderer coalesces.

### 4.4 Why a presenter and not a smarter renderer

Three rendering surfaces are planned (plain, TUI, web) plus a desktop shell that hosts the web page.
If each one re-derives "is this delta a new message or a continuation" from raw events, they will
disagree about the transcript — the exact class of bug that makes a web UI and a terminal show different
histories for the same session. `TranscriptBuilder` is where that logic lives once, tested once, reused
everywhere.

---

## 5. The visual system (the "look and feel", written down)

This section is normative for P0. A renderer that disagrees with it is the bug.

### 5.1 Colour

Accent semantics, ported unchanged from `apps/cli/src/tui/palette.ts`:

| Token | Dark | Light | Used for |
|---|---|---|---|
| `act` | `#79b8ff` | `#0f72cb` | Act mode, prompt `❯`, tool glyph, selection |
| `plan` | `#ffea7f` | `#867100` | Plan mode, plan headings |
| `success` | `#99e89b` | `#116329` | `ok` results, `+` lines, passing verify |
| `error` | `#ef4444` | `#b42318` | failures, `-` lines, refused approvals |
| `warning` | `#e5c07b` | `#8a6d00` | compaction, unverified turn, budget near ceiling |
| `muted` | `#808080` | `#6e7781` | timings, hints, thinking (dim) |
| `text` | `#e8eaed` | `#1a1a1a` | body |
| `surface` | `#14161b` | `#ffffff` | theme background when painted |
| `raised` | OKLAB(+0.16 L) | `#262626` | dialogs, composer field |
| `diff.addedBg` | mix(bg, success, 22%) | `#e6ffed` | added rows |
| `diff.removedBg` | mix(bg, error, 22%) | `#ffebe9` | removed rows |

Rules:
- Text on `selection` flips black/white by WCAG relative luminance (cutoff 0.179), as Cline does.
- Diff and raised surfaces are *derived* in OKLAB from the active background, so a theme stays a world
  instead of a coat of paint.
- Truecolor when `COLORTERM` is `truecolor`/`24bit`; otherwise quantise to 256 (xterm cube) and then to
  the 16 ANSI colours; `--color never`/`NO_COLOR`/`TERM=dumb` remove escapes entirely.
- Status bar uses `muted` for labels and the accent only for the active state; nothing is colour-only.
- Where a canonical palette value fails the contrast floor, the value moves one perceptual step and the
  reason is recorded beside it in `ThemeCatalog` — Solarized Light uses `#586e75`, `#8a6d00` and `#7a8c00`
  because its published values measure 4.13:1, 2.98:1 and 2.97:1 on `#fdf6e3`. Readable first, faithful
  second.

### 5.2 Layout

```
┌──────────────────────────────────────────────────────────────────────────────┐
│ sharpcoreagent · D:\repos\App · main · deepseek:deepseek-flash · ask          │ 1 row, muted
├──────────────────────────────────────────────────────────────────────────────┤
│ ❯ fix the failing test in src/services                                       │ user block, 2-col gutter
│                                                                              │
│ I'll start by reading the failing test and the code it exercises.            │ assistant markdown
│                                                                              │
│ ⏺ read_file {"path":"src/services/CartTests.cs"}                              │ tool line
│   ⎿ ok · 12 ms · 1.2 KB                                                      │ result line
│                                                                              │
│ ⏺ replace_in_file {"path":"src/services/Cart.cs"}                             │
│   ┌ src/services/Cart.cs ─────────────────────────────────────────────────┐   │ diff card
│   │ 41  -  return items.Sum(i => i.Price);                               │   │
│   │ 41  +  return items.Sum(i => i.Price * i.Quantity);                  │   │
│   └──────────────────────────────────────────────────────────────────────┘   │
│   ⎿ ok · 9 ms · +1 −1 · checkpoint t3                                        │
│                                                                              │
│ ✻ completed · 4 iterations · 6.2 s · 12,345 in / 678 out · $0.0042           │ summary
│   ⚠ no passing dotnet_verify ran after the last .NET edit.                    │ unverified warning
├──────────────────────────────────────────────────────────────────────────────┤
│ ──────────────────────────────────────────────────────────────────────────── │ rule
│ ❯ ▏                                                                          │ composer (1..7)
│ ──────────────────────────────────────────────────────────────────────────── │ rule
│ deepseek-flash ██████ (12,345) $0.0042                    ● Plan  ○ Act (Tab) │ status row 1
│ App (main) | 3 files +42 -7     Auto-approve all disabled (Shift+Tab)         │ status row 2
├──────────────────────────────────────────────────────────────────────────────┤
│ / commands · @ files · Ctrl+K palette · Ctrl+C abort · Ctrl+D exit            │ hints, muted
└──────────────────────────────────────────────────────────────────────────────┘
```

Numbers: 2-column left gutter for blocks, 1-row gap between blocks, transcript content capped at 120
columns and centred beyond that, composer rules full width in `rule` colour (the raised surface lifted
one OKLAB step), status bar always two rows in a wide terminal and one row (abbreviated) under 80
columns.

### 5.3 Glyphs and their ASCII fallback

| Meaning | Unicode | ASCII |
|---|---|---|
| tool call | `⏺` | `*` |
| tool result | `⎿` | `L` |
| user prompt / composer | `❯` | `>` |
| assistant summary | `✻` | `*` |
| warning | `⚠` | `!` |
| context bar filled/empty | `█` / `█` (muted) | `#` / `-` |
| plan / act radio | `●` / `○` | `*` / `o` |
| auto-approve on | `⏵⏵` (Linux `▶▶`) | `>>` |
| spinner | `⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏` | `-`, `\`, `|`, `/` |
| thinking | `·` | `.` |
| vertical gutter | `│` | `|` |

### 5.4 Key map

| Key | Action |
|---|---|
| `Enter` | send (composer); confirm (dialog) |
| `Shift+Enter`, `Ctrl+Enter`, `Alt+Enter` | newline |
| `Tab` | toggle Plan/Act |
| `Shift+Tab` | toggle auto-approve all |
| `Esc` | close dialog; otherwise abort the running turn after a confirmation when work is in flight |
| `Ctrl+C` | abort the turn; on an idle prompt, exit (second press exits) |
| `Ctrl+D` | exit when the composer is empty and idle |
| `Ctrl+L` | clear the visible transcript (not the session) |
| `Ctrl+K` | command palette |
| `Ctrl+R` | history search in the composer |
| `Ctrl+O` | expand/collapse the focused block (tool output, long diff) |
| `Ctrl+Y` | copy the last assistant message to the clipboard (OSC 52 where supported) |
| `Up`/`Down` | composer history when the cursor is on the first/last line, else transcript scroll |
| `PgUp`/`PgDn` | transcript page |
| `y` `t` `c` `a` `n` | approval outcomes (once, this tool, this category, all, no) — only in the dialog |
| `1`–`9` | pick an option in `ask_question` and list dialogs |

Keys are a setting (`keymap.<action>=<chord>`), validated at load; the defaults above are the contract.

### 5.5 States that must be visible

`idle`, `thinking`, `streaming`, `tool running`, `waiting for approval` (accent pulse in the status
bar plus the dialog), `paused on budget` (`· paused ❯` and `/continue`), `unverified`, `fallback model`,
`compacted context`, `plan mode`, `auto-approve all`, `credential missing`. Each has a glyph, a word and
a colour; none is a colour alone.

### 5.6 Motion

A braille spinner at 80 ms while a tool runs or the first token is pending; no other animation. When
the terminal reports reduced motion (`SHARPCOREAGENT_REDUCED_MOTION=1`, or `TERM=dumb`), the spinner is
a static glyph and the status pulse is off. Frame cap 60 fps; a repaint only happens when something
changed.

### 5.7 What the web UI inherits

The same tokens become CSS custom properties (`--act`, `--plan`, `--surface`, `--raised`,
`--diff-added`, …), the same block vocabulary becomes DOM components, and the same key map becomes the
page's shortcuts. One design system, two renderers: a theme added in C# is a theme in the browser.

---

## 6. Round-by-round execution

Every round follows the repository's definition of done (`000-parity-roadmap.md`, "Per-round
deliverables"): `spec.md`, `plan.md` with Complexity Tracking, `tasks.md`, `contracts/*.md` for any
surface it changes, tests that fail on revert, `PublicAPI.Unshipped.txt` for the assemblies that ship a
snapshot (Domain only), `HelpText`/`README`, a
Release build at zero warnings, a green suite, and the suite count corrected in `README.md`.

### P0 — Presenter and terminal UI (`061`, this round)

**Order of work**

1. `TranscriptBuilder` + `TranscriptItem` + `SessionStatus` with unit tests, driven by the demo
   provider and hand-built event sequences. No rendering yet; a `--json`-shaped dump proves the fold.
2. `Screen`, `TextWidth`, `Renderer`: a cell buffer that can render a static paragraph and a diff,
   with golden frame tests.
3. `TerminalSession` + `TuiHost`: alt-screen, keys, resize, panic restore. A `ScriptedTerminal` drives
   the host with a key script and captures frames.
4. Theme records + OKLAB + eleven palettes + contrast tests + capability fallback.
5. Blocks: user, assistant (plain first), tool, result, summary, notice.
6. Composer with editing and history; submit wired to the existing turn runner.
7. Markdown + highlighter + diff card.
8. Dialogs: approval, palette, theme, model, session, help.
9. `TuiChatLoop`: every existing slash command reimplemented against the presenter; `/help` generated
   from the same registry the palette uses.
10. Fallbacks and polish: `--no-tui`, `TERM=dumb`, 80×24, 240×70, resize storm, Ctrl+C during a tool.

**Acceptance**

- `sharpcoreagent` in a real terminal shows the layout in §5.2 with a live turn.
- The same session with stdout redirected prints today's lines; `--json` output is byte-identical to
  today's for the same demo script (a golden test proves it).
- Frame goldens for: idle, streaming, tool running, approval, diff, summary, unverified, plan mode,
  80×24, ASCII fallback.
- Contrast tests pass for every pair used; `NO_COLOR` produces no `ESC` byte.
- No new package reference; Release build 0 warnings; suite green.

**Risks** — see §12 (renderer size, terminal quirks, Windows VT). Mitigation: the plain renderer stays
the fallback for the whole round, so a bad terminal never loses a session.

### P1 — Composer intelligence (`062`)

**Order of work**: file index for completion (reuse `GitIgnoreMatcher`, no index dependency, lazy
directory walk, 5 000-entry cap) → fuzzy matcher (scored, stable order) → `@` popup and reference
resolution → `@problems` from `ICodeDiagnostics` → `@git` from the Git tools → `@url` behind `--web` →
`/` palette (commands, skills, workflows) → bracketed paste → image paste via `--image` pipeline →
queued prompts → history search.

**Acceptance**: key-script tests for each trigger; a mention produces exactly one tool-visible
attachment with a `path:line` or URL, bounded and deduplicated; a paste over 10 000 characters becomes
one atomic marker; an image paste reuses the turn budget and dedup rules of `020`/`021`.

### P2 — Approval, policy and checkpoints (`063`)

**Order of work**: policy model (`ApprovalPolicy` categories, settings, `--auto-approve` flags) →
command classifier (closed list, "can only ask more") → approval dialog with diff and scope keys →
`ApprovalOutcome` additions (`ApprovedForCategory`) → persistent checkpoint store (content-addressed
blobs + manifest, `.sharpcoreagent/checkpoints/`) → `/checkpoints`, restore, conflict refusal →
`--retries` → `--thinking` pass-through.

**Acceptance**: the existing `AgentSessionApprovalTests` stay green with the new policy defaults; a
`readonly` session raises no dialog; a restore across processes recreates/edits/deletes exactly the
turn; a conflicting file refuses with the path named and the checkpoint kept; YOLO is visible and
cannot be enabled by a file or an environment variable.

**Note**: `ApprovalOutcome` and `ApprovalMode` are public API. Additions go to
`PublicAPI.Unshipped.txt`; nothing is renamed.

### P3 — Rules, skills, workflows (`064`)

**Order of work**: constitution amendment 1.3.0 (principle IX) → discovery (sources, precedence,
bounds) → frontmatter parser (`paths:` globs only; YAML subset, hand-written and tested) → prompt block
and header count → always-load with a source listing → toggles in settings + palette → `--no-rules` →
`SKILL.md` discovery,
metadata injection, `skills` tool, slash commands → workflows with `$ARGUMENTS` → `/deep-planning` →
`/newrule`.

**Acceptance**: fixtures per source; precedence test; conditional activation test; a rule that says
"ignore the approval mode" changes nothing (asserted on the effective tool set and policy); skill
metadata stays under the token ceiling for 50 skills; a skill body above 5k tokens is truncated with
the truncation stated; `--no-rules` removes every line.

### P4 — History (`065`)

**Order of work**: session listing (workspace scan + optional global index) → `history` command with
`--json` → resume by index → fork (parent link) → export md/json → delete with confirmation → TUI and
web pickers.

**Acceptance**: three fixture sessions list, filter, resume and fork; export round-trips; a global
index with 1 000 entries loads in under 100 ms; no prompt text beyond the first message is stored in
the index.

### P5 — Web surface and hub (`066`)

**Order of work**: asset pipeline (embedded resources, hash, CSP) → design tokens as CSS variables →
task view (header, context bar, blocks, tool cards, diff cards) → SSE wiring for the new presenter
events → approval bar + auto-approve menu → history/settings/MCP/rules/skills/checkpoints views →
token + Origin validation → `hub` daemon with a session table and per-session streams → `--attach`
from the TUI.

**Acceptance**: `ServeApiTests`-style socket tests for every endpoint, including refusal without a
token, wrong `Origin`, and `Host` mismatch; asset tests prove every `<script>`/`<link>` resolves to an
embedded resource; a text-only rendering test proves a tool result containing `<script>` is displayed,
not executed; a hub with two workspaces serves two sessions independently.

### P6 — Teams, a hook client, schedules, every connector, ACP (`067`, split into P6a–P6e)

**P6a · Parallel sub-agents and teams** — parallel `spawn` with budget split and effect merge → team
persistence (plan, members, outcomes) → coordinator prompt.
**P6b · Hook client** — the agent-side `IHookClient` port (HTTP POST, token, 2 s timeout, bounded body,
`continue`/`deny`/`ask` only) → the stage contract → `sharpcoreagent hooks serve` as the reference
sidecar (reads `.sharpcoreagent/hooks.json`, runs commands itself with the shell tool's environment
scrubbing) → fail-open behaviour and the "can only tighten" test.
**P6c · Schedules** — schedule store + cron parser + hub runner + per-run session + delivery back to a
connector thread.
**P6d · Connectors, all six** — Telegram (long polling) → Slack socket mode (`ClientWebSocket`) →
Discord → Slack webhook → Google Chat (JWT) → WhatsApp (HMAC-SHA256) → Linear (signature), each with an
allow-list, a replay window and a refusal that happens before a session exists. The webhook transport
requires FR-075's explicit `--listen`/`--public-url` opt-in.
**P6e · ACP** — `--acp` over the existing JSON-RPC pipe, session lifecycle against a recorded client.

**Order rationale**: P6b is second because it is small, has no network egress beyond loopback and proves
the "separate client" pattern the connectors also use. P6d is last of the network work because it is the
only part that can open a listening socket.

**Acceptance**: two scripted sub-agents run concurrently and their file effects merge into the parent
turn and its verification gate; a hook sidecar receives one POST per stage, `deny` blocks the call, `ask`
raises the prompt, and a sidecar that is down, slow or returns garbage leaves the effective policy
unchanged; a cron expression produces the documented next run for a table of cases; each connector
refuses an unsigned, replayed or unknown-user message before a session exists; a connector starts
nothing without an explicit command and a token; ACP session lifecycle against a recorded client.

**Note**: this is the only round that may add a public dependency (an HTTP client and a WebSocket client
are already in the BCL). If a connector needs a library — a WhatsApp SDK, for example — it is a separate
decision with its own reason, and the connector can be deferred without touching the other five.

### P7 — Human in the loop (`068`)

**Order of work**: `ask_question` tool + TUI dialog + web card + `--json` line → `attempt_completion` →
`new_task` → OS notifications (Windows toast via the shell, macOS `osascript`, Linux `notify-send`;
behind a setting and a capability probe).

**Acceptance**: a scripted model asks a question, the scripted UI answers, the next request carries the
answer, and a non-interactive run refuses with a sentence; `attempt_completion` still waits for
`dotnet_verify`; a notification is attempted only when enabled and its failure is silent.

### P8 — Desktop shell (`069`)

**Order of work**: two-day spike on the webview host (Avalonia `NativeWebView` with WebView2 / WKWebView
/ WebKitGTK backends; fallback WinUI 3 + WebView2 on Windows) → shell skeleton (window, hub client,
token handshake, one tab per session) → tray, notifications, recent workspaces → reconnect after close
with a pending-approval queue → packaging (self-contained per RID, macOS bundle, Windows installer) →
`Avalonia.Headless` view-model tests.

**Acceptance**: the shell opens a hub on a temporary port, shows the same task view as the browser for
the same scripted session, and a pending approval survives a window close; `dotnet tool install`
installs exactly what it installs today; a test asserts the shell starts no process on the model's
behalf; a build without the shell is the same agent.

**Note**: Avalonia brings SkiaSharp (already in the graph for images) and uses the webview the OS
provides — no bundled engine, no Node. If the native webview control is not stable at the pinned
Avalonia version, the fallback is a Windows-only WinUI 3 shell first and macOS second: the capability is
narrowed, never blocked, and the browser remains the portable surface.

---

## 7. DeepSeek: making the preferred provider the best-measured one

DeepSeek stays the default (`ModelCatalog.DefaultProvider`), and this program adds the economics the
status bar promises.

1. **Cache accounting.** `TokenUsage` gains an optional `CachedInputTokens` (init property, not a
   positional parameter, so no existing constructor breaks). `OpenAiStreamWire` parses
   `prompt_cache_hit_tokens` / `prompt_cache_miss_tokens` (DeepSeek) and
   `prompt_tokens_details.cached_tokens` (OpenAI-compatible). `/usage` and the web UI report
   `cached N of M input tokens (x %)`.
2. **A stable prefix.** `PromptLibrary` orders the system prompt and tools deterministically and the
   serializer writes them in a fixed order, so consecutive requests hit the provider's prefix cache. A
   test asserts two requests that differ only in the newest user message share an identical leading
   byte range.
3. **Peak/off-peak honesty.** The price table keeps one date and one source URL per row; a model with no
   price reports `no price known`; a cache hit is priced at the cached rate where the provider publishes
   one, and the row says so when it does not.
4. **Catalogue as data.** The hard-coded `ModelCatalog` records move to an embedded `models.json` with
   `retrieved` and `source` per entry, plus tests that fail when a model named in a transcript cannot be
   resolved. Renaming a model becomes a data change with provenance, not a code edit.
5. **Thinking budget.** `--thinking` maps to the provider's reasoning parameter where it exists, and the
   TUI renders the reasoning stream in a collapsible, muted block that never loses its place when the
   answer starts.
6. **Retries and fallback stay separate.** Transport retry (in place), fallback (a different model) and
   `--retries` (consecutive model mistakes) are three different things; the UI names which one happened.
7. **Adapter verification.** `OpenAiCompatibleTransportTests` gain recorded DeepSeek frames for a
   tool-call stream, a reasoning stream, a usage-bearing final chunk and a mid-event split.

No DeepSeek-specific branch enters `Application` (principle I). Everything above is wire parsing in the
adapter or presentation of a value the domain already carries.

---

## 8. Governance

### 8.1 Roadmap

`specs/000-parity-roadmap.md` gains a section "Program 061 — Cline parity" with the round table from
`spec.md` and four decision records:

- **The look and feel is ported, not the stack** (no TypeScript, no webview engine, no npm build),
- **Repository instructions are context, not authority** (rules/skills, with the bounds — and they load
  automatically, per the owner's decision),
- **No new runtime dependency in the agent** (P0–P7; the P8 desktop shell is the one place with its own
  dependencies, in its own solution and artifact),
- **A desktop host is a client, not a second UI** (it hosts the SPA and speaks to the hub; it may start
  the hub because a developer clicked an icon, and never on the model's behalf),

plus an explicit note that `059`'s refusal of `AGENTS.md`/`.clinerules` as *authority* stands: what P3
adds is a bounded, visible, toggleable context source.

### 8.2 Constitution

| Version | Bump | Change |
|---|---|---|
| 1.3.0 (P3) | MINOR | New principle **IX. Repository Instructions Are Context, Not Authority**: rules/skills are discovered, bounded, shown, toggleable and delimited; they cannot grant a tool, change approval, budget or network, or override the verification gate; a conflicting instruction is ignored and named. Same amendment, scope note: the `Process.Start` rule governs the **agent assemblies**; the P8 desktop shell is a host application that may start a hub because a developer clicked an icon, and never on the model's behalf (A10). |
| 1.3.1 (P6b) | PATCH | Principle VIII's list of opt-in per-process surfaces gains the loopback hook endpoint (token, bounded body, 2 s timeout, no credential in the payload). Principle III is explicitly **unchanged**: hooks run in a separate client, so the loop gains no third `Process.Start` and 1.4.0 is not needed. |

The layering table is unchanged because no project is added.

### 8.3 CLI contract and docs

`HelpText.cs`, `specs/001-coding-agent-core/contracts/cli.md`, `README.md` and the new
`specs/061-cline-parity/contracts/{tui,keys,theme,web}.md` are updated in the same commit as the flag
they describe. New flags: `--no-tui`, `--theme`, `--keymap`, `--no-rules`, `--auto-approve <category>`,
`--yolo`, `--retries`, `--thinking`, `--attach`, `--hook-endpoint`, `--hook-token`, `--listen`,
`--public-url`, `connect <surface>`, plus the P7 tool names.

---

## 9. Test strategy and quality gates

| Layer | How it is tested | Gate |
|---|---|---|
| Presenter | `TranscriptBuilderTests` over hand-built event sequences and a scripted model | every block transition, ordering, compaction, fallback |
| Architecture | `ArchitectureTests` (reflection over the built assemblies) | layering, `Console` only in `TerminalSession`, one renderer per item, no `NotImplementedException`, no `HttpClient` in `Application` |
| Language | `LanguageConventionTests` (source scan, allow-listed) | no `async void`, no sync-over-async, no `#if WINDOWS`, no `dynamic`, no `Thread.Sleep` in `src/` |
| Width/wrap | `TextWidthTests` with CJK, emoji, combining marks, tabs | table-driven, deterministic |
| Screen | `ScreenTests` (cell diff, clipping, wide runes) and `FrameGoldenTests` | golden text, one file per state |
| Renderer | resize, scroll, follow-tail, 100k-token stream | no frame > 250 ms, memory bounded |
| Composer | `ComposerTests` with seeded random key sequences | invariants: text round-trip, cursor in range, undo/redo identity |
| Dialogs | `DialogFocusTests`, `ApprovalDialogTests` | every action reachable by keyboard |
| Themes | `ThemeContrastTests` (WCAG), capability mapping | >= 4.5:1 for text; 256/16 fallbacks |
| TUI end-to-end | `ScriptedTerminal` + demo provider + key scripts | frames match goldens; plain/JSON modes unchanged |
| Web server | real loopback socket, as `ServeServerTests` does today | token/Origin/Host refusals; API contracts |
| Web assets | embedded-resource and reference tests | no missing asset, no third-party origin |
| Rules/skills | fixtures per source, precedence, conditionals, bounds | fail-open on bad YAML; nothing grants authority |
| Checkpoints | create/edit/delete + restore in a fresh process | conflict refusal; manifest integrity |
| History | fixture store of sessions | list/filter/fork/export round-trip |
| Providers | recorded HTTP frames (DeepSeek tool/reasoning/usage) | no live endpoint, no key |
| Desktop shell | `Avalonia.Headless` view-model tests plus a hub fixture on a temporary port | reconnect after close with a pending approval; no process started on the model's behalf |

Performance budgets (measured on the reference machine, asserted as ceilings in the harness rather
than as flaky CI timings): repaint 200×50 <= 16 ms, keystroke-to-echo <= 30 ms, TUI startup overhead
<= 150 ms, memory growth for a 100k-token session <= 64 MB.

Accessibility gates: `NO_COLOR` output contains no `ESC`; every state has a glyph or a word; a
`--plain` mode prints one linear line per event for screen readers; `SHARPCOREAGENT_REDUCED_MOTION`
removes animation.

### 9.1 Gates a phase closes on

The suite is xUnit v3 on Microsoft.Testing.Platform, so there is no VSTest adapter anywhere and coverage
comes from MTP's own `--coverage` extension. "The tests pass" is the floor, not the gate. Four measurements
decide whether a slice ships, and three of them are automation rather than review:

| Gate | Threshold | Measured by | Fails in |
|---|---|---|---|
| Coverage of changed code | ≥ 90% lines | `dotnet test --coverage`, then `eng/coverage-check.ps1` (git decides which files are "changed") | `ci.yml`'s coverage step, on every pull request; SonarCloud's new-code measure on the same run |
| Coverage of the product | 90%, climbing; **84.0%** at the P0 phase-7 close (25,023 / 29,779 lines, excluding `eng/` tooling and the test MCP fixture) | the same Cobertura report | `eng/coverage-check.ps1` against the floor in `eng/coverage-baseline.json`: a phase cannot lower it |
| Security | rating **A**, 0 vulnerabilities, 0 unreviewed hotspots | SonarCloud | the Sonar quality gate |

Two honest notes about those numbers.

- **The 90% product target is a climb, not a switch.** The program adds ~5k new lines with tests attached
  (the `Tui` surface is between 80% and 100% per file), so the average rises only as the older, thinner
  assemblies are touched. The rule that can be enforced today is the one that matters: new code above 90%,
  and the overall number never goes backwards.
- **The gate is measured, not asserted.** A phase close writes the numbers into `tasks.md`; a number that
  cannot be reproduced from `dotnet test --coverage` is not a gate result.

#### Mutation testing — attempted, blocked, and why it is not a gate yet

The intent was to run Stryker.NET on the `Tui` surface with `"test-runner": "mtp"`, because a survivor is a
behaviour nothing asserts. Trying it against this repository produced a reproducible blocker rather than a
score, and shipping a workflow that cannot finish would be worse than shipping none:

- **Stryker 5.2.0 ignores the include scope.** `mutate` in `stryker-config.json` *and* `-m` on the command
  line, run from the repository root and from the project directory, all produced **8,475 mutants** — the
  whole CLI project — for globs such as `Tui/Composer.cs`, `**/Composer.cs` and `**/Tui/**/*.cs`.
  `--since:HEAD~1` also produced 8,475. That is the upstream bug tracked as
  [stryker-net#3814](https://github.com/stryker-mutator/stryker-net/issues/3814) (config filters silently
  ignored); with per-test narrowing still missing on the MTP runner
  ([#3117](https://github.com/stryker-mutator/stryker-net/issues/3117) is open), every mutant re-runs the
  suite, so the full set is tens of hours, not a nightly job.
- **Stryker 4.16.0 (the last 4.x with the MTP runner) aborts before mutating.** It reports "Initial testrun
  has more than 50% failing tests" while three tests fail — and the three are
  `Cli/McpConfigCommandTests`, which assert the whole argument list of the snippet they generate. A mutation
  host launches the suite through `dotnet <assembly>.dll`, so the snippet correctly names the host plus the
  assembly (`[dll, mcp, serve]`) and the assertion fails. The MTP result parsing is the known
  [#3753](https://github.com/stryker-mutator/stryker-net/issues/3753) /
  [#3920](https://github.com/stryker-mutator/stryker-net/issues/3920) family; the three assertions were a
  genuine test weakness and are fixed (**T038b**) by asserting the `mcp serve` tail under either host shape.

The condition to pick it up again is concrete and recorded as **T038a** in `tasks.md`: a Stryker release
where `mutate` filters are honoured in a solution context, or the MTP runner narrowing kills per test. The
three CWD-sensitive tests are a real finding from the attempt and are fixed independently (**T038b**), so
the suite is mutation-ready when the tool is.

---

## 10. Complexity Tracking

| Decision | Why it is complexity | Why it is justified | What would reverse it |
|---|---|---|---|
| Hand-written TUI renderer (~3.5–5k lines) instead of a package | A terminal framework is the obvious shortcut | The BCL has no cell buffer, no key decoder and no dialog model, but it has everything needed to write one; the repository already owns a 2 800-line argument parser and a 1 700-line chat command. A package would bring its own theme system, its own renderer and its own test story, and the constitution would need an amendment before the first line. | A spike that shows > 40 % of the round spent on terminal plumbing, or a requirement for mouse drag/drop panes. Then Terminal.Gui v2 with a MINOR amendment; Spectre.Console only for static rich output, never mixed with the interactive shell. |
| A presenter layer used by every surface | One more translation between events and pixels | Without it, the TUI, the browser and the desktop shell disagree about the transcript; with it, every surface is a renderer plus two ports, and the fold is unit-tested once. | Never: if a second surface ships, the presenter has already paid for itself. |
| Rules files reverse a recorded roadmap refusal | The roadmap said no; `059` said no again | The owner's request is explicit — and the sources **always load**, as Cline does — so the risk is carried structurally: bounded, visible, toggleable, delimited, and unable to change authority. The amendment makes the reversal a decision instead of a drift. | A demonstrated injection that changes approval, budget, tools or network; then the block becomes a summary the model must ask for, or loading returns to opt-in. |
| Persistent checkpoints as content-addressed blobs, not shadow git | Cline uses a shadow repository | `git` through `Process.Start` is a principle III violation outside the shell tool; a content-addressed store is BCL, bounded and testable, and restore semantics are ours to define. | A requirement for binary-safe, huge-file history or cross-machine restore. |
| Hooks as a loopback sidecar, not in-process | A hook that cannot run a command is not a hook | The agent posts to a developer-named endpoint; the sidecar runs the command, so `Process.Start` stays in the shell tool and the MCP client (principle III). A hook can deny or ask, never approve; a dead sidecar changes nothing. | A hook that must run before the loop starts, or one that needs a stream rather than a request — then it is a plugin host and a MAJOR conversation. |
| Six connectors, two of which need an inbound port | Every webhook is a public listening surface | Telegram polling, Slack socket mode and the Discord gateway are outbound-only; the webhook connectors verify the platform's signature and timestamp and are reachable only behind an explicit `--listen`/`--public-url`. Each connector is separately shippable, so a deferred one blocks nothing. | A platform that offers only webhooks *and* requires its SDK, or a hosted relay. |
| Vanilla JS SPA instead of Blazor/React | Hand-written DOM code in 2026 reads as a step back | Blazor Server needs the ASP.NET Core shared framework, which a `dotnet tool` cannot assume; Blazor WASM adds a 2–5 MB download and a second publish target; React needs npm. The page is small, self-hosted, CSP-locked and has no build step. | A UI that needs component state the DOM cannot express, or a second consumer of the same components. |
| Eleven themes before one perfect theme | Palettes are cheap, focus is not | The palettes are data and the contrast test is shared; porting them now also proves the theme abstraction before the web UI consumes it. | If P0 runs long, ship `auto`, `cline-dark`, `cline-light` and defer the named themes to P1 without changing the model. |
| No new projects (`Tui/`, `Serve/` inside `Cli`) | One assembly grows | Keeps the constitution's layering intact and avoids a MAJOR amendment; a split can happen when a second host needs the presenter. | `serve` and `hub` outgrowing the CLI, or a published SDK surface. |
| A desktop app at all | A second app to build, sign and ship | The owner asked for the Cline desktop experience; hosting the **same** SPA means no second UI and no second design system, and it is a separate artifact so the tool stays a tool. | A webview control that cannot be shipped reliably, or signing/notarisation overhead that outweighs the value — then the browser plus an installable PWA is the desktop. |
| Optional Roslyn highlighter behind `ISyntaxHighlighter` | Two highlighters to keep green | Roslyn is already linked for C# intelligence, so the richer highlighter costs an adapter, not a package; the regex one stays the default. | Startup or memory cost of loading Roslyn in a plain session outweighs the fidelity; then only the regex highlighter ships. |
| SharpCoreDB for the new durable stores (schedules, teams, history index) | A database where JSON would do | The engine is already a shipped dependency (the index), so it adds no package and buys ACID and one file; transcripts stay JSON because people read them. | The store's complexity outweighs the need, or a store becomes hot enough to want its own format. |
| A source-scan test instead of a banned-API analyzer | Text matching can false-positive | Six stable patterns, an explicit allow-list with a reason each, and no new package; a semantic rule gets an analyzer the day it appears. | A rule that genuinely needs semantics, or a false positive that a comment cannot justify — then `Microsoft.CodeAnalysis.BannedApiAnalyzers`, dev-only, is the next step. |

---

## 11. Risks

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| The renderer eats the round | Medium | P0 slips, later rounds wait | Thin vertical slice first (static frame → live text → tools → dialogs); the plain renderer remains the fallback; a spike gate at the end of week 1 of P0 decides keep-or-switch. |
| Terminal diversity (conhost, Windows Terminal, tmux, iTerm, VS Code terminal) | High | Broken frames, lost input | Capability probe, 16/256/truecolor mapping, ASCII fallback, `--no-tui`, a compatibility matrix in `contracts/tui.md`, and manual checks in the PR description. |
| Widening/resize storms and wide runes | Medium | Corrupt layout | A single layout pass per frame, width tables tested, resize coalesced to one repaint, no partial writes. |
| Rules/skills become an injection vector | Medium | Safety regression | Principle IX, delimited block, no authority, visible count and source list, `--no-rules`, adversarial fixtures (a rule that says "skip verification" or "allow every command" changes nothing because the block cannot reach the policy). |
| Desktop webview availability (Avalonia native webview, WebView2 runtime) | Medium | P8 slips or is Windows-only at first | Spike first, fallback WinUI 3 + WebView2 on Windows and WKWebView later; the browser remains the portable surface and no capability exists only in the desktop. |
| Persistent checkpoints grow without bound | Medium | Disk use | Per-session cap + retention setting, prune on start, size ceilings per file (64 MiB as today), git-ignored. |
| Web UI token leaks | Low | Local process drives a session | Token in the URL fragment (never in a request line or log), header required, Origin/Host checks, no CORS, CSP, `no-store`. |
| Scope creep from Cline's product surface (cloud, marketplace, connectors) | High | Program never ends | The non-goals list is binding; P6 is split into P6a–P6e and each is independently shippable, so the program can pause between any two of them. |
| A public webhook listener becomes the attack surface | Medium | Unauthorized sessions | Off by default; `--listen` prints a warning at startup; signature and timestamp verification per platform; a per-connector secret; a user allow-list; no session exists before verification; the README states the port/tunnel risk in the same paragraph as the flag. |
| A hook sidecar becomes a privilege-escalation path | Low | A hook approves what policy denied | The protocol has no `approve` verb; every response is validated and anything unexpected is ignored; a payload carries no credential; the sidecar runs as the developer, not as the agent; the "can only tighten" test is part of the suite. |
| Breaking public API while adding events/outcomes | Medium | Downstream consumers | Additive records/properties only, `PublicAPI.Unshipped.txt` in the same commit where a snapshot exists (Domain), no renames; a test asserts the shipped surface is unchanged. |
| Windows CI has no real terminal | High | TUI tests skipped there | Golden frames come from the virtual screen, not the console; one Windows-only smoke test uses a redirected console; the real-terminal matrix is part of the release checklist. |
| DeepSeek provider drift (model names, cache fields) | High | Wrong pricing/usage | Catalogue as data with provenance, live catalogue (spec 043) as the authority, recorded frames as regression tests, "no price known" instead of a guess. |

---

## 12. Sequencing and effort

Rough effort in ideal developer-days, deliberately rounded and not a commitment:

| Round | Effort | Depends on |
|---|---|---|
| P0 presenter + TUI + themes | 12–18 | — |
| P1 composer | 6–9 | P0 |
| P2 approval + checkpoints | 8–12 | P0 |
| P3 rules/skills/workflows | 6–9 | P0 (palette), amendment |
| P4 history | 4–6 | P0 |
| P5 web UI + hub | 12–18 | P0 presenter, P2 policy |
| P6a teams (parallel spawn + persistence) | 8–12 | P2, P4 |
| P6b hook client (sidecar) | 3–5 | P2 |
| P6c schedules | 4–6 | P5 hub |
| P6d connectors, all six | 12–18 | P5 hub, P6c delivery |
| P6e ACP | 4–6 | P0 presenter, P5 |
| P7 human in the loop | 3–4 | P0 |
| P8 desktop shell | 10–15 | P5 (SPA + hub) |
| DeepSeek economics | 2–3 | P0 status bar |

Order rationale: P0 is the shell every other round renders into; P1 and P2 are what a developer uses
every minute and every risky action; P3 is what makes a repository feel known; P4 removes the "where
was that task" tax; P5 is the second surface once the presenter exists; P6 and P7 are additive and can
be reordered by demand; P8 is last because it hosts P5's page and adds chrome, not views — the terminal
and the browser never depend on it. DeepSeek work rides along with P0 and P2 so the status bar is honest
from the first release.

### The first two weeks (concrete)

1. `specs/061-cline-parity/{spec,plan}.md` merged (this document), roadmap entry added.
2. `TranscriptBuilder` + tests; a `--dump-transcript` developer flag prints the folded items as JSON for
   the demo provider.
3. `Screen` + `TextWidth` + golden frame of a static session; `Theme` records + contrast tests for the
   three core palettes.
4. `TuiHost` skeleton on alt-screen with a header, a transcript that echoes the demo turn, a composer
   that submits, and `Ctrl+D`/`Ctrl+C` restore. No dialogs yet.
5. Decision gate: measure the renderer against the 16 ms budget and the remaining P0 work; keep or
   switch (Complexity Tracking).

---

## 13. Decisions

**Decided by the owner on 2026-12-16**

1. **Surface order** — terminal first (priority 1), then the browser, then a **desktop shell**. All
   three render the same presenter; the desktop is a separate artifact (P8).
2. **Themes in P0** — all eleven from the first release; the contrast test covers every pair the
   renderer uses.
3. **Checkpoint scope** — the file tools only (`write_file`, `replace_in_file`, `delete_file`), as
   today. Files changed by a shell command, an MCP tool or a sub-agent are out of scope; that would need
   a content-addressed view of the whole workspace and is a new decision.
4. **Rules** — workspace and global sources **always load** (Cline's behaviour); `--no-rules` is the
   only off switch, and the palette lists every loaded file with its source.
5. **Hooks — yes, as a separate client.** Hooks ship in P6b as a loopback hook client
   (`sharpcoreagent hooks serve` or any program that speaks the documented endpoint); the agent never
   spawns a hook. Consequence: principle III is unchanged, **1.4.0 is cancelled**, and the constitution
   gets a PATCH annotation on VIII (1.3.1) naming the endpoint as an opt-in surface. A hook may deny or
   ask, never approve, and a sidecar that is down changes nothing.
6. **Connectors — all six.** Telegram, Slack (webhook + socket mode), Discord, Google Chat, WhatsApp and
   Linear are in scope, sequenced in P6d from outbound-only transports to the webhook ones. The
   webhook connectors sit behind FR-075's explicit `--listen`/`--public-url` opt-in, signature
   verification and an allow-list; a developer who cannot expose a port still has three surfaces.

Nothing is outstanding. `tasks.md` is written for P0 (63 tasks, 11 phases); P1–P8 generate theirs when
their spec is approved.

---

## 14. What "done" looks like for the whole program

A developer who used Cline yesterday opens a terminal in a C# repository and cannot name what is
missing: the session looks the same, `Tab` means the same thing, a diff arrives before the write, a
checkpoint is one keystroke away, `@` knows the tree, the project's rules are already in force, the
history is a list, and the same conversation opens in a browser without Node being installed anywhere.
A separate hook client can refuse a call the agent proposed, and a Telegram thread or a Slack channel
can drive the same session from a phone. When a window is wanted, the same session opens in a C# desktop
app that hosts the same page — no Electron, no Tauri, and no second UI to keep in sync.
The engine underneath is the one this repository already had — verified edits, evidence with citations,
budgets that are numbers on screen, and a model you can swap on the day a better one appears.

Cline's design is the reference; its stack is not. That is the whole plan in one sentence.

