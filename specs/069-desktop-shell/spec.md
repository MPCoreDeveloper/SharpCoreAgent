# Feature Specification: Desktop shell

**Feature**: `069-desktop-shell`
**Status**: phases A and B implemented 2026-12-19; phase C specified, not built

## What ships (phase A)

- `desktop/SharpCoreAgent.Desktop` — a **cross-platform** window for one workspace, drawn in C# with Avalonia:
  the transcript, the approval question as a card in it, a composer and a status line. It targets `net11.0`, not
  `net11.0-windows`, and it hosts no webview, so the same binary runs on Windows, macOS and Linux with no page
  to keep in step and no JavaScript in the product.
- `desktop/SharpCoreAgent.Desktop.slnx` and `desktop/Directory.Packages.props` — the host's own solution and its
  own package universe. Neither is reachable from `SharpCoreAgent.slnx`, so the `sharpcoreagent` tool keeps its
  dependency set and the layering rule stays checkable (P8, decision A10).
- The host starts `sharpcoreagent serve --json --port 0` in the workspace it was given, reads the one JSON line
  that names the loopback URL, and drives that session over the four endpoints `serve` already publishes:
  `GET /api/state`, `GET /api/events` (server-sent events), `POST /api/turn`, `POST /api/approval`. Closing the
  window stops the child's process tree.

## Requirements

- **FR-001**: `sharpcoreagent-desktop [workspace] [--agent <path>] [--workspace <path>]` opens one window for one
  directory. With no workspace the current directory is used. Two workspaces, an unknown `--option`, a missing
  directory or a missing executable is refused **in the window it opens** — the status line names the argument —
  and the process exits 2 when that window is closed. No modal box: a refusal has to be readable by the developer
  who typed it and by anything checking the exit code.
- **FR-002**: The host runs the agent as a child process rather than linking it. The contract between them is
  `serve`'s published API; there is no second copy of the loop, the tools or the approvals in the host, and no
  reference from the host into `src/`. A terminal, a browser tab and this window can drive the same session.
- **FR-003**: The child is started **because the developer opened the window**, and only then. No autostart
  entry, no background service, no scheduled task, nothing that starts the agent while nobody is looking.
- **FR-004**: Closing the window stops the child's **process tree** (5 s grace, then kill), so a `serve` that
  started an MCP server does not outlive the window. A child that exits on its own leaves the window open with a
  status line saying so, because the transcript on screen is still worth reading.
- **FR-005**: A failure is shown where it happens and never swallowed: a `serve` that exits before it prints a
  URL shows the child's own last words (bounded to 40 lines); a WebView-free window still has to survive a
  **frame it cannot draw**, so an unparsable or unexpected event is written into the transcript with its JSON
  and the stream continues — a render failure must not end the session silently.
- **FR-006**: The header shows the workspace, the URL the session is on, the model, the plan/act mode, the
  approval mode and the spend against the ceiling. The URL is what lets a developer open the same session in a
  browser beside the window.
- **FR-007**: No package reaches the tool. `dotnet build SharpCoreAgent.slnx` builds exactly what it built before
  this round, and the main suite's count and coverage are unchanged by it.
- **FR-008**: No webview, no JavaScript, no browser runtime: the window renders the transcript itself, so the
  "platform independent" claim is about this binary rather than about a browser that happens to be installed.
- **FR-009**: A first start on a workspace whose index is stale takes a minute, and `serve` prints nothing while
  it works. The window therefore counts the seconds it has been waiting and says why, rather than showing an
  empty page next to a spinner that never explains itself.


## Phases

- **A (this round, done)**: one window per workspace, native transcript, approvals, composer, status line, and the
  whole chat surface that already existed — streaming, tool calls, `/` commands — with a frame instead of a tab.
- **B (landed)**: "open last workspace" at launch (a list in the per-user data folder, `WorkspaceStore`, eleven
  cases); the plan/act and approval-mode switches in the header, cycling through `POST /api/settings` and
  re-reading `GET /api/state`; a tray icon with **New window**, **Show window** and **Quit**, whose tooltip carries
  the last report; an attention request when a turn finishes while the window is minimised or inactive (title
  `· done`, Windows taskbar flash, tray tooltip); and **a second window per workspace** — the header's `+` opens
  one on the next remembered workspace that is not open already, each window with its own child, and
  `ShutdownMode.OnLastWindowClose` so closing one workspace does not end the others.
- **Not built, and named rather than implied**: a folder picker (a native dialog that no window can drive, and the
  remembered list covers the daily case) and OS-native toasts (a toast needs an AUMID and a registration that a
  portable folder does not have).
