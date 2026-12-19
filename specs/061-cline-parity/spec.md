# Feature Specification: Cline parity — the look, the feel, the capabilities

**Feature**: `061-cline-parity`
**Status**: implemented 2026-12-19 - specified 2026-12-16, P0 landed in phases from `964baf1` through the T055 close (see `tasks.md` for the 78 tasks — all closed, one of them by decision — and the Evidence section at the end for what is verified and what this round deliberately leaves to P1–P8)
**Input**: `D:\cline-main` (the Cline monorepo, Apache-2.0), read on 2026-12-16, and the repository owner's
request: keep the look & feel and the capability set of today's Cline, but build it as modern C#
(`net11.0`, C# 15) in SharpCoreAgent, with DeepSeek as the default provider.

## Problem

Cline is stopping as a product. Its source is a TypeScript monorepo of four surfaces — a VS Code
webview, a React/OpenTUI terminal UI, a Tauri desktop app and a Node SDK — sharing one agent core.
SharpCoreAgent is already a capable terminal agent (29+ tools, plan/act, approvals, sub-agents,
checkpoints per turn, an evidence index, MCP client and server, session resume, cost accounting), but
its *interface* is a line-oriented console:

- `ConsoleObserver` (564 lines) writes text as it arrives; there is no persistent composer, no
  scrollable transcript, no dialogs, no key handling beyond `ReadLine`, no themes, no mouse.
- `AnsiTheme` (147 lines) has six SGR codes (dim, cyan, green, red, yellow, bold) and no palette.
- `ChatCommand` (1,737 lines) interleaves the loop, the slash commands and the rendering.
- `serve` (spec 060) is a correct loopback server with an 8 KB single page; it is a chat page, not a UI.
- A clone brings no project conventions: rules files were refused by the parity roadmap, and
  "skills" exist only as a file this tool *writes for other agents*.

The result is an agent whose engine is at parity with Cline and whose interface is a generation behind
it. This program closes the interface gap and the capability gaps that the interface makes visible,
without porting a line of TypeScript and without adding a runtime dependency.

## What ships

A program of nine rounds. Each round is independently shippable, testable and reviewable, and each
one leaves a working agent at every commit.

| Round | Spec | Ships | Size |
|---|---|---|---|
| P0 | `061-cline-parity` (this spec) | Presenter layer, terminal UI (alt-screen, transcript, composer, status bar, dialogs), the Cline palettes, markdown + diff rendering | L |
| P1 | `062-tui-composer` | Inline `@file`/`@folder`/`@url`/`@git`/`@problems` mentions, slash palette with fuzzy search, multi-line editing, bracketed paste, image paste, input history search | M |
| P2 | `063-approval-ux` | Per-category auto-approve, safe-command classification, YOLO mode, approval dialog with diff review, persistent checkpoints with restore/compare | M |
| P3 | `064-rules-skills` | `.clinerules/`, `.cline/rules/`, `AGENTS.md`, `.cursorrules`, conditional `paths:` rules, `SKILL.md` progressive disclosure, `skills` tool, `/deep-planning` | M |
| P4 | `065-task-history` | `history` command, fork, export (markdown/JSON), archive search, resume picker in TUI and web | S |
| P5 | `066-web-surface` | The Cline webview layout as a loopback SPA (task, history, settings, MCP, rules, skills, checkpoints), `hub` daemon for multiple workspaces | L |
| P6 | `067-teams-schedules` | Parallel sub-agents with a coordinator, lifecycle hooks through a **separate hook client** (never in-process), cron schedules, all six chat connectors, ACP mode | XL (split into P6a–P6e in `tasks.md`) |
| P7 | `068-human-loop` | `ask_question`, `attempt_completion`, `new_task`, plan-mode response tool, OS notifications | S |
| P8 | `069-desktop-shell` | A C# desktop host (window, tray, notifications, several sessions) that hosts the same SPA and talks to the hub; terminal stays priority 1 | L |

DeepSeek work is not a separate round; it is threaded through P0 (cost/cache in the status bar) and
P2 (retry/thinking budget in settings), and the work itself is written down in `plan.md` §7.
## Parity matrix

Legend: **yes** = ships today and is good enough to keep; **partial** = exists with a narrower
surface; **no** = absent.

### Terminal interface

| Capability | Cline today | SharpCoreAgent today | Round |
|---|---|---|---|
| Full-screen TUI with alt buffer | OpenTUI + React 19: scrollable chat, mouse, focus | no — sequential `Console.Write` | P0 |
| Persistent composer | framed input, multi-line, `❯` prompt, 5-row growth | `ReadLine` only | P0/P1 |
| Live status bar | model, 6-cell context bar, tokens, cost, workspace+branch, `N files +X -Y`, Plan/Act `●/○`, auto-approve | one banner line at start, closing summary | P0 |
| Themes | auto, Cline dark/light, Tokyo Night, Gruvbox, Nord, Dracula, Catppuccin, One Dark, Solarized | six fixed ANSI colours | P0 |
| Truecolor with fallback | hex palette, 256/16 fallback, WCAG-checked selection text | 16-colour SGR only | P0 |
| Markdown rendering | streaming markdown, code blocks, tables, mermaid | plain text | P0 |
| Syntax-highlighted diffs | per-theme diff palette, line numbers, +/- signs | coloured `+`/`-` lines | P0 |
| Modal dialogs | approval, palette, provider, theme, MCP, skills, checkpoints, help, config, account, ask-question | one `y/t/a/n` prompt | P0/P1 |
| Keyboard map | Tab plan/act, Shift+Tab auto-approve, Ctrl+C abort, Ctrl+D exit, Ctrl+L clear, Ctrl+K palette | `/commands` typed at prompt | P0 |
| Slash palette + autocomplete | `/` opens a searchable list, `@` mentions | typed `/commands`, no completion | P1 |
| File mentions | `@file`, `@folder`, `@url`, `@problems`, `@git` | no | P1 |
| Image paste | Ctrl+V / drag, image markers in the prompt | `--image <path>` at launch only | P1 |
| Queued prompts | type while a turn runs | no | P1 |
| Input history search | yes | no | P1 |
| Mouse | click, scroll, mode toggle | no | P1 (optional) |
| Toasts + notices | yes | stderr lines | P0 |
| ASCII/NO_COLOR fallback | yes | `--color`, `NO_COLOR`, `TERM=dumb` (keep) | P0 |

### Agent behaviour and safety

| Capability | Cline today | SharpCoreAgent today | Round |
|---|---|---|---|
| Plan/Act with separate models | yes, `/deep-planning`, Tab toggle | yes (`--mode`, `--planner/--executor/--reviewer`) — keep | P3 |
| Approvals | per-category auto-approve, YOLO, approval modal | `readonly`/`ask`/`allow` + `y/t/a/n` — partial | P2 |
| Safe-command classification | model marks `requires_approval`, "safe command" class | all shell calls destructive | P2 |
| Diff before a write | inline diff, View Changes panel | unified diff in the approval prompt — keep | P0/P2 |
| Checkpoints / rewind | persistent shadow-git, compare, restore workspace/task | in-memory, one turn, `/undo` — partial | P2 |
| Ask the user | `ask_question` tool + dialog | no | P7 |
| Final answer tool | `submit_and_exit` / attempt completion | turn ends on text | P7 |
| Sub-agents | `task` + spawn + teams + persistent team state | `task` (in-process, readonly) — partial | P6 |
| Rules | `.clinerules/`, `.cline/rules/`, `.cursorrules`, `.windsurfrules`, `AGENTS.md`, conditional `paths:`, toggles | no (deliberately refused by the roadmap) | P3 |
| Skills | `SKILL.md`, 3-level progressive loading, `/skill` commands, toggles | no (only writes one for other agents) | P3 |
| Workflows | `.clinerules/workflows` slash commands | no | P3 |
| Hooks | plugin/hook stages around a turn and a tool | no | P6 — a separate hook client, never a third `Process.Start` |
| MCP client | stdio, HTTP, SSE, OAuth, resources, prompts, sampling | yes — keep | — |
| MCP management | `cline mcp` wizard, marketplace | flags and `mcp config` only — partial | P5 |
| Browser | bundled Playwright MCP | `--browser` via Playwright MCP — keep | — |
| Search | web search tool | via MCP (deliberate) — keep | — |
| Context window | context bar, auto-compact, manual `/compact` | `/compact`, `--compact-at` — partial (no visual) | P0/P5 |
| Cost / tokens | per-task cost, cache-aware pricing | `/cost`, price table — partial | P0 |
| Retries | `--retries` consecutive-mistake limit | transport retry + fallback only | P2 |
| Thinking budget | `--thinking none…xhigh` | model-dependent reasoning stream | P2 |
| Task history | list, search, fork, export, delete | session files + `--resume <path>` | P4 |
| Notifications | OS notification for approval / long command | no | P7 |
| Auto-approve all indicator | status bar | no | P0 |
| Workspace trust | yes | no (every directory is trusted) | P2 |
| Desktop app | Tauri shell + Next.js UI + Bun sidecar | no | P8 — a C# shell around the same SPA, not a second UI |
| Cloud / Kanban / account | yes | out of scope (see non-goals) | — |

### Other surfaces

| Capability | Cline today | SharpCoreAgent today | Round |
|---|---|---|---|
| Web UI | VS Code webview (React), desktop (Next.js) | loopback chat page (spec 060) | P5 |
| Multi-session daemon | `hub` on 127.0.0.1:8787 + dashboard | no | P5 |
| IDE integration | VS Code, JetBrains, ACP | MCP config + agent/skill files | P6 (ACP) |
| Chat connectors | Telegram, Slack (webhook + socket mode), Discord, Google Chat, WhatsApp, Linear | no | P6 — all six |
| Schedules | cron + event, persisted | no | P6 |
| Plugins | SDK plugin API | tools + MCP (no plugin loading — keep) | — |
| Telemetry | PostHog | none (principle VIII) — keep | — |

## User stories

### 1. A session that looks like Cline and keeps my hands on the keyboard (Priority: P0)

I type `sharpcoreagent` in a repository. The terminal switches to a full-screen session: a header
naming workspace, model, mode and budget; a transcript that scrolls; a framed composer with `❯`; a
status bar that shows the model, a context bar, tokens, cost, branch, `N files +X -Y`, Plan/Act and
whether auto-approve is on. `Tab` flips Plan/Act, `Shift+Tab` flips auto-approve, `Ctrl+K` opens a
command palette, `Ctrl+C` aborts a turn and `Ctrl+D` exits. In a pipe, in CI, or with `--json` the
binary behaves exactly as it does today.

**Why this priority**: it is the literal request, and every later round renders into this shell.

**Independent test**: a scripted terminal (keys in, frames out) drives a demo-provider turn; the
frames are golden files; the same session in a redirected stdout emits the current plain lines.

### 2. The prompt understands my repository (Priority: P1)

I type `@src/` and get a fuzzy file list; `@problems` attaches the current compiler diagnostics;
`/` opens the slash palette; pasting a screenshot attaches it; the same key insert points a URL.
Multi-line prompts, bracketed paste and history search work without leaving the composer.

**Independent test**: a key script produces the expected composer text and attachment list; a
pasted image becomes one `ImageContent` on the next request, capped by the existing turn budget.

### 3. I approve a change by reading it, not by trusting JSON (Priority: P2)

A destructive call raises a modal: the tool, its target, a summary and a unified diff; keys `y`,
`t` (this tool for the session), `c` (category), `a` (everything), `n`; the decision is recorded and
the transcript keeps the resolved state. Auto-approve is a policy per category (reads, edits,
commands deemed safe, all commands, browser, MCP), visible in the status bar, never persisted by
accident.

**Independent test**: a scripted approver returns each outcome and the loop's effective mode is
asserted; a `readonly` session raises no dialog and refuses in text.

### 4. My project's conventions arrive with the clone (Priority: P3)

Opening a repository loads its `.clinerules/` files and `AGENTS.md` as *context*, shows me exactly
what was loaded, honours `paths:` conditionals, and lets me disable any file. `/deep-planning` reads
the repository, writes a plan, and asks before acting.

**Independent test**: fixtures for each rule source and precedence; a conditional rule activates only
for a matching path; a rule that tries to grant a tool or disable verification has no effect.

### 5. I can go back — across processes (Priority: P2)

Every turn that changes files writes a checkpoint under `.sharpcoreagent/checkpoints/`. `Ctrl+Z`-style
`/undo` restores the turn, `/checkpoints` lists them, and a restore refuses to overwrite a file I
changed since. The web UI shows the same list.

**Independent test**: a turn creates, edits and deletes files; a fresh process restores all three
shapes; a conflicting edit is refused with the file named and the checkpoint kept.

### 6. Yesterday's task is a list, not a path (Priority: P4)

`sharpcoreagent history` lists sessions across workspaces with model, mode, cost, outcome and first
message; `--resume <n>` continues one; `fork` branches it; `export` writes markdown or JSON.

**Independent test**: a fixture store of three sessions sorts, filters and forks correctly; export
round-trips through the JSON source generator.

### 7. The same conversation in my browser (Priority: P5)

`sharpcoreagent serve` opens a page that mirrors the Cline webview: task header with model and
context, sticky user message, message blocks, tool cards with collapsible output, diff cards,
approval bar, auto-approve menu, history, settings, MCP, rules and skills. It is loopback-only, needs
no Node, and is served from the binary.

**Independent test**: `ServeApiTests` exercise every endpoint over a real socket; asset tests prove
every referenced file is embedded and every response is under CSP; a manual checklist covers the
visual states.

### 8. A team of agents, a hook client, and a schedule that outlives the terminal (Priority: P6)

A coordinator splits work, spawns agents that run in parallel with isolated transcripts and a shared
budget, and reports per-agent spend. A schedule runs a prompt on a cron expression with no terminal
attached and records its history. A separate hook client — not this process — hears `TaskStart`,
`UserPromptSubmit`, `PreToolUse`, `PostToolUse` and `TaskComplete`, and may deny or force a question,
never approve. Any of six chat surfaces (Telegram, Slack, Discord, Google Chat, WhatsApp, Linear) can
hold the other end of a session.

**Independent test**: two scripted sub-agents run concurrently and their effects merge into the parent
turn; a hook sidecar receives one POST per stage, its `deny` blocks the call and its `ask` raises the
prompt, while a sidecar that is down changes nothing; a cron parser test covers the documented
grammar; a scheduled run writes a session; each connector refuses an unknown user and starts nothing
without an explicit command.

### 9. The agent asks me a question in the middle of a turn (Priority: P7)

`ask_question` raises a dialog with options and a free-text field, and the answer becomes the tool
result. `attempt_completion` ends a turn with a summary the UI renders as the final card.

**Independent test**: a scripted model calls `ask_question`, the scripted UI answers, and the next
request carries the answer; in `--json` the question is a line and the answer is read from stdin.

### 10. The same session in a real window (Priority: P8)

A C# desktop app opens with the Cline layout, lists my workspaces and sessions, keeps running in the
tray, and notifies me when a turn needs an approval. It hosts the same page the browser serves — one
UI codebase, no Electron, no Tauri, no Node. Closing the window leaves the hub running; reopening it
reconnects to the sessions that are still alive.

**Independent test**: headless view-model tests for the shell (workspace list, session attach, tray
state); the desktop app is started against a hub on a temporary port and shows the same task view as
the browser; a test asserts the shell starts no process on the model's behalf.


## Functional requirements

### P0 — Presenter and terminal UI

- **FR-001**: A UI-agnostic `TranscriptBuilder` consumes `AgentEvent`, the tool-approval flow and the
  session status and produces an ordered list of transcript items (`UserMessage`, `AssistantText`,
  `Thinking`, `ToolCall`, `ToolOutput`, `ToolResult`, `Diff`, `Approval`, `Plan`, `Notice`, `Summary`,
  `Error`). It lives in `SharpCoreAgent.Application` and names no rendering technology.
- **FR-002**: `IAgentObserver` keeps its signature. New events are additive records, listed in
  `PublicAPI.Unshipped.txt`, and an observer that ignores them loses detail but no correctness.
- **FR-003**: The TUI enters and leaves the alternate screen, hides and restores the cursor, enables
  and restores bracketed paste, and restores the terminal after `Ctrl+C`, an unhandled exception and
  process exit. A terminal that cannot be switched (no TTY, `TERM=dumb`, `--no-tui`) falls back to
  today's line renderer.
- **FR-004**: Layout is header (1 row), transcript (flex), composer (1–7 rows), status (2–3 rows),
  hints (1 row). A resize re-wraps without losing scroll position; a session narrower than 40 columns
  degrades to a single-column layout with the status bar abbreviated.
- **FR-005**: Rendering picks up cells, not strings: a `Screen` buffer with foreground, background and
  attributes, a wide-rune width table (CJK, combining marks, emoji), and a diff-flush that emits only
  changed cells. A full 200×50 repaint MUST stay inside 16 ms on the reference machine.
- **FR-006**: The product ships eleven themes ported from Cline (`auto`, `cline-dark`, `cline-light`,
  `tokyo-night`, `gruvbox-dark`, `nord`, `dracula`, `catppuccin-mocha`, `one-dark`, `solarized-dark`,
  `solarized-light`), with Cline's accent semantics (`act` blue, `plan` amber, `success` green,
  `error` red), a syntax palette and a diff palette derived from the theme's own background in
  OKLAB. `--theme <id>` and `/theme` select one; the choice is a setting.
