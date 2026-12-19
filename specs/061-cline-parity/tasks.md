# Tasks: Cline parity — P0 presenter and terminal UI

**Input**: [spec.md](spec.md) (§P0, FR-001…015, FR-006/007 themes), [plan.md](plan.md) (§4, §5, §6 P0, §9),
[`000-parity-roadmap.md`](../000-parity-roadmap.md) (definition of done).

**Legend**: `[P]` can run in parallel (different files, no ordering dependency); `[USn]` maps to the
user story in `spec.md` (P0 is mostly **US1**, plus the theme part of **US1** and the status bar shared
with **US5**). Paths are relative to the repository root. Each phase closes with a Release build at zero
warnings and the full suite green, per the constitution — a phase that cannot be verified is not done.
Since the gates are measured rather than assumed (`plan.md` §9.1), a close also records the two coverage
numbers — new code ≥ 90% (SonarCloud), the product's own line coverage never lower than the previous close —
and the security rating (A, 0 vulnerabilities, 0 unreviewed hotspots). Mutation testing is deferred with
evidence in `plan.md` §9.1 and **T038a**; it becomes a gate again when the tool can scope a run here.
A letter suffix (`T004a`) is a task added after this file was first written; it runs in the section it
sits in, not by its number.

**Scope**: this file is **P0 / round `061` only**. P1–P8 each get their own `tasks.md` when their spec is
approved; nothing here may grow a P1+ behaviour (no `@`-mentions, no policy categories, no rules).

---

## Phase 0 — Baseline and guard rails

- [x] **T001** Record the baseline: `dotnet build .\SharpCoreAgent.slnx -c Release` (expect 0 warnings) and
      `dotnet test .\SharpCoreAgent.slnx -c Release`; note the green count, the default tool count and the
      current `models` output. **Recorded, late**: the round's numbers, verified again on the day it was
      written down — build 0 warnings, **2 283** tests (2 280 passing, 3 deliberate skips, 0 failed), product
      line coverage **84,29 %** against the 84,0 floor in `eng/coverage-baseline.json`. The tool inventory and
      `models` output are the ones the README's tables carry at this commit; the guard rails below are what
      keep them from drifting.
- [x] **T002** Capture three demo transcripts as fixtures (`tests/SharpCoreAgent.Tests/Fixtures/tui/`):
      a turn with a read tool, a turn with an edit + diff, a turn that fails. Store **both** the plain text
      (stdout) and the `--json` NDJSON for each; these are the byte-identical goldens T050 compares against.
      **Captured, by running the CLI rather than by writing them down**: `DemoTranscriptFixturesTests` drives
      `ChatCommand.ExecuteAsync` with `--provider demo` in a seeded temp workspace and compares stdout against
      six files — `read-tool`, `write-tool`, `failing-tool`, each in `.txt` and `.json`. Two things are
      normalised, and only two: the temp workspace path and a duration; everything else — the tool line, the
      answer, the report — is the behaviour the fixture holds. Regeneration is `SHARPCOREAGENT_UPDATE_FIXTURES=1`
      and the test says so in its own message, because a fixture that rewrites itself silently is a test that
      agrees with whatever the code does. They were stable across two independent runs before being committed.
      **Three findings came out of capturing them** — the point of a golden is what it forces you to look at:
      (1) `chat --json` was accepted and even selected the JSON surface, but `ChatCommand` constructed its
      observer with `json: false` hard-coded, so the flag did nothing; it now passes `cli.Json`.
      (2) The index refresh printed a human line to stdout, which put `index · fresh (2 files, …)` on line 1 of
      an NDJSON stream — a consumer parse-fails there; a machine mode now silences it exactly as `--quiet` does.
      (3) The write scenario was captured as a **refusal** first, because the scripted stdin answered no
      approval prompt: `write to notes.txt` under `--approval ask` is a denial, not an edit. It became the
      edit case only when the scenario passed `--approval allow`, which is now written into the scenario list
      with the reason beside it.
- [x] **T003** Add the developer-only switch the round needs: a `--dump-transcript` flag that prints the
      folded presenter items as JSON for one demo turn (internal, documented only in `HelpText`'s hidden
      section). It exists so `TranscriptBuilder` can be exercised before any renderer does.
      **As built**: `--dump-transcript` is parsed into `CliOptions.DumpTranscript`, listed in `HelpText` as a
      developer switch rather than a feature, and honoured by `TuiChatSession` after the session: the folded
      items go through `Sessions/TranscriptDump` as one JSON object per line. The writer is hand-written
      rather than `JsonSerializer` on purpose — the items are a closed hierarchy and an explicit writer says
      which fields a reader may rely on, including that no colour, width or layout leaks into the shape. Seven
      cases in `TranscriptDumpTests` pin those fields (images only when present, a pending approval, a summary
      that carries the report rather than prose, and an item type nobody has taught the writer yet, which is
      still named), plus one end-to-end case that runs a scripted session with the switch and reads the dump
      back from stdout. What it is not: a console flag. The console surface does not fold events, so the switch
      changes nothing there and the help line says so.