- **C (not built)**: one host process with several sessions, reading P5's hub (`066-web-surface`) instead of one
  child per window. C cannot start before that hub exists, which is why A wraps `serve` rather than waiting: the
  alternative was no window until P5 lands.

## Decision: no webview, and therefore two package universes

The roadmap's first decision record refuses "a webview engine" for this program's look and feel, and the first
attempt at this phase broke that rule: a WPF window hosting `serve`'s page in WebView2. It worked, and it was
Windows-only, which is exactly the thing a `dotnet tool` cannot be. Phase A therefore draws the transcript in C#
with Avalonia: no page, no JavaScript, and one binary for three platforms.

That choice has a consequence worth writing down, because it is not obvious and it cost an afternoon: **the host
cannot share the tool's package graph.** The repository pins SkiaSharp's native binaries at 4.148.0 for PDF
rendering and OCR, while Avalonia 11.3's Skia backend is built against 2.88.9 and needs the matching native
library — a 4.x `libSkiaSharp` has no `sk_fontmgr_ref_default`, and the window died on its first frame with
`EntryPointNotFoundException`. `desktop/Directory.Packages.props` exists for that reason: MSBuild stops walking
upward at the first `Directory.Packages.props` it finds, so the shell gets its own versions and the tool keeps
its own. That is also what A10 means in practice - "the shell's dependencies never reach the tool" stopped being
a promise and became a file.

## Open question: an approval that was answered but wrote nothing

Seen once on 2026-12-20, not reproduced since, recorded with its exact shape because the next person to see it should not
start from the beginning. In one window, a `write_file` turn showed a card, the card was answered `decision: approved`,
the turn finished with `done: completed - 2 iteration(s), … 1 file(s)`, and the file did not exist afterwards — in the
workspace or anywhere under it. In the same window an earlier approval resolved with no click the harness could account
for. The same prompt in other windows did write the file.

What is now ruled out by tests rather than by re-reading code: the four button words are the four the agent parses
(`ApprovalChoicesTests`), each word becomes its own outcome and its own `decision` word on the wire
(`WebApproverTests.TheResolvedFrameCarriesTheWordTheWindowPrints`), and `approve` is what the button labelled
`Run once` sends. So the shell's half of the contract is pinned. What is not observable yet is the other half: the loop
records that it asked and what it was told only as frames, so a turn where the write did not happen leaves nothing behind
to compare the card against. The honest next step is for the agent to say in the transcript which approval it resolved
and how — not for the shell to guess.

## Non-goals

- A replacement for the terminal (A1: the terminal stays priority 1) or for the browser page (`060-agent-web-ui`).
- Shipping an installer, an auto-updater or a code signature. Phase A is a project you build next to the tool.
- A native macOS/Linux build in CI: the code targets `net11.0` with no Windows-only API, and that is the claim
  this round can verify on a Windows machine. A Linux run is the next honest step, not a checkbox here.

## Evidence

- `dotnet build desktop/SharpCoreAgent.Desktop.slnx -c Release`: **0 warnings, 0 errors**.
- `dotnet test desktop/SharpCoreAgent.Desktop.Tests -c Release`: **44 total, 44 passed, 0 failed** — the frame
  mapping, the change counter, the workspace list, the failure log and the four approval words, none of which needs a
  display.
- `dotnet build SharpCoreAgent.slnx -c Release`: **0 warnings, 0 errors**, and the suite reports
  **2 458 total, 2 455 passed, 3 deliberate skips, 0 failed** — the previous 2 454 plus the four cases that pin what
  each approval word becomes on the wire, which is what makes FR-007 checkable.
- Verified by running it on 2026-12-19 and reading the window back through UI Automation rather than by eye. The
  window title is `sharpcoreagent - <folder>`; the header reads
  `http://127.0.0.1:<port>/ · deepseek:deepseek-flash · act · ask · 8.231 / 10.000.000 tokens`; a prompt typed into
  the window's own composer produced `> Reply with exactly one word: cross`, the thinking block, the answer
  `cross`, and `done: completed - 1 iteration(s), 8,214 in / 17 out, 0 file(s), 0 command(s)`; a prompt that used
  a tool produced `* list_directory {"path":"."}` with `ok - f README.md` under it. Closing the window ended both
  the host and the `serve` child.
- The five refusals, each read back from the window and each exiting 2 on close: `unknown option '--nope'`;
  `one workspace per window: '<a>' and '<b>' were both given.`; `there is no directory '<path>'.`;
  `there is no executable '<path>'.`; `--agent needs a path.`