- **FR-007**: `auto` detects the terminal variant from the reported background (OSC 11 query with a
  short timeout) and keeps that background. Where detection fails, it falls back to dark.
- **FR-008**: Colour is never the only carrier of meaning: every state has a glyph or a word; 256- and
  16-colour terminals receive a mapped palette; `--color never`, `NO_COLOR` and `TERM=dumb` produce
  plain text with ASCII glyph fallbacks.
- **FR-009**: Markdown is rendered as blocks (headings, paragraphs, lists, blockquotes, rules,
  tables, fenced code with a small language-aware highlighter for C#, JSON, shell, XML and diff).
  Inline code, bold, italic, strikethrough and links are styled; long code lines wrap with a hanging
  indent and are never re-flowed mid-token when the terminal is wide enough.
- **FR-010**: Unified diffs render with line numbers, `+`/`-` signs and tinted row backgrounds; a diff
  longer than 200 rows collapses to its first 40 and last 20 with a "n more lines" row that expands
  on `Ctrl+O`.
- **FR-011**: The composer is a multi-line editor with cursor movement, selection, word-wise motion,
  undo/redo, bracketed paste, history (`↑`/`↓` plus `Ctrl+R` search) and a 7-row ceiling after which
  it scrolls internally.
- **FR-012**: The status bar reports model, context bar, tokens, cost (when priced), workspace and
  branch, working-tree diff stats, Plan/Act and auto-approve state, in that order, and degrades by
  dropping segments right-to-left.
- **FR-013**: Dialogs are modal panels on a dimmed backdrop with focus trapping, `Esc` to close and a
  keyboard-only path to every action. P0 ships approval, command palette, theme picker, model picker,
  session picker and help.
- **FR-014**: A frame rate cap (60 fps) and delta coalescing keep a fast token stream from repainting
  per delta; the observer never blocks the HTTP stream longer than one frame.
- **FR-015**: `run`, `chat`, `serve` and the future web UI share one loop; `ChatCommand` is split so
  the loop (turn execution, slash commands, budget, mode) is testable without a terminal.

### P1 — Composer intelligence

- **FR-020**: `@` opens a fuzzy list over the workspace's files (respecting the shared `.gitignore`
  matcher), `@folder` narrows to a directory, and a selection inserts a stable reference.
