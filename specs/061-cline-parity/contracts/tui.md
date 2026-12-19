# Contract — the terminal interface

The layout, the regions and what each one does when the window is too small. This is what a later surface
(the P5 web UI, the P8 shell) reads instead of re-deriving the rules from `Tui/`.

**Implementation**: `src/SharpCoreAgent.Cli/Tui/TuiLayout.cs` (regions), `Renderer.cs` (painting),
`SurfaceSelection.cs` (which surface runs at all).

## The five regions

`TuiLayout.Compute(width, height, composerRows)` returns five rectangles, top to bottom:

| Region | Height | Contains |
|---|---|---|
| `Header` | 1 row, when `height >= 2` | model, mode, approval, budget, workspace |
| `Transcript` | everything that is left | the scrollable conversation, oldest at the top |
| `Composer` | `composerRows` clamped to `1…min(7, height)` | the input line, the prompt glyph and the mode indicator |
| `Status` | 2 rows when `height >= 12`, 1 row when `height >= 4`, else 0 | context/token/cost bar and the file count |
| `Hints` | 1 row, when `height >= 8` | the key hints for the current state |

The transcript always takes what the fixed regions leave. No region is ever given a negative height, and
`Rect.IsEmpty` is the way a caller asks "is this one there" — an absent region is `Rect.Empty`, never `null`.

## Degradation, in the order it happens

One rule governs all of it: **the composer is never dropped**, because a screen you cannot type into is not a
chat. As the window shrinks:

1. Below 8 rows the hints row goes.
2. Below 4 rows the status row goes.
3. Below 2 rows the header goes.
4. If the composer alone would exceed the window, everything but the composer is dropped and the composer gets
   the whole screen (`width × height` at `0,0`).

A zero or negative `width`/`height` yields five empty rectangles rather than an exception: a resize storm can
deliver a 0×0 window, and a renderer must survive it rather than crash the session.

## Surfaces, and when the terminal is not one

`SurfaceSelection.Choose(options, isInputRedirected, isOutputRedirected, term)` answers which of four surfaces
runs, in this order:

| Order | Condition | Surface |
|---|---|---|
| 1 | `--json` | `Json` — NDJSON, one object per event, never a screen |
| 2 | `--plain` | `Plain` — one linear line per event, no cursor movement |
| 3 | `--no-tui`, or `--tui` absent | `Console` — the line-oriented loop that already existed |
| 4 | stdout or stdin redirected, or `TERM=dumb` | `Console` — asking for a screen is not enough; it needs a terminal on both ends |
| 5 | otherwise | `Tui` |

`--no-tui` is a veto: a later `--tui` on the same command line cannot undo it. Json and plain outrank the
screen, so a script that passes both gets the machine answer.

## Invariants a new surface must keep

- **No `Console` in a renderer.** Renderers emit `StyledLine`s; `Screen` composes them; `ConsoleTerminal`
  is the only type that writes to a console, and `LanguageConventionTests` enforces the allow-list.
- **No escape byte in a machine mode.** `--json` and `--plain` are asserted to contain no `ESC`.
- **Every state carries a word, not only a colour.** A glyph or a word distinguishes plan from act, running
  from paused, and approved from denied, so a 16-colour or `NO_COLOR` terminal loses nothing but hue.
- **The transcript is the session.** A surface redraws items folded by `TranscriptBuilder`; it never owns a
  second copy of the conversation, which is what keeps the TUI, the console and the web surface saying the
  same thing.

## The ports a surface implements

A surface does not re-implement the session; it implements these, and the loop knows nothing else.

| Port | Declared in | Implementations today | What it may not do |
|---|---|---|---|
| `IBlockRenderer` (+ `BlockRenderer<T>`) | `Tui/BlockRendering.cs` | one per `TranscriptItem` type, held by `BlockRendererRegistry` | touch `Console`, or emit an escape byte |
| `ISyntaxHighlighter` | `Tui/SyntaxHighlighter.cs` | `RegexSyntaxHighlighter`, `RoslynSyntaxHighlighter` | load a project or compile — it is handed fragments |
| `ICompleter` | `Tui/Composer.cs` | the mention/slash sources and the key-map source | own state the loop also owns |
| `ITerminal` | `Tui/ITerminal.cs` | `ConsoleTerminal`, `ScriptedTerminal` (tests) | be reached from a renderer except through `Screen` |

The registry is the guard, not the convention: `BlockRendererRegistry.Validate()` reports an item type with
zero or two renderers, so a new `TranscriptItem` without a renderer fails in `BlockRendererTests` rather than
in a review.

Three ports `tasks.md` T004a named were deliberately **not** created, and the reason is worth carrying into P5
and P8:

- `IRenderTarget` — renderers emit `StyledLine`s and `Screen` composes them. A target interface would have had
  exactly one implementation and no second consumer, which is the shape this round refuses elsewhere too.
- `IStatusProvider` — the status bar reads `SessionStatus` directly; a provider would be a pass-through with a
  test around it.
- `IApprovalPrompt` — `TuiApprovalBroker` is a delegate the loop attaches and detaches around a run. That is
  narrower than a prompt interface and testable without a dialog, which is what the approval cases actually
  exercise.

Each is a refusal with a reason, not a gap. What would create the need is a second consumer — a web surface
that wants the same `StyledLine`s, or a desktop host that wants its own status widget — and the round that has
one adds the port with a test, not with a placeholder.
