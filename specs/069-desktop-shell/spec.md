# Feature Specification: Desktop shell

**Feature**: `069-desktop-shell`
**Status**: phase A implemented 2026-12-19; phases B and C specified, not built

## What ships (phase A)

- `desktop/SharpCoreAgent.Desktop` — a WPF window that shows the agent's own chat page. It starts
  `sharpcoreagent serve --json --port 0` in the workspace it was given, reads the one JSON line that names the
  loopback URL, and navigates a WebView2 to it.
- `desktop/SharpCoreAgent.Desktop.slnx` — the host's own solution. It is deliberately **not**
  `SharpCoreAgent.slnx`: nothing under `src/` references this project, so the `sharpcoreagent` package keeps
  its dependency set and the layering rule stays checkable (P8, decision A10 in `061-cline-parity/spec.md`).
- `Microsoft.Web.WebView2` is pinned in `Directory.Packages.props`, the repository's one place for versions,
  and is referenced by this project alone.
- One window, one workspace, one child. Closing the window stops the child and everything it started.

## Requirements

- **FR-001**: `sharpcoreagent-desktop [workspace] [--agent <path>] [--workspace <path>]` opens one window for
  one directory. With no workspace, the current directory is used. Two workspaces, an unknown `--option`, a
  missing directory or a missing executable is refused **in the window it opens** — the status line names the
  argument — and the process exits 2 when that window is closed. No modal box: a refusal has to be readable by
  the developer who typed it and by anything checking the exit code.
- **FR-002**: The host runs the agent as a child process rather than linking it. The contract between them is
  `serve --json`'s single stdout line; there is no second copy of the loop, the tools or the approvals in the
  host, and no reference from the host into `src/`.
- **FR-003**: The child is started **because the developer opened the window**, and only then. No autostart
  entry, no background service, no scheduled task, nothing that starts the agent while nobody is looking.
- **FR-004**: Closing the window stops the child's **process tree** (5 s grace, then kill), so a `serve` that
  started an MCP server does not outlive the window. A child that exits on its own leaves the window open with
  a status line saying so, because the transcript on screen is still worth reading.
- **FR-005**: A failure to start — no binary, a `serve` that exits before it prints a URL, a missing WebView2
  runtime — is a message with the child's own last words (bounded to 40 lines), never a silent empty window.
- **FR-006**: The window shows the workspace and the URL it is displaying, so the page can be opened in a
  browser beside it when that is what the developer wants.
- **FR-007**: No new package reaches the tool. `dotnet build SharpCoreAgent.slnx` builds exactly what it built
  before this round, and the main suite's count and coverage are unchanged by it.

## Phases

- **A (this round, done)**: one window hosting `serve`. It is the whole Cline-like surface that already
  existed — composer, streaming transcript, approvals, `/` commands — with a frame instead of a browser tab.
- **B (not built)**: tray icon, OS notifications when a turn finishes while the window is hidden, "open last
  workspace" at launch, and a second window per workspace.
- **C (not built)**: the host reads the hub and the SPA from P5 (`066-web-surface`) instead of a per-window
  `serve`, which is what makes several sessions and a task list possible at all. Until P5 exists there is
  nothing for C to host, which is why A wraps `serve` rather than waiting.

## Decision: a webview in the shell, and nowhere else

`000-parity-roadmap.md`'s first decision record refuses "a webview engine" for this program's look and feel: the
terminal renders on ANSI and the BCL, in-repo, and that does not change. That record is about the **terminal
surface**, and P8's row has always described a desktop host that hosts the same page `060-agent-web-ui` already
serves. Phase A therefore hosts the page that exists instead of growing a second renderer — and what must not
leak is anything else: `src/` gains no webview, no package and no reference to this project, which is what
FR-007 makes checkable and what keeps the constitution's "no new dependency for P0–P7" true.

## Non-goals

- A replacement for the terminal (A1: the terminal stays priority 1) or for the browser page (`060-agent-web-ui`).
- Bundling the WebView2 **runtime**: it ships with Windows 11 and with the Edge updates elsewhere; a missing
  runtime is a message, not a 150 MB download in a tool package.
- Installing, updating or signing an installer. Phase A is a project you build next to the tool.

## Evidence

- `dotnet build desktop/SharpCoreAgent.Desktop.slnx -c Release`: **0 warnings, 0 errors**.
- `dotnet build SharpCoreAgent.slnx -c Release` is unchanged by the round: **0 warnings**, and the suite still
  reports **2 438 total, 2 435 passed, 3 deliberate skips, 0 failed** — the host adds no test-visible code to
  the tool, which is the point of FR-007.
- Verified by running it on 2026-12-19 (Windows 11, WebView2 runtime 159.0.4402.55), read back through UI
  Automation rather than by eye: the window title is `sharpcoreagent - SharpAgent`, the status line reads
  `<workspace>   -   http://127.0.0.1:<port>/`, and the window contains the page's own header
  (`deepseek:deepseek-flash`, `ask · 0 tokens`), its composer and its Send button. One turn typed into that
  composer and sent through the window answered `window`, with `completed · 1 iteration(s)`. Closing the
  window ended both the host and the `serve` child.
- The host has no test project of its own. Its logic is argument reading, a child's lifecycle and one
  navigation; the first is covered by the five refusals above, which is why they are refused in the window
  rather than in a box nothing can read back. A test project that copied WPF into the suite would prove less
  than running the window does, and this round says so rather than implying coverage it has not got.
- The five refusals, each read back from the window and each exiting 2 on close: `unknown option '--nope'`;
  `one workspace per window: 'D:\repos\MPCoreDeveloper\SharpAgent' and 'C:\tmp' were both given.`;
  `there is no directory 'C:\no such dir'.`; `there is no executable 'C:\nope\agent.exe'.`;
  `--agent needs a path.`