- **FR-021**: `@problems` attaches the current diagnostics from the compiler oracle (bounded), `@git`
  attaches `git_status`/`git_diff` output, `@url <u>` attaches a fetched page only when `--web` is on.
- **FR-022**: `/` opens the command palette with every command the session supports, including skills
  and workflows (P3), filtered by fuzzy match, with the key binding shown.
- **FR-023**: `Ctrl+V` and a drag-and-drop paste path attach an image when the model reads images;
  the composer shows a marker, the next request carries the image, and the turn budget and dedup
  rules of `017`–`021` apply unchanged.
- **FR-024**: Prompts typed while a turn runs are queued and shown as such; `Esc` edits the queue.

### P2 — Approval, policy and checkpoints

- **FR-030**: Auto-approve becomes a policy of named categories: `read` (already allowed), `edit`,
  `command.safe`, `command.all`, `browser`, `mcp`, `outside-workspace`. Defaults preserve today's
  behaviour: reads allowed, everything else asks.
- **FR-031**: `run_shell` gains a closed classifier that marks a call as safe or approval-required from
  its argv (`build`, `test`, `status`, `diff`, `ls`, `cat` and their equivalents) — a heuristic that
  can only ask *more*, never less: a call the classifier does not recognise is destructive.
- **FR-032**: `--yolo` (alias for `--approval allow`) is visible in the session header and the status
  bar for as long as it is on, and cannot be enabled by a settings file, an environment variable, a
  repository or the model.