- The window was then reshaped to Cline's layout and each piece read back the same way: the header is
  `← → title ⋯` (the arrows walk the stored tasks, the menu holds New window, Reload tasks and Close window); the
  line above the composer holds `plan|act`, the approval mode and the model on the left and `+N −N · files ·
  tokens` on the right; the approval question is a **card in the transcript** with its buttons, not a banner
  elsewhere, and answering it replaces the buttons with `decision: <word>` in the same card; a tool call is a
  bordered card whose header is a button that folds its output away; and the composer is a card with a disabled
  `+` and an `↑`.
- Two wire-name drifts were found by reading the window, both the same bug: `SessionSummary` and then
  `SessionDetail`/`SessionMessage` serialized PascalCase while the window read camelCase, so the rows were empty.
  Both records now pin `[property: JsonPropertyName(...)]` and a test asserts the keys, because the third
  occurrence of this must be caught by the pattern rather than by running the app.
- A failed close was made diagnosable rather than mysterious: the window logs an unhandled exception, an
  unobserved task exception and a dispatcher exception to `%TEMP%/sharpcoreagent-desktop.log`, and it logs the
  reason whenever it is closed, because a window that disappears with nothing on stderr and nothing in the event
  log is the one failure nobody can reproduce from a screenshot. `FailureLogTests` holds the four properties that
  make the file worth having (names the failure, appends rather than overwrites, a bare kind still writes, an
  unwritable path does not throw).
- Two defects came out of running it, and both are recorded because they are the reason the next phase starts
  here rather than from a blank page: the Skia native mismatch above, and `JsonElement.TryGetInt64` **throwing**
  on `"files":[]` — a `report` frame sends arrays — which ended the event stream silently until FR-005's render
  net turned it into a visible line. The fix is `ValueKind`-first, and the net stays.
- **The frame mapping has tests, and the tests earn their keep.** `desktop/SharpCoreAgent.Desktop.Tests` is a
  second project in the host's solution: **24 cases**, thirteen over `TranscriptFrames` and eleven over
  `WorkspaceStore`, run with `dotnet test desktop/SharpCoreAgent.Desktop.Tests` in about a second and requiring no
  display because nothing in them creates a window. The `report`-with-arrays case was proved to be a real guard
  rather than a decoration: putting `TryGetInt64` back made it fail with the exact
  `InvalidOperationException` that ended the live stream, and restoring the `ValueKind` switch made it pass.
- Phase B's pieces, read back through UI Automation: the host started with **no workspace argument** opened
  `D:\repos\MPCoreDeveloper\SharpAgent` from the store, and its header carried `mode: act` / `approval: ask`; one
  click on each produced `plan · allow` in the header and `mode: plan` / `approval: allow` on the buttons (the
  automation names follow the state on purpose — a harness that reads "act" while the header says "plan" lies).
  With the window **minimised**, a turn posted to the child's own URL left the title as
  `sharpcoreagent - SharpAgent · done`, and restoring the window cleared it.
- **Two windows, verified as a pair rather than by eye**: `+` opened `sharpcoreagent - sca-ws-two` beside
  `sharpcoreagent - SharpAgent`, the process had **two `serve` children**, closing the first window left the
  process and the *other* child alive, and closing the last window ended both the process and the remaining child.
  The store afterwards read `sca-ws-two` first and `SharpAgent` second, which is "most recent first" rather than
  "the last one written won".
- Two more defects came out of running it, both fixed and both recorded because they are the kind a test cannot
  reach: the tray's `avares://` authority is the **assembly name** (`sharpcoreagent-desktop`), not the root
  namespace — the wrong one threw `FileNotFoundException` from the constructor and the window never appeared; and
  the "nobody is looking" guard had to be `IsActive && WindowState == Normal`, because a minimised window stays the
  active window of its thread, which is precisely the case the attention request exists for. A third, found by the
  window rather than by a test: the per-user store is written by Windows PowerShell with a byte-order mark, which
  `Trim` does not remove, so the first workspace fell out of the list — `TrimStart('\uFEFF')` and a case for it.
- **What running it in a real workspace exposed about the tool**: this repository's index was `corrupt` (killed
  mid-write), and `serve` died at startup with `error: ',' is an invalid start of a value`. The window showed that
  sentence verbatim, which is exactly what FR-005 is for — and `index --rebuild` **cannot repair it**, because it
  parses the index before emptying it. Deleting `.sharpcoreagent/index` and running `index` rebuilt it in 43.8 s
  (`state fresh`). That is a defect in the tool's repair path, not in the shell, and it is recorded here because
  the shell is where it was found.
- **Not claimed**: no Linux or macOS run has happened yet. The host is `net11.0` with no Windows-only API outside a
  guarded `FlashWindowEx`, which is the strongest statement this machine can make.