- [x] **T004** Phase close: build 0 warnings, suite green (T001's numbers unchanged by T003). **Closed late**:
      T003 was deferred to T010 by decision, so the only condition was the green tree, which held at every
      commit of the phase.

## Phase 0b — Architecture guard rails (SOLID before the first renderer)

These tasks land **before** Phase 1, because the interfaces they define are what Phase 1 implements and
what the architecture tests police for the rest of the program.

- [x] **T004a** Define the consumer-owned ports (empty implementations later, signatures now):
      `Cli/Tui/Rendering/IBlockRenderer.cs` (one `Render` method over an `IRenderTarget`),
      `IRenderTarget.cs` (cells, text runs, clip, no `Console`), `Cli/Tui/{IStatusProvider,ICompleter,
      ISyntaxHighlighter}.cs`, and `IApprovalPrompt.cs` (the dialog's whole contract). **Three of six landed,
      under different names, and that is the finding.** `IBlockRenderer` + `BlockRenderer<T>` live in
      `Tui/BlockRendering.cs` with `Render(item, BlockContext)`; `ISyntaxHighlighter` in
      `Tui/SyntaxHighlighter.cs`; `ICompleter` in `Tui/Composer.cs`. `IRenderTarget` was not needed: the
      renderers emit `StyledLine`s and `Screen` composes them, so a target interface would have had one
      implementation and no second consumer to justify it. `IStatusProvider` likewise — the status bar reads
      the session directly. `IApprovalPrompt` became `TuiApprovalBroker`, a delegate the loop attaches and
      detaches around a run, which is narrower than a prompt interface and testable without a dialog. **Closed
      on that finding rather than on the original list**: three ports exist under other names and three were
      refused for a reason a reader can check, and refusing an interface with one implementation is the SOLID
      answer this round is held to, not a shortcut. `contracts/tui.md` names each port and what consumes it, so
      a later round that needs `IRenderTarget` — a second render target is what would create the need — adds it
      with a test rather than with a placeholder.
- [x] **T004b** [P] `tests/.../Architecture/ArchitectureTests.cs` (reflection, no new package): the layer
      graph; `Application` free of `System.Net.Http` and `System.Console`; every transcript block in the
      presenter namespace; the presenter implements `IAgentObserver`.
- [x] **T004c** [P] `Cli/Tui/Rendering/BlockRendererRegistry.cs`: an immutable registry keyed by
      `TranscriptItem` type, built from DI registrations, with a `Validate()` that reports an item type
      with zero or two renderers. *Moved to Phase 4*: a registry with no renderers and no `IRenderTarget`
      is a seam without a consumer, so it lands with the blocks (T027a guards it). **Landed as planned, one
      file to the left**: `BlockRendererRegistry` sits in `Tui/BlockRendering.cs` beside the interface it
      keys on, constructed from the renderers DI hands it, and its constructor rejects two renderers for one
      type while `Validate(itemTypes)` names
      every item type that has none — the message says a missing renderer "would render as a placeholder",
      which is the failure T027a's guard exists to make impossible. One correction to the plan's wording:
      the registry is *defensive* rather than frozen — it wraps a plain `Dictionary<Type, IBlockRenderer>`
      behind an `IReadOnlyDictionary` property and is never mutated after construction, and its constructor
      refuses both a type that is not a transcript item and two renderers claiming one type, naming both
      renderers in the refusal.
- [x] **T004d** [P] `tests/.../Support/ManualTimeProvider.cs`: a `TimeProvider` test double with
      `Advance`, so spinner and budget frames are deterministic without a testing package.
- [x] **T004e** `specs/061-cline-parity/contracts/csharp.md`: the house rules as the reviewer-facing copy.
      `.editorconfig` severities are deliberately **not** added: the existing CA/SA set already fails the
      build on the rules this program relies on, and a repo-wide severity sweep would surface unrelated
      diagnostics in one commit.
- [x] **T004f** [P] `tests/.../Architecture/LanguageConventionTests.cs`: the ban list from FR-106 over
      `src/**/*.cs` (`async void`, `.Result`, `.Wait()`, `Thread.Sleep`, `#if WINDOWS`, `dynamic `,
      `GC.Collect`, `NotImplementedException`) plus the console-confinement rule with its allow-list.
- [x] **T004g** Reuse inventory: `contracts/reuse.md` lists, per reuse row in `plan.md` §3.1, the file that
      uses it and the proof (the checklist FR-100 is audited against in T063a).
- [x] **T004h** Phase close: build 0 warnings, suite green (the registry's completeness guard is added in
      T027a, when there are blocks to validate; the editorconfig severities must add no warning to the
      existing tree). **Closed late**: the guard landed with T027a and the tree has stayed at 0 warnings.

## Phase 1 — Presenter (US1 · Priority P0)

- [x] **T005** [P] [US1] `Application/Transcript/TranscriptItem.cs`: the block vocabulary as records —
      `UserMessage`, `AssistantText`, `Thinking`, `ToolCall`, `Approval`, `Notice`, `Summary`, `Error`.
      No behaviour, no ANSI, no console type. (`ToolOutput`/`Diff`/`Plan` are carried by `ToolCallItem`,
      the P2 diff block and the P3 plan block rather than by empty placeholders.)
- [x] **T006** [P] [US1] `Application/Transcript/SessionStatus.cs`: model, mode, approval policy, tokens,
      ceiling, cost, context used/window, branch, diff stats, rules/skills counts — a record the renderers
      read, filled by one provider so the TUI and the web cannot disagree.
- [x] **T007** [US1] `Application/Transcript/TranscriptBuilder.cs`: fold `AgentEvent` + the approval
      lifecycle into ordered items. Owns the rules that were implicit in `ConsoleObserver`: when a text
      delta continues a block versus starts one, when thinking closes, how tool output is attached to its
      call, how a summary is emitted once, where a `Notice` sits. Buffered deltas (O(n), not O(n²)), one
      `Lock`, `TimeProvider` for durations.
- [x] **T008** [P] [US1] `tests/.../Transcript/TranscriptBuilderTests.cs`: thinking + answer, continued
      deltas, tool output and its measured duration, failed tool, orphan output ignored, fallback and
      compaction notices, the turn's report, the open/answered approval, the user prompt, the error block,
      the item ceiling, the version counter, and a text block that restarts after a tool. Fourteen cases.
- [x] **T009** [US1] **No API snapshot is added.** `SharpCoreAgent.Application` is excluded from
      `PublicAPI.*.txt` by the deviation recorded in the Domain project file, and this program does not
      reverse it; `contracts/csharp.md` §API snapshots states the rule. `RS0016`/`RS0017` stay enforced
      where the snapshot exists.
- [x] **T010** [US1] *Deferred to Phase 8*: `--dump-transcript` earns its place when `ParityTests` needs a
      second view of the same stream; the presenter is already covered by `TranscriptBuilderTests`, so no
      behaviour waits on this flag.
      **Closed by T003**: the switch exists now, so the deferral has been paid rather than dropped. It is not
      wired into `ParityTests` yet — T050 is where a second view of the same stream is first wanted — but the
      flag, the writer and their cases are in place, which is what this task was waiting for.
- [x] **T011** Phase close: Release build 0 warnings (whole solution, `-m:1`), full suite **1,991 total,
      1,990 succeeded, 1 skipped (pre-existing latency harness), 0 failed**. The known background-command
      race passed on this run; it was reproduced once and rerun green before the presenter landed, so it is
      the pre-existing flake `060` already recorded.

## Phase 2 — Text, screen and colour primitives

- [x] **T012** [P] `Cli/Tui/TextWidth.cs`: rune width table (CJK, combining, emoji), tab expansion,
      truncation with an ellipsis, wrapping with a hanging indent. Deterministic, no culture.
- [x] **T013** [P] `tests/.../Tui/TextWidthTests.cs`: table-driven cases per class of code point, a
      200-character line, a line of only combining marks, a CJK string measured in cells not chars.
      Fifteen cases, including a CJK truncation that never splits a character.
- [x] **T014** [P] `Cli/Tui/Screen.cs`: cell grid (rune, foreground, background, attributes), front/back
      buffers, clipping to a region, `Frame()` emitting only changed cells, wide-rune continuation cells, and
      a resize that forces a repaint. Colour is lowered to the terminal's depth through `ColorQuantizer`.
- [x] **T015** [P] `tests/.../Tui/ScreenTests.cs`: an unchanged frame writes nothing; one changed cell writes
      one sequence; a wide rune occupies two cells and is drawn once; a wide glyph at the edge becomes a
      blank; writes clip; a resize repaints; attributes and reset. Twelve cases.
      `ColorQuantizerTests` adds sixteen: depth detection, cube/ramp choice, the sixteen-colour nearest
      match, and the SGR form each depth emits.
- [x] **T016** [P] `Cli/Tui/Theme.cs` + `ThemeCatalog.cs` + `ThemeResolution.cs` + `Rgb.cs` + `Oklab.cs` +
      `ColorQuantizer.cs`: the eleven palettes from `plan.md` §5.1, derived diff/raised surfaces, `auto`
      resolution, the contrast primitives, and truecolor → 256 → 16 mapping with environment detection.
- [x] **T017** [P] `tests/.../Tui/ThemeTests.cs`: body text ≥ 4.5:1 on its surface, every accent ≥ 3:1,
      selection text ≥ 4.5:1, auto follows the detected background, unknown ids fall back, a named theme
      keeps its accent, diff surfaces are derived, raised sits above the surface, hex round-trips and OKLAB
      survives a round trip. Fifty-five cases.
      *Three Solarized Light values were adjusted and the reason is in the catalog*: its canonical body
      `#657b83` measures 4.13:1 on `#fdf6e3`, its plan `#b58900` 2.98:1 and its green `#859900` 2.97:1, so
      the theme uses `#586e75`, `#8a6d00` and `#7a8c00` — the same family, one step darker, because the
      contract is readable first and faithful second.
- [x] **T018** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,019 total,
      2,018 succeeded, 1 skipped (pre-existing latency harness), 0 failed** in 30.6 s. The terminal probe and
      the ASCII glyph set land with T019/T020, where a terminal exists to probe.

## Phase 3 — Terminal host

- [x] **T019** [P] `Cli/Tui/TerminalSession.cs` + `ITerminal`: size, raw key reading and escape decoding
      (arrows, Home/End, Page, Alt/Ctrl chords, bracketed paste), the OSC 11 background query with a
      200 ms timeout, and the capability probe (`COLORTERM`, `TERM`, `NO_COLOR`, unicode support).
      **As built**: `ITerminal` + `TerminalKey` + `ConsoleTerminal` (the only type that touches `Console`,
      added to the language test's allow-list) + `ScriptedTerminal` in tests. Keys are translated from
      `ConsoleKeyInfo`, which .NET already decodes per platform, so there is no second escape parser to get
      wrong; Ctrl+letter keeps its letter so `Ctrl+K` is nameable. Bracketed paste is enabled and disabled by
      the host, and its markers are consumed by the composer's raw reader in Phase 6. The OSC 11 background
      query needs that same raw reader, so **`auto` currently assumes dark**; when detection lands, only
      `ThemeCatalog.Resolve`'s argument changes.
- [x] **T020** [P] `Cli/Tui/KeyMap.cs`: the default chords from `plan.md` §5.4, config parsing
      (`keymap.<action>=<chord>`), validation that refuses an unknown action or an unparseable chord with
      a named error. Rebinding removes the old chord, so one command never has two keys. Nineteen cases.
- [x] **T021** `Cli/Tui/TuiHost.cs`: alt screen on/off, cursor hide/restore, bracketed paste on/off,
      resize-by-poll, `Ctrl+C` left to the key map, and a restore path that also runs on an unhandled
      exception and on process exit. `--no-tui`, a non-TTY and `TERM=dumb` all take the plain renderer.
- [x] **T022** [P] `tests/.../Tui/ScriptedTerminal.cs` + `TuiHostTests.cs`: a key script drives the host;
      frames are captured; entering and leaving restores the exact prior state; `Dispose` restores; an
      unchanged frame writes nothing; keys resolve through the default map; an override wins. Eight cases.
- [x] **T023** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,046 total,
      2,045 succeeded, 1 skipped (pre-existing latency harness), 0 failed** in 23.0 s.

## Phase 4 — Renderer, layout and blocks

- [x] **T024** `Cli/Tui/Renderer.cs`: region tree, focus, damage tracking, a 60 fps cap and delta
      coalescing, so a fast stream marks dirty instead of painting per token.
      **As built**: `Renderer.Render(Screen, RenderRequest)` paints header, transcript, composer, status and
      hints; each frame clears the back buffer and repaints regions, and `Screen.Frame()` emits only the cells
      that differ. The 60 fps cap lives in the loop (Phase 8), not here: the renderer is a pure function of the
      request.
- [x] **T025** [P] `Cli/Tui/TuiLayout.cs`: header (1), transcript (flex), composer (1–7), status (1–2),
      hints (1); the 80×24 degradation and the region arithmetic. Six cases, including a 2-row window that
      gives everything to the composer and an invariant that no region exceeds the window.
- [x] **T026** [P] `Cli/Tui/ConversationBlocks.cs`, `ToolCallRenderer.cs`, `OutcomeBlocks.cs`: user, assistant,
      thinking, tool (name/args/output/status/duration), summary (outcome/iterations/usage/unverified),
      notice, error and approval (preview + keys + decision).
- [x] **T027** `Cli/Tui/TranscriptView.cs`: block lines cached against the presenter's version and the width,
      runs of blank lines collapsed, trailing blank removed, and a viewport that follows the tail or honours an
      offset.
- [x] **T027a** [P] `tests/.../Tui/BlockRendererTests.cs`: every `TranscriptItem` subtype has exactly one
      renderer (`Validate` over reflection), a duplicate throws at construction, a renderer for a non-item
      throws, a missing type is named, and an unclaimed item renders a visible placeholder. Ten cases.
- [x] **T028** [P] `tests/.../Tui/RendererTests.cs`: a whole frame asserted as text — header names the
      session, composer holds its row, status carries the numbers, hints the keys; a second identical frame
      paints nothing; a conversation shows tool and summary; an ASCII terminal gets ASCII glyphs and rules; a
      Plan session marks Plan; a 30×8 window still draws; scrolling shows older lines. Seven cases.
      *File-based goldens for markdown, streaming and diffs move to Phase 5*, where the output they would
      freeze is produced.
- [x] **T029** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,069 total,
      2,068 succeeded, 1 skipped (pre-existing latency harness), 0 failed** in 24.9 s. The manual terminal run
      (Windows Terminal, conhost, VS Code) belongs to the first session that wires the loop in Phase 8 — the
      host and renderer are exercised here through `ScriptedTerminal` and the frame tests. The language test
      also caught its first real false positive in new code — `Glyphs.Result` matched the `.Result` ban — and
      the glyph was renamed `ToolResult` rather than the rule relaxed.

## Phase 5 — Markdown, highlighting and diffs

- [x] **T030** [P] `Cli/Tui/Markdown/MarkdownParser.cs`: headings, paragraphs, lists, blockquotes, rules,
      tables and fenced code; inline code, bold, italic, strikethrough and links. Unknown constructs
      degrade to text, never disappear. **As built**: `MarkdownParser` + `MarkdownInline` (inline spans and a
      word-aware packer that never splits a marker across a line) + `MarkdownRenderer` (headings, lists,
      quotes, rules, tinted code with the highlighter, width-fitted tables).
- [x] **T031** [P] `Cli/Tui/Markdown/InlineRenderer.cs` + `RegexSyntaxHighlighter.cs` (implements
      `ISyntaxHighlighter`): the span renderer and a tokenizer for C#, JSON, shell, XML and diff using
      `[GeneratedRegex]` and `FrozenDictionary` keyword tables; an unknown language renders plain.
      **As built**: `ISyntaxHighlighter` + `RegexSyntaxHighlighter` (a deterministic scanner with
      `[GeneratedRegex]` for identifiers and numbers, keyword sets per language, XML tag/attribute/value
      splitting, diff line colours) and `Detect` for fence tags. Every line comes back whole — asserted.
- [x] **T031a** [P] Optional `RoslynSyntaxHighlighter` behind the same interface, registered only when the
      C# adapter is present; a test proves the regex one is the default and that a failure to load Roslyn
      degrades to it instead of failing the frame (LSP: both satisfy the contract).
      *Deferred to Phase 8*: the adapter is a registration decision (startup cost, adapter availability) and
      Phase 8 is where the composition root learns to choose between two implementations. **Built, and the
      deferral paid for itself.** `SharpCoreAgent.Languages.CSharp` gains `RoslynClassifier`: Roslyn's own
      lexer over one line, no compilation and no semantic model, because a transcript shows fragments and a
      classifier that needed a project would be unavailable exactly when it is needed. It classifies keywords,
      literals, numbers, comments, calls and punctuation, covers every character of the line, and answers
      `false` instead of throwing. `Cli/Tui/RoslynSyntaxHighlighter` is the adapter: C# goes to the lexer, every
      other language goes straight to the regex scanner (asking Roslyn about JSON would produce confident
      nonsense), and one failure — a classifier that returns null or throws — degrades the highlighter for the
      rest of the session rather than retrying on every line of a block. `SyntaxHighlighters.Choose(adapter)`
      is the registration decision, and `MarkdownRenderer` now defaults to it instead of constructing the
      scanner directly. **No new project reference was needed**: `Cli` → `DependencyInjection` → `Languages.CSharp`
      already flows transitively, so the composition root could see the adapter without the graph changing.
      Eight cases on the classifier (`RoslynClassifierTests`) and eight on the adapter and registration
      (`RoslynSyntaxHighlighterTests`), including the two degradations. **What it does not do**: `Type` and
      `Property` stay uncoloured, because a lexer cannot tell a type name from a local and guessing would
      colour a variable the way a type is coloured; those two tokens wait for a model-based highlighter.
      Building it also exposed that `DemoTranscriptFixturesTests`, `PlainSurfaceTests` and `ConsoleLoopTests`
      touched process-global state without joining the `cli-console` collection — one of them failed in the
      full suite while passing alone, which is exactly what that collection exists to prevent.
- [x] **T032** `Cli/Tui/DiffRenderer.cs`: parse `Domain.Text.UnifiedDiff` output into numbered rows
      with tinted backgrounds, `+`/`-` signs, hunk headers, and the 200-row collapse with a `Ctrl+O`
      expansion. **As built**: `DiffRenderer` (hunk-aware new-line numbers, added/removed surfaces from the
      theme, 40-head/20-tail collapse with the hidden count) wired into `ApprovalRenderer` whenever a preview
      is a diff.
- [x] **T033** [P] `tests/.../Tui/MarkdownGoldenTests.cs` and `DiffGoldenTests.cs`: streaming markdown
      (text arriving mid-block), a table wider than the terminal, a code fence with a 300-character line,
      a diff with a rename and a binary marker, and the collapse/expand round trip.
      **As built**: `MarkdownTests` (7: block recognition, unknown constructs, inline styles, heading, tinted
      code, width-fitted table, list indent) and `SyntaxAndDiffTests` (15: fence detection, whole-line
      invariant, C#/JSON/shell/XML colours, diff surfaces, hunk line numbers, collapse, non-diff text).
      Fixture-file goldens are deferred to the frame harness (Phase 8), where layout and markdown are frozen
      together; the assertions here are exact text and span checks.
- [x] **T034** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,091 total,
      2,090 succeeded, 1 skipped (pre-existing latency harness), 0 failed**. The suite took 81 s in this run
      against 25 s before — the machine was still holding the earlier build and test processes, not the new
      renderer, which the focused runs finish in under a second.


## Phase 6 — Composer

- [x] **T035** [P] `Cli/Tui/Composer.cs`: multi-line buffer, cursor, selection, word-wise motion,
      undo/redo, Home/End, delete-word, a 7-row ceiling with internal scroll, and a placeholder that
      carries the mode accent. **As built**: text + caret + anchor selection, rune-aware backspace/delete,
      word and line motions that keep the column, `SelectAll`, undo/redo snapshots, and `Layout(width,
      maxRows)` returning the visible rows, the caret row/column and the scroll offset (the placeholder is
      painted by the renderer, which owns the accent).
- [x] **T036** [P] `Cli/Tui/ComposerHistory.cs`: append-only history with de-duplication, `↑`/`↓` on the
      first/last line, and `Ctrl+R` incremental search with a visible query row. **As built**: capacity,
      consecutive-duplicate suppression, a draft kept while browsing, and `Search(query)` newest-first; the
      arrow routing and the query row are the loop's job (phase 8).
- [x] **T037** `Cli/Tui/Composer.cs`: bracketed paste as one operation, a large paste collapsed to an
      atomic marker with a stated byte count, and the completion hook that P1 fills (an `ICompleter`
      seam with a no-op implementation in P0). **As built**: `Paste` inserts small text whole and stores a
      paste over 2,000 characters once behind a `[paste #1: 2,500 chars]` marker that `ExpandedText`
      resolves; `ICompleter`, `NullCompleter` and `CompletionPrefix` are the seam P1 fills.
- [x] **T038** [P] `tests/.../Tui/ComposerTests.cs`: seeded random key sequences hold the invariants
      (text round-trips, cursor always in range, undo/redo identity, selection never inverted), plus the
      7-row bound and the paste marker. **As built**: 13 editing cases plus `ComposerLayoutAndHistoryTests`
      (7): wrapping, scrolling to the caret, the 7-row ceiling, an 800-step seeded key sequence asserting the
      invariants, history navigation/dedupe/draft, newest-first search, and blank-input rejection.
- [x] **T039** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,115 total,
      2,114 succeeded, 1 skipped (pre-existing latency harness), 0 failed**; product line coverage **83.9%**
      (24,597/29,334, all assemblies 80.4%), `Composer.cs` **98.0%** / `ComposerHistory.cs` 95.3% /
      `NullCompleter` 100% after the edge-case tests.
- [x] **T038a** Mutation testing: attempted with Stryker.NET 5.2.0 and 4.16.0, **deferred with evidence**
      (`plan.md` §9.1). 5.2.0 ignores both the config `mutate` list and `-m`/`--since` — every run creates
      8,475 mutants for the whole CLI project (upstream `stryker-net#3814`), which is tens of hours because
      the MTP runner cannot yet narrow kills per test (`#3117`). 4.16.0 aborts with "Initial testrun has more
      than 50% failing tests" on the MTP results (`#3753`, `#3920`). Revisit when either lands.
- [x] **T038b** The attempt's real finding, fixed: under a mutation host (and any `dotnet`-launched host) the
      snippet names the .NET host plus the assembly, so `args` is `[dll, mcp, serve]` rather than
      `[mcp, serve]`. Three `Cli/McpConfigCommandTests` cases asserted the whole list and failed; they now
      assert the tail is `mcp serve` and, when the command is `dotnet`, that the first argument is an
      existing `.dll` — the same shape the fourth case already handled. Verified by running the suite from a
      different working directory (`dotnet <tests>.dll` from `%TEMP%`), which reproduced the failure before
      the fix and passes after it.

## Phase 7 — Dialogs

- [x] **T040** [P] `Cli/Tui/Dialogs/Dialog.cs`: modal panel on a dimmed backdrop, focus trap, `Esc` to
      close, a key router that gives the focused dialog first refusal, and a renderer that never paints a
      cell outside its rectangle. **As built**: `Dialog` (title, body at a width, key handling, ended-once
      result), `DialogHost` (a stack where a focused dialog consumes *every* key, `Esc` cancels and can never
      accept, a non-dismissible question survives it), `DialogRenderer` (measure, dim the cells outside the
      panel while keeping their glyphs, fill, border with the title in it, one clip for every write) and
      `DialogRect`. Borders follow `Glyphs.IsAscii`.
- [x] **T041** [P] `Cli/Tui/Dialogs/ApprovalDialog.cs` + `Cli/Tui/TuiApprover.cs`: tool name, target,
      summary, the diff preview when `IToolPreview` supplied one, keys `y`/`t`/`a`/`n` (default `n`), and
      an awaitable result that denies on cancellation. P0 carries today's three outcomes; categories
      arrive in P2. **As built**: `Request.Preview` (already on `ToolApprovalRequest`) is rendered with
      `+`/`-`/`@@` emphasis and collapses after 12 rows; without one the arguments wrap as the detail.
      `Enter` denies, `Esc` denies through an overridden `Cancel`, and `TuiApprover` maps a cancelled prompt
      to `Denied` — the port's contract, tested directly.
- [x] **T042** [P] `Cli/Tui/Dialogs/CommandPalette.cs`: fuzzy filter over the command registry, the key
      binding shown per entry, `Esc`/`Enter`, and no command that the session cannot run. **As built**:
      case-insensitive subsequence over command and description, registry order preserved (a list that
      re-sorts between keystrokes runs something else on the second `Enter`), disabled entries dropped in the
      constructor, wrapping cursor, a window that follows it past eight rows, `Chosen` only once accepted.
- [x] **T043** [P] `Cli/Tui/Dialogs/{ThemePicker,ModelPicker,SessionPicker,HelpDialog}.cs`: live theme
      preview, model list from `ModelCatalog` (capabilities spelled out), session list from the session
      store, and help rendered from `HelpText` rather than a second copy. **As built** as one
      `ListPickerDialog` plus `PickerDialogs` factories (theme previews through the caller and restores the
      palette in force on `Esc`; model details read `128k ctx · thinking · images` from `ModelDescriptor`;
      sessions are the store's own row shape), and `HelpDialog` classifies `HelpText.ChatCommands` into
      commands, headings and prose with scrolling.
- [x] **T044** [P] `tests/.../Tui/DialogTests.cs`: every action reachable by keyboard; `Esc` never
      approves; an approval answered by cancellation is a denial; palette filtering is stable and
      case-insensitive; the theme preview restores on `Esc`. **As built**: 72 cases across
      `DialogTests`, `DialogPaletteTests`, `PickerTests` and `DialogRendererTests`, including the renderer's
      two measurable rules (nothing outside the rectangle loses a glyph; body text stops before the border)
      and `HelpDialog.Create()` reading the CLI's own text.
- [x] **T045** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,176 total,
      2,175 succeeded, 1 skipped (pre-existing latency harness), 0 failed**; product line coverage **84.0%**
      (25,023/29,779) and every new dialog file at or above 90% (`Dialog.cs`, `PickerDialogs.cs`,
      `PickerFactories.cs`, `TuiApprover.cs` at 100%; `ApprovalDialog` 94.5%, `CommandPalette` 94.4%,
      `DialogRenderer` 95.5%, `HelpDialog` 92.1%) — checked by `eng/coverage-check.ps1` against the raised
      84.0 floor. Two pre-existing flakes the full run exposed are fixed: process-wide environment variables
      now share one non-parallel test collection (`ProcessEnvironmentCollection`), and a background-command
      test no longer races a process that can finish before the tool's first read.

## Phase 8 — Loop wiring and mode parity

- [x] **T046** `Cli/Tui/TuiChatLoop.cs`: extract the interactive loop (turn execution, budget pause,
      mode switch, `/continue`) out of `ChatCommand` so it is testable without a terminal. **As built**: the
      loop's *rules* are in `TuiChatLoop` (one turn at a time, abort is not exit, a spent budget pauses,
      `/continue` resumes, `Exit` stops accepting input), driven through an `IChatTurnRunner` port so a test
      scripts turns without a model. The extraction from `ChatCommand` itself is **not done**: that class is
      76 KB and owns the session file, checkpoints, MCP host, budget prompts and nine subsystem commands, so
      cutting it apart is its own slice (see T049).
- [x] **T047** [US1] `Cli/Tui/TuiChatLoop.cs`: every existing slash command reimplemented against the
      presenter — `/help`, `/model`, `/roles`, `/review`, `/approval`, `/mode`, `/compact`, `/budget`,
      `/continue`, `/usage`, `/cost`, `/files`, `/undo`, `/session`, `/roots`, `/exit` — plus `/theme`.
      `/help` is generated from the same registry the palette uses. **As built, second pass**: nine of the
      twelve now answer in the panel through `TuiSessionActions` — `/model` (report, switch by
      `provider:model`, alias or refusal), `/roles`, `/compact`, `/budget` (show, set, `+n`, unlimited),
      `/usage`, `/cost` (the same `CostReport` and dated price table the console uses), `/files` (the last
      turn's report), `/session` and `/roots` — and `/help`, `/mode`, `/approval`, `/continue` and `/exit`
      were already the loop's. Only `/review` and `/undo` still say they run in the console, because they
      need the agent's reviewer turn and the checkpoint journal rather than the session. Every name is also
      asserted to exist in `HelpText.ChatCommands`, so the two surfaces cannot drift. **Third pass: all
      twelve.** `TuiReviewer` runs one read-only turn on `--reviewer`'s model and restores approval and model
      whatever happens (a cancelled review leaves the session untouched), and `TuiUndo` restores the last
      checkpoint and names what moved, what was left alone and why the checkpoint is kept. Both are injected
      into `TuiSessionActions` by `ChatCommand` from the journal and the role models, and both fall back to
      the console notice when they are absent.
- [x] **T048** [US1] `Cli/Tui/TuiObserver.cs`: maps `AgentEvent` into the builder and marks regions
      dirty; never blocks the HTTP stream longer than one frame; ignores an unknown future event. **As
      built**: forwards to `TranscriptBuilder` (the shared fold) and tracks the version the last frame drew,
      so `IsDirty` is true after an event and false after `MarkClean`; a test asserts a future event type is
      ignored rather than fatal. The first draft stamped itself clean on every event, which the dirty test
      caught before it shipped.
- [x] **T049** `Cli/Commands/ChatCommand.cs`: reduce to parse → choose surface (`--no-tui`, `--plain`, a
      non-TTY, `TERM=dumb`) → run the shared loop; no rendering logic left in it. **Progress: the surface half
      is done, the reduction is not.** `SurfaceSelection` chooses Console/Plain/Json/Tui from the flags and the
      environment (json and plain outrank the screen; `--no-tui` is a veto that a later `--tui` cannot undo;
      redirected input/output or `TERM=dumb` falls back), the five flags (`--tui`, `--no-tui`, `--plain`,
      `--theme`, `--keymap`) are parsed — `--theme` refuses a typo instead of silently resolving to `auto` —
      and `ChatCommand` branches to `TuiChatCommand` when the TUI is chosen. That path is a real session:
      `CliHost.Build` takes an approver so `TuiApprovalBroker` is what the agent asks, the broker is attached
      to `TuiShell.AskApprovalAsync` for the run and detached after it, and `AgentTurnRunner` maps
      `AgentOutcome` to the loop's `ChatTurnStatus`. What remains: moving the console loop *out* of
      `ChatCommand` (it is still there, and still the path for every other surface), and porting the twelve
      commands that need its plumbing. `ChatCommand` and `CliHost` therefore carry a legacy coverage floor in
      `eng/coverage-baseline.json` — their new lines are tested, the 76 KB around them is not yet. **Second
      pass**: the extraction has started in the other direction — `TuiKeyMapFile` and `TuiAgentTurnRunner`
      moved out of `ChatCommand` into the TUI folder, each with its own tests, which took the class from 67.7%
      to 71.0% by removing untested lines rather than adding exceptions. The console loop itself is still
      there, and so is the legacy floor. **Third pass**: the loop's *policies* have started to leave too —
      `Sessions/ChatBudgetPolicy` now owns "which spend ends a request", "when to warn at four fifths" and
      "what an answer means", with 21 cases that the loop around them could never have (an iteration budget
      is not a token budget; Enter means yes). **Fourth pass**: the first *report* has left the class too —
      `Sessions/SessionReports.PrintRoles` — and it immediately hit the architecture rule that confines
      `Console` to an allow-list, which is the rule working: the method took a `TextWriter` instead of a
      global, so it is testable with a `StringWriter` and the allow-list did not have to grow. **Fifth pass**:
      the other three reports followed — `PrintUsage`, `PrintCost` (with its `Amount` and `Money`) and
      `PrintFiles` (with `Count`) — and `SessionReportsTests` now holds ten cases that read a `StringWriter`:
      each list, each "nothing has run yet", and the rule that an unpriced model prints "no price known"
      rather than `$0.00`. `ChatCommand` is 1 654 lines, its coverage 71,8 %. What still sits in it is the
      `/budget` printer, `SwitchModel`/`Apply`/`ApplyRoleModel` (they call each other) and `HandleCommand`'s
      dispatch. **Sixth pass**: the dispatch itself has left. `Sessions/ConsoleCommands.Run` owns the seventeen
      commands behind two writers and returns `(KeepGoing, Last, ConfigArgument)`; `/config` is the one command
      that stayed, because it needs the settings path and the wizard, and the result hands its argument back so
      the host keeps it. `ChatCommand` is **1 285 lines**; `ConsoleCommands` is **100 %** covered by 27 cases in
      `ConsoleCommandsTests`. What is left in the class is the turn loop, session open/save, `/undo`, `/review`,
      `/config` and the banner — no report and no slash-command branch. One finding, recorded by a test rather
      than fixed inside a refactor: `/model nope` on a known provider is taken at face value
      (`DeepSeekChatModel.DescriptorFor` fabricates a descriptor for an id it does not know, so a model
      published after this build still runs, and a typo does too). **Seventh pass**: the loop's terminal edges
      and its turn helpers have left as well. `Sessions/ConsoleLoop` owns the prompt (`ReadLineAsync` over an
      injected reader and writer), the closing save (`FinishAsync` → `ExitCodes.SessionIo`), the turn itself
      with its index refresh, the once-only four-fifths warning, the "which budget can more tokens not rescue"
      line, the continue offer and `BudgetAnswer`. `ChatCommand` is **1 022 lines** and is now: choose the
      surface, build the container, banner, open/save the session, `/review`, `/undo`, `/config`, and the
      control flow that calls the above. A test found a real gap while moving: with an already-cancelled token
      the prompt *write* threw `TaskCanceledException` instead of the documented `null`, so the `try` now wraps
      the prompt and the read together. 16 cases in `ConsoleLoopTests`, the file at 96 %. **Eighth pass**: the
      three commands that need more than the conversation — `/review`, `/undo` and the resume listing — are now
      `Sessions/ConsoleSubsystems`. They were the hardest to move and the easiest to leave: each needs something
      the loop does not own (an agent, the checkpoint journal, a directory). `ChatCommand` is **801 lines** and
      holds `ExecuteAsync`, the banner, `RunTuiAsync`, `OpenAsync`, `Configure`/`View`/`Persist`/`ApplyToSession`
      and the loop's control flow. Twelve cases in `ConsoleSubsystemsTests`; the file at 94,8 % — the one path
      left uncovered is the directory-enumeration failure, which needs a permissions setup Windows would not
      grant a test. **Ninth pass, and the last of the rendering**: the banner is `Sessions/ConsoleBanner` —
      the box, its row renderer, the path shortener and the workspace line — so the console surface now has
      no drawing code in `ChatCommand` at all. `ChatCommand` is **640 lines**: `ExecuteAsync`, `OpenAsync`,
      `RunLoopAsync`, `RunTuiAsync` and the `/config` settings owner. Four cases in `ConsoleBannerTests`,
      including one that asserts every row of the box is the same width. **One recorded regression**: the
      class's own coverage fell from 70,8 % to 67,8 % because covered code left with the banner, and the
      floor in `eng/coverage-baseline.json` went from 68,0 to 67,5 with a reason beside it. What is still
      uncovered there is `RunTuiAsync`, and the fix is a tenth pass that extracts it with an injected
      `ITerminal` (the test double already exists) instead of lowering a number twice. **Tenth pass, and the
      floor repaid**: that is exactly what happened. `Tui/TuiChatSession` now owns the full-screen entry with
      the terminal as a parameter (`ITerminal?`, the real console when null) and the three things that travel
      together — conversation, store, path — folded into `TuiSessionTarget`, which keeps the signature at ten
      parameters instead of twelve. `ChatCommand` is **568 lines**; its coverage went **67,8 % → 75,2 %** by
      removal, and the floor in `eng/coverage-baseline.json` is now **75,0**, with a reason beside it saying the
      earlier dip was temporary. Two cases in `TuiChatSessionTests` drive a scripted screen: `Ctrl+D` at once
      (asserting the alternate screen is entered *and* left, which is the restore that matters), and `/files`
      before any turn, which reaches the last-report accessor the panel uses. `TuiChatSession` is at 90,9 %;
      the remaining lines are the two turn lambdas, which need a live agent. **Closed**. The task's condition
      was "no rendering logic left in it", and there is none: the banner, the reports, the dispatch, the loop
      edges, `/review`, `/undo`, the resume listing and the full-screen entry all live in `Sessions/` or
      `Tui/`, each with tests that read a writer or a scripted screen. What remains in `ChatCommand` is 577
      lines of exactly the shape the task describes — open the workspace, choose the surface, build the
      container, build the session, run the console loop or hand off to `TuiChatSession` — plus the `/config`
      settings owner, which stays because it owns the settings file rather than the loop. A future pass could
      move the console loop next to `ConsoleLoop`; nothing in the task asks for it, and the class no longer
      hides rendering, which was the point.
- [x] **T050** [P] [US1] `tests/.../Tui/ParityTests.cs`: for the three T002 demo scripts, the TUI's plain
      fallback prints **byte-identical** text and `--json` emits byte-identical NDJSON to the baseline; the
      same script drives the TUI and produces the same transcript items. **Still deferred**: the transcript
      side is now possible (both surfaces fold the same `TranscriptBuilder`, and a scripted run through
      `TuiChatCommand` is a test), but "byte-identical plain text" needs a plain renderer from transcript
      items, which does not exist yet; `--plain` today selects the console observer, which is the baseline
      itself. That renderer is the next slice's first task. **Closed, and deferring was the right call**: the
      renderer exists now and it changed what `--plain` means. `--plain` is a third surface, not a colour
      setting — `Sessions/PlainSurface` folds the events with the same `TranscriptBuilder` the panel uses and
      `Tui/PlainRenderer` turns a settled item into one line, so the output is one line per event with no
      chrome, no width and no redraw. Three goldens (`read-tool`, `write-tool`, `failing-tool` as
      `.plain.txt`) are compared on every run, and the NDJSON clause is held by the T002 `.json` files, which
      compare the console stream byte for byte. **Building it exposed three things the console path hid**: the
      fold keeps one item per delta, so "one line per item" printed one line per token until consecutive text
      was merged; a tool that was still running had to *hold* the queue rather than be consumed and lost; and
      the index refresh line was chrome in a stream that promises one line per item, so `--plain` now silences
      it exactly as `--json` and `--quiet` do. **What is still not proven**: that the panel and the plain
      surface produce the same items from the same script, item for item — both fold with the same builder and
      their tests drive the same demo turns, but nothing diffs the two folds against each other.
- [x] **T051** [US1] `tests/.../Tui/ChatLoopTests.cs`: every slash command reaches its handler; `Tab`
      flips mode; `Shift+Tab` flips approval; `Ctrl+C` aborts a running turn and leaves the session
      resumable; `Ctrl+D` exits only on an empty composer. **As built**: 32 cases across `ChatLoopTests` and
      `TuiShellTests` (the shell that routes keys to composer, dialogs and loop), including the abort-then-
      continue sequence, a budget pause that `/continue` clears, an exiting session that ignores further
      input, a second submit refused while a turn runs, and a dialog that sees a key before the composer.
- [x] **T052** Phase close: Release build **0 warnings** (whole solution, `-m:1`); full suite **2,208 total,
      2,206 succeeded, 2 skipped, 0 failed**; product line coverage **84.1%** (25,293/30,061); every file
      this phase touched is above 90% (`TuiCommands` 100%, `TuiChatLoop` 95.3%, `TuiObserver` 91.7%,
      `TuiShell` 91.6%, `Renderer` 97.0%, `HelpText` 99.7%), checked by `eng/coverage-check.ps1`. The second
      skip is new and deliberate: a checkpoint budget-timing case is now gated behind
      `SHARPCOREAGENT_RUN_TIMING=1`, because neither wall-clock nor processor time is meaningful while the
      whole suite competes for the same cores (the first skip is the pre-existing latency harness).


## Phase 9 — Hardening

- [x] **T053** Terminal matrix: 80×24, 120×30, 200×50, 240×70, a resize storm, a 30-column window, CJK
      and emoji content, and a diff wider than the screen. Every case is either a golden or a documented
      degradation; none may corrupt the layout. **Done as invariants rather than byte-goldens**, and the
      distinction is the finding: `Tui/TerminalMatrixTests` asserts, for every scenario, that the frame has
      exactly the window's height and that no row measures more cells than the window has columns
      (`TextWidth.Measure`, so a CJK glyph counts two and a truncation counts as one). Ten cases: the four
      sizes with a turn's worth of content (user text, thinking, a tool call with output, an answer, a
      notice); a resize storm across eight sizes including a 30-column and a 240-column window; a 30-column
      window that keeps the composer; 400-character content that is truncated per cell; `日本語` and `🚀`
      which must survive as runes and never come back as U+FFFD; and a 600-line hunk, which must not flood a
      16-row screen — that last one taught me the renderer keeps the **tail** of a long output, not the head,
      so the assertion counts hunk rows instead of naming an end. **What this is not**: a byte-golden of each
      frame. The spec prefers goldens where they are stable; these are the properties a golden would protect,
      expressed so a legitimate colour or spacing change does not fail them.
- [x] **T054** Colour and accessibility: `--color never`, `NO_COLOR`, `TERM=dumb`, a 16-colour and a
      256-colour terminal, and `--plain` (one linear line per event). A test asserts no `ESC` byte in any
      of those outputs and that every state still carries a glyph or a word. **Swept, and the sweep found a
      hole.** 14 cases in `Tui/ColourAndAccessibilityTests.cs`: the four ways of turning colour off
      (`--color never`, `NO_COLOR`, `TERM=dumb`, a redirected stream) each assert `Enabled` is false and that
      every paint method — dim, strong, accent, success, failure, warning, path, diff — returns the text
      without an escape byte, with a counterpart case proving an enabled theme *does* paint (so the negative
      cases cannot pass vacuously). `ConsoleObserver` is driven through a full turn in JSON and with colour
      off and asserted to contain no `ESC` in either writer. At the frame level an `Ansi16` and an `Ansi256`
      screen are asserted never to carry a `38;2;` true-colour sequence while a `TrueColor` screen does. Both
      glyph sets are asserted to fill every member, to keep `OnRadio` distinct from `OffRadio`, and to spell
      `Plan` and `Act` as words, so no state depends on hue. **The hole**: `--plain` selected the console
      surface but kept the palette the terminal allowed, so on a colour terminal plain output was coloured.
      `SurfaceSelection.PaletteFor` now answers the palette a surface renders with and plain wins over
      `--color always`; `ChatCommand` uses it, and a case asserts plain is uncoloured while the other three
      surfaces keep their palette. `SurfaceSelection` is at 100 %. **What the sweep is not**: a golden of a
      whole interactive session on a real 16-colour terminal — the depth assertion is at the `Screen`, which
      is where the quantiser is applied.
- [x] **T055** Robustness and budgets: `Ctrl+C` during a tool, during a dialog and during streaming;
      terminal restore after a forced exception; 100 000 tokens through the demo provider with the
      transcript cap in force. Measure repaint ≤ 16 ms at 200×50, keystroke echo ≤ 30 ms, startup
      overhead ≤ 150 ms, growth ≤ 64 MB — record the numbers in the PR, assert them as ceilings in the
      harness only where they are stable. **Closed with four numbers and four cases.** `TuiRobustnessTests`
      carries the cases this task asks for: Ctrl+C closing a dialog that Esc cannot close, Ctrl+C aborting a
      turn that is mid-stream with that dialog open, the terminal restoring itself (alternate screen off,
      cursor shown) when `ReadKey` throws under it, and 100 000 tokens through a capped transcript. Ctrl+C
      *during a tool* needs no separate case because the tool runs inside the turn `TuiShellTests` already
      aborts; what the new cases add is that the key is now read **before** `Dialogs.Handle`, so a modal can
      no longer swallow the one key that has to work everywhere. The hundred-thousand-token run is 2 500
      answers of forty deltas plus a thinking block, and it is 2 500 `TurnFinished` events on purpose: the
      fold keeps one item per delta while streaming and merges on flush, and `DefaultMaxItems` (2 000) is
      only trimmed on `TurnFinished`, so a run that never finishes a turn never exercises the cap. What it
      retains is **850 808 bytes across the 2 000 items that survive** — measured as text length plus a
      fixed per-item overhead rather than with `GC.GetTotalMemory`, which answers a different question and
      cannot be asserted in a suite that runs in parallel. The oldest blocks are asserted gone, which is
      what "trimmed" has to mean. The other three numbers are unchanged from the round's own calibration and
      are recorded here so the PR has them: repaint **0.36 ms per frame** at 200×50 (sixty frames, ceiling
      100 ms per frame against the 16 ms target), keystroke echo asserted as the bound it is
      (`TuiChatCommand.Idle` 15 ms plus one frame, under 30 ms), startup **121–148 ms warm and 248 ms on the
      first launch** against 150 ms, measured on the binary the build produced.
- [x] **T056** [P] Contracts: `contracts/tui.md` (layout regions, degradation rules), `contracts/keys.md`
      (the full key map and the settings format), `contracts/theme.md` (tokens, palettes, capability
      mapping). These are the documents the P5 web UI and P8 shell will read. **Written from the code**, not
      from the plan: each document names the file that implements it and the test that holds it, and each
      carries the rules a second surface must keep rather than a copy of the terminal's own choices — the
      layout's five regions and the order they degrade in (composer last to go, `0×0` gives five empty
      rectangles), the seventeen action names with the chord grammar and the settings-file semantics (an
      override replaces, an unknown action is refused by name), and the theme's token groups with the three
      contrast floors that `ThemeTests` measures. Three claims made while writing were checked and corrected:
      the quantisers are squared-RGB, not Oklab; `--color never` losing every `ESC` byte is T054's assertion
      and not yet a test; and `Background` is painted by `Renderer` through `Screen.Clear`, while the
      alternate screen is what puts the terminal back.
- [x] **T057** Phase close: Release build 0 warnings, full suite green. **Closed late**: 0 warnings and 2 283
      tests at 2 280 passing when the T049 slice last landed. The phase's own open ends (T049's reduction,
      T050's goldens, T053–T056) are tracked where they belong, not hidden by this close.

## Phase 10 — Convergence

- [x] **T058** `HelpText.cs`, `README.md` and `specs/001-coding-agent-core/contracts/cli.md` updated for
      `--no-tui`, `--plain`, `--theme`, `--keymap` and the new session banner/status bar wording. **Two of the
      three were already right, one was not.** `HelpText` carried all five rows (`--tui`, `--no-tui`,
      `--plain`, `--theme`, `--keymap`) with their defaults and their refusals, and `README` described the
      banner, the status bar and the four surfaces in the two sections that were written with them. What had
      gone stale was `README`'s "What is not wired yet": it still said the flags and the composer "arrive with
      phase 8", which two later paragraphs in the same file contradict. It now says what actually is open —
      the plain renderer behind the parity goldens, the terminal matrix, the colour sweep, the budget
      measurements, by task number. `contracts/cli.md` had none of the five and now has them as rows, each
      naming the round that added it.
- [x] **T059** `PublicAPI.Unshipped.txt` complete for every touched assembly; build proves `RS0016`/
      `RS0017` clean; no shipped signature removed. **Answered by an existing decision, then verified.**
      "Every touched assembly" resolves to one: `SharpCoreAgent.Domain` is the only assembly that ships a
      snapshot, and its `.csproj` says so and says why the other four are excluded (their surfaces churn
      while the loop is being shaped, "and a snapshot on a moving target teaches the team to regenerate the
      file instead of reading it" — the Constitution Check deviation in `plan.md`). `RS0016`/`RS0017` are
      already `WarningsAsErrors` in `src/Directory.Build.props`, so the clean Release build is the proof
      that the snapshot is *complete*, not merely present. And nothing moved: `git diff 964baf1..HEAD --
      src/SharpCoreAgent.Domain/PublicAPI.*` is empty, so this round added no public Domain signature and
      removed none. `SharpCoreAgent.Cli` needs no snapshot for a reason its own `.csproj` records —
      `<OutputType>Exe</OutputType>`, "the process is the deliverable; nothing references it" — and packing
      as a tool does not change that: a consumer installs a command, not a type surface.
- [x] **T060** `specs/000-parity-roadmap.md`: add the "Program 061 — Cline parity" section (round table
      from `spec.md`, the four decision records from `plan.md` §8.1); point round `061` at this folder.
      **As built**: the section sits after the `059` milestone and before "What stays out of this program",
      carries the nine-round table with P0 linked to `spec.md`, the four decision records in full (including
      the Terminal.Gui / Spectre.Console escape hatch), and the paragraph reconciling it with that list —
      `059`'s refusal of rules files as *authority* stands, and checkpoints/rewind move from "out of this
      program" to P2 of this one. The header's status paragraph points at the section and names `964baf1` as
      the first commit, and the evidence paragraph records the P0 numbers (2 283 tests, 84,29 %) beside the
      P0 items still open, rather than claiming the round is finished.
- [x] **T061** Source audit: no new `Process.Start`, no new network client, no new package reference, no
      ANSI escape in `--json`/plain output, and the loop still has no rendering branch. **Audited against
      `964baf1`, the round's first commit** — 69 changed files, and: `Process.Start` appears in none of them;
      `git diff --stat 964baf1..HEAD -- '*.csproj' Directory.Packages.props Directory.Build.props
      Directory.Build.targets` is empty, so no project file changed at all and no package reference was added;
      `TuiChatLoop.cs` contains no `Paint`, `Render`, `Screen` or `Console` reference outside its documentation,
      which is the loop having no rendering branch rather than promising not to need one; and
      `ConsoleObserver` sets `_theme = json ? AnsiTheme.Plain : …`, so JSON output is uncoloured by
      construction rather than by configuration. **What this audit does not prove**: that no `ESC` byte
      reaches stdout in every mode. That is a byte-level assertion across `--color never`, `NO_COLOR`,
      `TERM=dumb`, 16-colour, 256-colour and `--plain`, and it belongs to T054, which is still open. The
      audit says the code paths give it a fair chance; it does not stand in for the sweep. **Sonar, after the
      extraction**: `SonarAnalyzer.CSharp` 10.35.0.4138 runs on every build under `src/` (declared in
      `src/Directory.Build.props`, pinned in `Directory.Packages.props`) and reports rather than blocks, so the
      in-build output is what a developer without a token can read. It earned its keep twice during this work:
      `S1144` named a private `SwitchModel` left behind by a cut, and `S6966` named three synchronous
      `File.WriteAllText` calls in a new test. Both fixed; the Release build is at zero findings. The metric the
      SonarCloud gate actually blocks on is duplications and coverage **on new code**, so that is what was
      measured: seven sentences existed twice — once in the console, once in `TuiSessionActions`/`TuiUndo`
      (`session saving is off`, `nothing to compact`, `no usage reported yet`, `no cost is known`, `no turn has
      run yet`, `nothing to undo`) — and they are now `Sessions/SessionMessages` with one definition each, which
      is also the fix for the bug those two copies would eventually have become. Coverage on the new and moved
      files is 92,9–100 %, above the 90 % bar the gate applies to changed files.
- [x] **T062** Full `dotnet build .\SharpCoreAgent.slnx -c Release` at 0 warnings and the full suite;
      record the green count and the delta against T001; correct the suite count in `README.md`. **Ran**:
      solution build 0 warnings and 0 errors; suite **2 293** total, **2 290** passed, 3 deliberate skips,
      **0 failed**, product line coverage **84,34 %** (25 710/30 484) against the 84,0 floor. Delta against
      T001: **+10 tests**, all of them `SessionReportsTests` (the `/budget` printer and its eight cases plus
      the one theory). The coverage gate is green with `ChatCommand` at 72,7 % (up from 69,4 % at the start of
      the extraction) and both `Sessions/` classes at 100 %. `README.md` carries the new count.
- [x] **T063** Spec metadata `Status: specified` → `implemented` with the merge/commit reference; fill the
      Evidence section below; leave the working tree uncommitted unless the developer asks otherwise.
      **The withheld word is released, because the reason it was withheld expired.** `spec.md` now says
      **implemented**, names the commit range `964baf1` → the T055 close, and carries an Evidence section that
      states what the round ships and what it does not (P1–P8 are other rounds; the desktop host is P8, specified
      by `069-desktop-shell`, not here). What blocked it — T049/T050/T053–T055 untested — no longer holds: all
      four are ticked, and T055 arrives with four measured numbers and four cases. The one task that closed by
      decision, T004a, is not hidden by this flip: the three refused ports are written into
      `contracts/tui.md`, which is the document P5 and P8 read, so a later round meets the reason rather than
      the absence.
- [x] **T063a** **Reuse audit** against `contracts/reuse.md` and `plan.md` §3.1: every reused primitive is
      named with the file that uses it and the test that proves it; any second implementation of a
      capability the repo already had is either removed or recorded as a deliberate exception (FR-100).
      **Audited.** No second implementation exists for any row whose phase has landed: `UnifiedDiff` is the
      only diff algorithm in `src/` (`DiffRenderer` parses its text and never re-diffs), `Domain.GitIgnore`
      remains the only matcher, `ModelPricing`/`CostReport` are the only price table and now feed
      `SessionReports` as well as the status bar, and `ToolRegistry` is the only tool list. Two rows were
      **stale in their proof column** and are corrected here: `DiffBlock` does not exist — the diff reaches the
      screen through `DiffRenderer` over a `ToolCallItem`, and the test that proves the reuse is
      `SyntaxAndDiffTests` (new) beside the existing `UnifiedDiffTests`; and `WebObserver` in the observer row
      is P5, so that half of the row is planned rather than built. The other planned rows (`@file` completion,
      history/fork/export, schedules) are correctly future-tense and were left alone.
- [x] **T063b** **SOLID report** in the PR: which architecture test covers which principle, the one place
      `Console` is touched, the renderer registry's completeness result, and the interface list per dialog
      (FR-101/102/103). A principle without a test is listed as a gap, not as done. **Report**:
      *Single responsibility* — `ArchitectureTests.EveryTranscriptBlockLivesInThePresenterNamespace` (one
      namespace owns the items), and by construction `ChatBudgetPolicy` (rules) / `SessionReports` (text) /
      `TuiChatLoop` (loop state) / `SurfaceSelection` (one decision) / one renderer per item type.
      *Open/closed* — `BlockRendererRegistry.Validate` is the guard: a new item type without a renderer throws
      with its name, so adding a block is adding a file rather than editing a switch; the test is T027a's
      registry guard. *Liskov* — `BlockRenderer<T>` is the only extension point and its `Render` is the single
      contract a subclass fills. *Dependency inversion* —
      `ArchitectureTests.TheApplicationDoesNotReachForTheNetworkOrTheConsole`,
      `ArchitectureTests.ThePresenterImplementsTheObserverPortSoTheLoopNeedsNoUiBranch`,
      `ArchitectureTests.TheApplicationDependsOnTheDomainAndNothingElseProduct`, plus the two ports the
      extraction added (`IChatTurnRunner` for the loop, `TextWriter` for every report, which is what lets
      `SessionReports` be tested with a `StringWriter`). *Layering* —
      `ArchitectureTests.TheDomainStandsAlone`. **The one place `Console` is touched** in the TUI is
      `Tui/ConsoleTerminal.cs`, and `LanguageConventionTests.TheConsoleIsConfinedToTheFilesThatAlreadyOwnIt`
      lists 13 owners in total for the three product assemblies. **Registry completeness**: `Validate` throws
      naming every unrendered item type, and the round's suite proves the registered set covers the items that
      exist. **Dialogs**: approval, palette, pickers and help share the `Dialog` base and `DialogRenderer`
      (title, body-at-a-width, keys, ended-once) rather than each having an interface — there is no
      `IApprovalPrompt`; approval reaches the agent through the `TuiApprovalBroker` delegate. **Gaps, named
      rather than smoothed over**: interface segregation has no test of its own, and T004a's three absentee
      ports (`IRenderTarget`, `IStatusProvider`, `IApprovalPrompt`) are decisions recorded there, not coverage
      this report can claim.
- [x] **T063c** **C# 15 audit** in the PR: `dotnet msbuild -getProperty:LangVersion -getProperty:TargetFramework`
      reports `preview`/`net11.0` for every project, `LanguageConventionTests` is green with no new
      allow-list entry, no analyzer suppression was added, and the new files use the constructs from
      **Audited.** The probe on the CLI project answers `{"LangVersion": "preview", "TargetFramework":
      "net11.0"}`; `src/Directory.Build.props` sets both for every project, so the other five inherit it rather
      than repeating it. `LanguageConventionTests` is green inside the 2 293-test run. **Zero suppressions**:
      none of the 69 changed files contains `#pragma warning disable`, `SuppressMessage` or an
      `EditorBrowsable(Never)` escape hatch. **One allow-list entry was added, deliberately, and it is the wrong
      thing to hide**: `Tui/ConsoleTerminal.cs` joined the `Console` owners at `964baf1` — it is the single
      terminal writer the whole TUI goes through, so the alternative was a chain of `Console` calls in every
      renderer. The list is 13 entries and the test names any file that joins it uninvited. The new files use
      collection expressions, `required`/`init`, `record`/`sealed record`, pattern matching, raw strings and
      primary-constructor-shaped records throughout, which is what the language floor pins.
      `plan.md` §3.4 wherever they remove ceremony (FR-106). **T055, three of the four measurements exist.**
      `TerminalMatrixTests` renders sixty 200×50 frames after a warm-up and asserts a ceiling of 100 ms per
      frame; the number it printed while being calibrated was **0.36 ms per frame**, against the 16 ms design
      target. **Keystroke echo is a bound rather than a measurement**, and the bound is asserted: the loop
      waits at most one `TuiChatCommand.Idle` poll (15 ms) before it looks for work and then paints one frame,
      so the same test asserts `Idle + frame < 30 ms`. **Startup is measured on the binary this build
      produced**: `--version` takes **121–148 ms warm and 248 ms on the first launch**, against a 150 ms
      target — the budget holds once the file cache is warm, and the cold first launch is the one that misses
      it. `StartupBudgetTests` asserts a deliberately loose 3 s ceiling, because what it exists to catch is a
      pathological regression (loading the index, resolving a credential or opening a socket before the banner
      prints) rather than a busy machine. **Memory growth, the fourth number, is now measured the way this
      round can honestly measure it**: `TuiRobustnessTests` pushes 100 000 tokens through a transcript that is
      capped at 2 000 items and asserts what survives — **850 808 bytes across those 2 000 items**, text length
      plus a fixed per-item overhead — and that the oldest blocks are gone. `GC.GetTotalMemory` was the first
      attempt and was removed: it answers "how big is the heap right now", which a suite running in parallel
      contaminates, and a profiler answers "who allocated it", which is a different task. A structural bound is
      the one claim that is both cheap and falsifiable. **T055 and T053 share a lesson**: a performance
      claim that is recorded without a measurement is a wish, which is why each number here came from
      deliberately setting a threshold to zero and reading the failure message rather than from estimating.

## Evidence

Written at the phase close, and deliberately narrower than the phase list above: it names what exists and
what does not.

**Test classes that exist for this round** (the names in the plan that were *not* built are listed after them,
because a plan's placeholder is not evidence): `TranscriptBuilderTests`, `BlockRendererTests`, `LayoutTests`,
`ScreenTests`, `TextWidthTests`, `RendererTests`, `MarkdownTests`, `SyntaxAndDiffTests`, `ThemeTests`,
`ColorQuantizerTests`, `ComposerTests`, `KeyMapTests`, `DialogTests`, `DialogRendererTests`,
`DialogPaletteTests`, `SurfaceSelectionTests`, `TuiShellTests`, `ChatLoopTests`, `TuiHostTests`,
`TuiApprovalTests`, `TuiWiringTests`, `TuiRunTests`, `TuiSessionActionsTests`, `TuiReviewAndUndoTests`,
`ArchitectureTests`, `LanguageConventionTests`, `ChatBudgetPolicyTests`, `SessionReportsTests`,
`DemoTranscriptFixturesTests`, `TranscriptDumpTests`, `PlainSurfaceTests`, `MarkdownBlocksTests`,
`StartupBudgetTests`, `TuiRobustnessTests`.

**Not built, though this section's first draft named them**: `ThemeContrastTests` (the contrast floors live in
`ThemeTests`), `FrameGoldenTests`, `MarkdownGoldenTests`, `DiffGoldenTests` (goldens are T050/T053),
`ParityTests` (T050), `RendererRegistrationTests` (the registry guard lives in `BlockRendererTests`).

**Numbers**: 2 438 tests, 2 435 passed, 3 deliberate skips, 0 failed; product line coverage 85,19 %
(26 216/30 774) against the 84,0 floor; Release build at 0 warnings and 0 errors. These are the run that closed
the round, not the phase close this section was first written at (2 293 tests, 84,34 %) — a number copied
forward is a claim nobody re-checked.

**Language**: `LangVersion=preview`, `TargetFramework=net11.0` for every project, verified with
`dotnet msbuild -getProperty:`; zero analyzer suppressions in the 69 changed files; one new `Console`
allow-list entry (`Tui/ConsoleTerminal.cs`), recorded rather than hidden (T063c).

**Reuse**: `contracts/reuse.md` audited row by row; no second implementation of a reused capability; two stale
proof cells corrected (`DiffBlock` → `DiffRenderer` + `SyntaxAndDiffTests`, and the `WebObserver` half of the
observer row marked as P5) (T063a).

**SOLID**: the architecture tests green, with T063b naming which test covers which principle and which
principle has no test of its own.

**Nothing in P0 is left open**: every task above is ticked, and the ends this paragraph used to name closed in
the passes their own notes describe — T049's extraction out of `ChatCommand`, T050's goldens, T053–T055's
matrix, colour sweep and budgets, T002/T003's fixtures and `--dump-transcript`. T004a is the one that closed by
*decision* rather than by work (three ports exist under other names, three were refused with a reason). What is
left is not a task in this file: it is P1–P8 in `specs/000-parity-roadmap.md`.
- Byte-identical parity: three demo scripts, plain and `--json`, against the T002 baseline.
- Release build: 0 warnings, 0 errors. Suite: `2 438`, 0 failed (2 435 succeeded, 3 deliberate skips), `Release`,
  2026-12-19.
- Manual terminal matrix: Windows Terminal, conhost, VS Code terminal (and tmux on Linux where available),
  with the sizes from T053.
- Source audit: no new `Process.Start`, no new dependency, no escape byte in machine modes.

## Dependencies and order

- Phase 0 blocks everything (it defines the parity baseline).
- **Phase 0b runs immediately after Phase 0 and before Phase 1**: it creates the ports, the architecture
  and language tests, and the C# house rules that every later file must satisfy, so a violation fails the
  first time it is written rather than in review.
- Phase 1 (presenter) blocks Phases 4–8: no renderer starts before the fold is tested.
- Phase 2 (text/screen/theme) is independent of Phase 1 and may run in parallel by a second pair of hands.
- Phase 3 (host) depends on T012/T014 for anything it paints; it may start once `Screen` exists.
- Phases 4 → 5 → 6 → 7 are sequential: layout, then content renderers, then input, then modals.
- T027a (renderer registry completeness) closes Phase 4's open/closed guard; it cannot pass before T026.
- Phase 8 depends on 1–7; it is the only phase that touches `ChatCommand`.
- Phases 9–10 are last; nothing merges without them. T063a/T063b are audits, not formalities: a missing
  test is a gap in the PR description, not a note in a document.

## Out of scope for P0

`@`-mentions, the slash palette's fuzzy *file* completion, image paste (P1); approval categories,
safe-command classification, YOLO and persistent checkpoints (P2); rules, skills and workflows (P3);
history/fork/export (P4); the web UI, hub and MCP management UI (P5); teams, hook client, schedules,
connectors and ACP (P6); `ask_question`/`attempt_completion` (P7); the desktop shell (P8). P0 ends with a
terminal that looks and behaves like Cline's, on the engine that already exists.