- **FR-033**: The approval dialog shows tool, target, summary, diff when one exists, the effective
  policy and the keys `y`/`t`/`c`/`a`/`n`; `n` is the default and the answer is recorded.
- **FR-034**: Checkpoints persist under `.sharpcoreagent/checkpoints/<session>/<turn>/` as
  content-addressed blobs plus a manifest (path, hash, existence); restore recreates, rewrites and
  removes exactly what the turn did, refuses a file changed since, and keeps the checkpoint when it
  refuses.
- **FR-035**: `/checkpoints` lists checkpoints across the session; `/undo` restores the most recent
  one; a restore is a recorded operation, not a tool call the model can make.
- **FR-036**: The session tracks consecutive model mistakes and stops at `--retries <n>` (default 3)
  with a typed outcome, distinct from a budget or a failure.
- **FR-037**: `--thinking low|medium|high` is passed to providers that support a reasoning budget and
  shown in the status bar; a provider that does not is untouched.

### P3 — Rules, skills, workflows

- **FR-040**: Rules are discovered from `.clinerules/`, `.cline/rules/`, `.cursorrules`,
  `.windsurfrules`, `AGENTS.md`, `~/.agents/AGENTS.md` and a global directory, in a documented
  precedence order, bounded by count and size, and reported in the header as `rules: 3 file(s)`.
- **FR-041**: A rule file with `paths:` frontmatter activates only when a path in the turn's context
  matches; each rule has an on/off state stored in settings; an unparseable frontmatter fails open and
  says so.
- **FR-042**: Rules enter the prompt inside one delimited, labelled block that states they are
  repository-provided guidance, cannot grant tools, cannot change approval, budget or network, and
  are ignored where they conflict with the constitution. This is the amendment that reverses the
  roadmap's refusal (see `plan.md`, "Governance").
- **FR-043**: Workspace and global rule sources load automatically at session start (decided 2026-12-16,
  matching Cline); `--no-rules` is the only off switch and disables every source for one invocation. The
  header names the count and the palette lists each file with its source (workspace/global), so what is
  in force is always one keystroke from being seen. The injection defences are structural, not a prompt:
  the delimited block (FR-042), no authority over tools/approval/budget/network, and a test that a rule
  telling the model to skip `dotnet_verify` changes nothing.
- **FR-044**: Skills are directories with `SKILL.md` (YAML `name` + `description`, `name` must match
  the directory) discovered in `.cline/skills/`, `.clinerules/skills/`, `.claude/skills/` and a global
  directory. Metadata is always in the prompt (~100 tokens each); the body loads only when a `skills`
  tool call names it, capped at 5k tokens; bundled files are read through `read_file`.
- **FR-045**: `skills` is a read-only `ITool` (`list`, `get`) and each skill is also a slash command;
  a skill cannot execute anything by itself.
- **FR-046**: Workflows are markdown files under `.clinerules/workflows/` whose body becomes the prompt
  of a slash command, with `$ARGUMENTS` substitution; they are visible in the palette.
- **FR-047**: `/deep-planning` runs a bounded plan turn that explores, writes a plan document under
  `.sharpcoreagent/plans/` and asks before switching to Act.

### P4 — History

- **FR-050**: `sharpcoreagent history [--json] [--all] [--limit n] [--search text]` lists sessions with
  date, workspace, model, mode, outcome, cost and the first user message.
- **FR-051**: `--resume <n|path>` resumes any listed session; `fork` copies a session into a new one
  with a parent link; `history delete` removes one after confirmation.
- **FR-052**: `history export <n> --format md|json` writes the transcript, the effects and the spend.
- **FR-053**: A global index at the settings directory makes cross-workspace history one file lookup;
  it contains no prompt text beyond the first message and no secrets.

### P5 — Web surface and hub

- **FR-060**: The served page grows from one screen to the Cline webview layout: task header (model,
  context bar, cost, mode), sticky user message, message blocks, tool cards, diff cards, approval bar,
  auto-approve menu, New Task, History, Settings, MCP, Rules, Skills and Checkpoints.
- **FR-061**: Assets are embedded resources served from the binary with a content hash, a strict CSP
  (`script-src 'self'`, no third-party origin), `no-store` on API responses and no build step.
- **FR-062**: Every state-changing endpoint requires a per-process token delivered in the URL fragment
  and sent in a header; `Host`, `Origin` and method are validated; a request without the token is
  refused before a turn can be started.
- **FR-063**: The page renders model and tool text as text, never as markup, with the same rule as
  `ServePage` today; a tool result containing HTML is shown, not executed.
- **FR-064**: `sharpcoreagent hub` runs a local daemon hosting several workspaces and sessions with
  one token, one SSE stream per session and a session table; the TUI attaches to it with `--attach`.
- **FR-065**: MCP management gains `mcp list|add|remove|enable|disable` over a documented settings
  file, and the page can do the same through the API.

### P6 — Teams, hook client, schedules, connectors, ACP

- **FR-070**: `spawn` runs a sub-agent in parallel with its own transcript, a share of the parent
  budget and the same approval mode ceiling; `team` persists a coordinator's plan and the members'
  outcomes across sessions.
- **FR-071**: `schedule create|list|get|trigger|history|delete` stores cron expressions and prompts,
  runs them in the hub, and records a session per run.
- **FR-072**: Connectors bridge one chat thread to one session with an allow-list of users and
  commands; no connector is started without an explicit command and a token. All six Cline surfaces are
  in scope: Telegram (long polling), Slack (socket mode *and* webhook), Discord, Google Chat, WhatsApp
  and Linear. A polling or socket transport uses no inbound port; a webhook transport verifies the
  platform's signature (HMAC-SHA256 or JWT) with a per-connector secret, rejects a timestamp outside a
  five-minute window, and only then reaches a session.
- **FR-073**: `--acp` speaks the Agent Client Protocol over stdio using the existing JSON-RPC pipe;
  no new process and no new dependency.
- **FR-074**: Lifecycle hooks (P6b) run in a **separate hook client**, never inside the agent process.
  The agent posts one bounded JSON document per stage (`TaskStart`, `UserPromptSubmit`, `PreToolUse`,
  `PostToolUse`, `TaskComplete`) to a developer-named loopback endpoint with a shared token, a short
  timeout, and no credential in the payload; the answer may be `continue`, `deny` or `ask` and never
  `approve`. An endpoint that is down, slow or answers garbage leaves the normal approval policy in
  force — a hook can only tighten the gate, never loosen it. `Process.Start` stays in the shell tool and
  the MCP client, so principle III is unchanged.
- **FR-075**: The reference hook client is `sharpcoreagent hooks serve`, a separate invocation the
  developer starts (the same shape as `mcp serve`), reading `.sharpcoreagent/hooks.json`; it runs the
  commands itself, with the environment scrubbing the shell tool applies. A webhook connector that
  needs an inbound port runs only behind an explicit `--listen` / `--public-url` opt-in with the
  warning printed at startup; loopback remains the default for every surface.

### P7 — Human in the loop

- **FR-080**: `ask_question` is a `ReadOnly` tool with options plus free text; the TUI renders a
  dialog, the web UI a card, `--json` a line plus a stdin answer, and a non-interactive run refuses
  with a sentence the model can act on.
- **FR-081**: `attempt_completion` ends a turn with a structured summary; the UI renders it as a final
  card and the loop treats it as `Completed`, still subject to the verification gate.
- **FR-082**: `new_task` starts a child task with a bounded brief and returns its summary, keeping the
  parent transcript clean (the existing `task` semantics, promoted to a named tool).
- **FR-083**: OS notifications fire for an approval that is waiting and for a command that outlives 30
  seconds, only when the developer enables it.

### P8 — Desktop shell

- **FR-090**: A separate C# desktop application (`SharpCoreAgent.Desktop`, Avalonia, its own solution
  and its own artifact) hosts the **same** SPA the browser serves in the platform webview. It adds
  chrome, not views: window, workspace/session list, tray, notifications, recent tasks, keyboard
  shortcuts. No page is reimplemented in XAML.
- **FR-091**: The shell is a client of the hub: it connects to `127.0.0.1` with the same token, attaches
  to one session per tab, and can start a hub when none is running. Starting the agent is the
  developer's action in a host application, never the model's, and the shell itself exposes no tool and
  runs no model-driven process.
- **FR-092**: The desktop artifact is not part of the `sharpcoreagent` tool package: `dotnet tool
  install` is unchanged, and the shell is published per runtime (`win-x64`, `osx-arm64`, `linux-x64`)
  from its own project.
- **FR-093**: Closing the window leaves the hub and its sessions alive; reopening reconnects. An
  approval that arrives while the window is closed is queued, not dropped, and is shown on reopen.
- **FR-094**: The shell must remain optional: every capability it shows is reachable from the terminal
  and the browser, and a build without it is the same agent.


## Design constraints (SOLID, reuse, C#-native)

These are requirements, not aspirations: each one names the test that fails when it is violated.

- **FR-100 (reuse before build)**: a capability that already exists in this repository is composed, not
  reimplemented — `UnifiedDiff`, `PathSafety`, `GitIgnoreMatcher`, `ToolRegistry`, `ModelCatalog`,
  `ModelPricing`, `JsonFileSessionStore`, `ITurnCheckpoint`, `IAgentObserver`, the DI composition root
  and the test fixtures. A second implementation needs a stated reason in `plan.md`.
- **FR-101 (SOLID, enforced)**: architecture tests assert the layering, that `System.Console` is touched
  only by `TerminalSession`, that every `TranscriptItem` has exactly one registered `IBlockRenderer` and
  that no shipped type throws `NotImplementedException`.
- **FR-102 (interface segregation)**: dialogs and blocks receive narrow, consumer-owned ports
  (`IStatusProvider`, `ICompleter`, `ISyntaxHighlighter`, `IApprovalPrompt`, `IRenderTarget`), never a
  host or root object. A constructor test enforces it.
- **FR-103 (open/closed)**: adding a theme, a block, a tool, a connector or a highlighter is a
  registration, not an edit to a renderer host or to the loop; no `switch` on a concrete type in either.
- **FR-104 (C#-native mechanisms)**: `Guid.CreateVersion7()`, `TimeProvider` + a test double,
  `[GeneratedRegex]`, `FrozenDictionary`/`SearchValues`, `System.Threading.Lock`, `Span<char>`/
  `ArrayPool<char>`, `Rune`, `Channel<T>`, `IAsyncEnumerable`, source-generated JSON — each replaces a
  dependency or a hand-rolled copy, and none of them adds a package.
- **FR-105 (sibling libraries)**: a library from the owner's C# family is adopted only when it is already
  a dependency or the BCL cannot do the job; the review and the decisions for SharpCoreDB,
  SharpDispatch, ServiceMq, SharpCorePDF, Posseth.UlidFactory, SafeWebCore and posseth.maui.web.ui live
  in `plan.md` §3.1.
- **FR-106 (modern C# 15 on .NET 11)**: every new line targets `net11.0` and the language level
  `src/Directory.Build.props` pins (`LangVersion=preview`, `runtime-async=on`, nullable warnings as
  errors). Modern constructs are the default — file-scoped namespaces, primary constructors, records and
  `required`/`init`, collection expressions, pattern matching, `field`-backed properties where they
  remove a backing field. Banned in product code: `async void`, `.Result`/`.Wait()`, `#if WINDOWS`,
  `dynamic`, `Thread.Sleep`, reflection outside the architecture tests, `GC.Collect`. The ban list is a
  test, and the build's floor (`SCA0001`) already refuses anything below `net11.0`.



- A TypeScript/Node/Bun runtime anywhere in the product, an npm build step, a **bundled** webview
  engine, Electron or Tauri. The desktop shell uses the webview the operating system already provides.
- The VS Code extension, the JetBrains plugin, the cloud sandbox, Kanban and the Cline account/provider.
  These are products, not capabilities of this agent.
- A second UI written in XAML: the desktop shell hosts the same SPA the browser serves.
- A plugin marketplace or dynamic plugin loading (`Assembly.Load`, `eval`); tools and MCP remain the
  extension seam.
- Running a hook command inside the agent process: hooks are a separate client (FR-074), so the loop
  never gains a third `Process.Start`.
- Telemetry, phone-home, update checks (principle VIII).
- Focus Chain and `.clineignore`: Cline itself deprecated both in favour of the harness and the
  gitignore guard; this program does not reintroduce them.
- `web_search`: the roadmap's decision stands (an MCP server owns ranking, scraping and rate limits).
- Replacing the agent loop, the tool contract, the index or the provider adapters: this program adds
  surfaces and context, not a new engine.

## Success criteria

- From a clean clone, `sharpcoreagent` in a terminal shows the full-screen session described in user
  story 1; the same command with stdout redirected prints today's lines, and `--json` emits today's
  NDJSON with no escape byte.
- The eleven themes pass a contrast test: every foreground/background pair the renderer uses has a
  WCAG contrast ratio of at least 4.5:1, computed in a test rather than eyeballed.
- A 200×50 terminal repaints inside 16 ms, and a 100 000-token stream from the demo provider completes
  with no frame older than 250 ms and no unbounded memory growth (transcript capped, old blocks
  dropped with a visible marker).
- Every behaviour in this spec has a test that fails when the behaviour is removed; no test needs a
  live endpoint or an API key (principle VI).
- `dotnet build .\SharpCoreAgent.slnx -c Release` stays at zero warnings and `dotnet test` is green
  after every round; the suite count in `README.md` is corrected to the number the run printed.
- `PublicAPI.Unshipped.txt` carries every new public type in the same commit; no existing public
  signature is removed.
- A hook client that is stopped, slow or answers garbage leaves the session exactly as it was, and no
  hook can approve a call the policy would have asked about.
- Each connector refuses an unsigned, replayed or unknown-user message before a session exists, and no
  connector opens a listener unless the developer passed `--listen` or `--public-url`.
- The desktop shell starts against a hub on a temporary port, shows the same task view as the browser
  for the same scripted session, reconnects after a window close with the approval still pending, and
  changes nothing about the `sharpcoreagent` tool package.
- The architecture tests fail when a renderer touches `Console` outside `TerminalSession`, when a new
  `TranscriptItem` has no renderer, or when an observer breaks the shared contract — the build is the
  enforcement, not the review.
- `LanguageConventionTests` is green: no banned C# construct in `src/`, and `dotnet msbuild
  -getProperty:LangVersion -getProperty:TargetFramework` reports `preview` and `net11.0` for every project.
- No new package reference is added to the agent for P0–P7. If one becomes unavoidable, it is a
  constitution amendment with a reason the BCL cannot satisfy, decided before the code, not after it.
  P8 is the deliberate exception: the desktop shell's dependencies live in its own solution and never
  reach the `sharpcoreagent` package.

## Assumptions and decisions

- **A1 (surface order)**: decided 2026-12-16 — **terminal first (priority 1), then the browser, then the
  desktop shell**. The terminal is what a `dotnet tool` is, and every later surface renders the same
  presenter; the order changes the schedule, not the architecture.
- **A2 (no new projects until the desktop)**: P0–P7 live in `SharpCoreAgent.Cli` (folders `Tui/`,
  `Serve/`, `Hooks/`, `Connectors/`) and `SharpCoreAgent.Application` (the presenter), so the
  constitution's layering rule is untouched. P8 is the one deliberate exception: `SharpCoreAgent.Desktop`
  is a **separate solution and artifact** that consumes the hub API, like any other client, and is not
  referenced by the tool.
- **A3 (no UI package)**: the renderer, editor and dialogs are written in-repo on ANSI + BCL. The
  alternatives (Terminal.Gui v2, Spectre.Console) are evaluated in `plan.md` and rejected for reasons
  that are recorded there.
- **A4 (rules are context)**: decided 2026-12-16 — workspace and global rule sources **always load**;
  `--no-rules` is the only off switch. Adopting `.clinerules`/`AGENTS.md`/skills reverses a roadmap
  decision and needs a MINOR constitution amendment (1.2.0 → 1.3.0). It does not reverse principle II
  or III, and the injection defences are structural (FR-042/043).
- **A5 (hooks are a separate client)**: decided 2026-12-16. Hooks run in a separate hook client
  (`sharpcoreagent hooks serve` or any program that speaks the documented endpoint), never in the agent
  process, so principle III is unchanged and no 1.4.0 amendment is needed; principle VIII gains one
  annotation naming the loopback hook endpoint as an opt-in surface.
- **A6 (DeepSeek economics)**: cache-hit accounting, peak/off-peak pricing and thinking budgets are
  features of the status bar and `/usage`, not a new provider. The catalogue becomes data (an embedded
  JSON with provenance) so a model rename is a data change plus a test.
- **A7 (no image generation of UI)**: the look is ported as colour, spacing, glyphs and layout rules,
  not by shipping Cline's assets; the robot animation and brand artwork stay out.
- **A8 (Cline licence)**: Cline is Apache-2.0. Colours and layout are facts about a design; no source
  file is copied. Where a text constant is reused (glyphs, key names), it is re-derived, and the
  `NOTICE`/`README` credits Cline as the design reference.
- **A9 (connectors, all six)**: decided 2026-12-16. Telegram, Slack (webhook + socket mode), Discord,
  Google Chat, WhatsApp and Linear are all in scope. The transports that need an inbound port are the
  reason FR-075 exists; a developer who cannot expose a port still gets Telegram, Slack socket mode and
  the Discord gateway.
- **A10 (desktop is a host, not the agent)**: decided 2026-12-16. The desktop shell is a host
  application: it may start a hub, because that is the developer clicking an icon, and it never starts a
  process on the model's behalf. The constitution's `Process.Start` rule governs the agent assemblies;
  the shell is outside that boundary and is recorded as such in the 1.3.0 amendment's scope note.
- **A11 (reuse and the C# family)**: decided 2026-12-16. Reuse before build; **SharpCoreDB** is the only
  sibling library adopted (it is already a dependency, and it hosts the new durable stores);
  SharpDispatch, ServiceMq, SharpCorePDF, Posseth.UlidFactory, SafeWebCore and posseth.maui.web.ui are
  reviewed and declined with a reason in `plan.md` §3.1. SOLID is enforced by `ArchitectureTests` rather
  than by review alone.
- **A12 (language floor)**: decided 2026-12-16. `net11.0` + C# 15 at the level `src/Directory.Build.props`
  pins is the floor, verified on SDK 11.0.101 (`LangVersion=15` builds; the repo reports `preview`). A
  later `net12.0`/C# 16 is an upgrade of the same product, not an amendment.


## Evidence

Written when the round closed, and narrow on purpose: what exists, what was measured, and what is not here.

**What ships.** The presenter (`Application/Transcript`: `TranscriptBuilder` folding one item per delta and
merging on flush, `SessionStatus`, a 2 000-item cap trimmed on `TurnFinished`), a terminal surface that owns the
alternate screen (`Tui/`: `Screen`, `Renderer`, `MarkdownRenderer`, `DiffRenderer`, `Composer`, `Dialogs`,
`TuiShell`, `TuiChatLoop`), three palettes resolved through `ThemeCatalog` and quantised for 16-colour,
256-colour and truecolour terminals, and three machine surfaces beside the screen: `--plain`, `--json` and the
scripted console. Roslyn supplies syntax colour through `RoslynClassifier` + `RoslynSyntaxHighlighter` (lexer
only — a transcript holds fragments, not compilations — and one failure degrades the session to
`RegexSyntaxHighlighter` rather than failing it).

**Measured on the binary the Release build produced** (2026-12-19): repaint **0.36 ms per frame** at 200×50
(sixty frames after a warm-up; the harness asserts a 100 ms ceiling against a 16 ms design target); keystroke
echo asserted as the bound it is — one `TuiChatCommand.Idle` poll (15 ms) plus a frame, under 30 ms; startup
**121–148 ms warm and 248 ms on the first launch** against a 150 ms target; transcript retention
**850 808 bytes across the 2 000 items** a 100 000-token run leaves behind. `StartupBudgetTests` asserts a loose
3 s ceiling on purpose: it exists for the pathological regression (an index, a credential or a socket opened
before the banner prints), not for a busy machine.

**Verified.** Release build at 0 warnings and 0 errors; suite **2 438 total, 2 435 passed, 3 deliberate skips,
0 failed**; product line coverage **85,19 %** (26 216/30 774) against the 84,0 floor, with changed files held to
90 % or their recorded floor by `eng/coverage-check.ps1`; `ArchitectureTests` and `LanguageConventionTests`
green, so the layering, the `Console` allow-list and the language floor are enforced by the build rather than by
review.

**Not claimed.** No manual sweep across Windows Terminal, conhost and the VS Code terminal: T053 turned that
matrix into layout invariants — `TerminalMatrixTests` asserts frame height and cell width for four sizes, a
resize storm, a 30-column window, CJK, emoji and a 600-line hunk — because byte-goldens across terminals would
pin a font and a platform rather than the renderer. Memory is bounded structurally, not profiled. And the round
stops where the roadmap says it stops: `@`-mentions, rules and skills, checkpoints with restore, history/fork,
the web SPA with its hub, hooks and connectors, `ask_question`/`attempt_completion`, and the desktop host are
P1–P8 — the last of them specified separately, in `069-desktop-shell`.

