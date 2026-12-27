# Feature Specification: Task history

**Feature**: `065-task-history`
**Status**: implemented 2026-12-20 for list, show, export, `GET /api/sessions`, the sidebar's viewer and **resume**;
fork, archive search and JSON export are not built

## What ships (slice 2: resume)

- `POST /api/sessions/{id}/resume` on the `serve` listener — makes a stored session the live one, so a window can stop
  reading a task and start continuing it. Answers `200` with the transcript it now continues, `409` with the agent's
  reason when the session exists but cannot be continued here, and `404` when the id is not in the archive. It takes the
  turn gate, so a conversation is never replaced underneath a turn that is reading it.
- `SessionResume` (`src/SharpCoreAgent.Cli/Serve/`) — the part that decides: it reads the snapshot through
  `ISessionStore`, refuses a snapshot recorded in another workspace by name, resolves the model the *file* names
  (`ModelCatalog.DescriptorFor`), refuses with the credential sentence when this machine cannot reach it, and then hands
  a `AgentSession.FromSnapshot` to the command, which swaps the variable every delegate closes over.
- The window's read-only viewer now has a **Resume this session** button. A resumed transcript is drawn without the
  "read only" line and says the composer continues it; a refusal is shown verbatim, because the agent is the one that
  knows which key is missing.

## Requirements (slice 2)

- **FR-008**: Resuming replaces the live session for turns, state and both settings switches at once, and keeps the
  conversation's recorded spend: after resuming a session that had used 25 057 tokens, `GET /api/state` reports those
  tokens rather than zero, because the budget belongs to the conversation.
- **FR-009**: The file is the authority on the model, never the command line that started the server, and the resumed
  conversation keeps the **approval mode this process is in** rather than the one recorded in the file. A session written
  while the developer had said `allow` must not re-arm that permission by being resumed, and the tool-level approvals
  stay empty for the same reason `AgentSession` documents.
- **FR-010**: A snapshot whose recorded root is not the served workspace is refused by name: the tools of this process
  are confined to its root, so continuing that transcript here would run its next tool call somewhere the conversation
  never was.


## What ships (slice 1)

- `SessionArchive` (`src/SharpCoreAgent.Cli/Serve/`) — the reader for the session files the tool has written since
  the first round: `.sharpcoreagent/sessions/*.json`, one snapshot per session. It projects each file to a
  `SessionSummary` (id, title, `provider:model`, message count, created, updated), newest first, and it is the only
  place that knows both the folder and the projection.
- `GET /api/sessions` on the `serve` listener — the same summaries as JSON, with the field names pinned on the
  record so a client cannot be broken by a rename nobody thought was a breaking change.
- The desktop host's **TASKS** list is that endpoint rather than the window's own memory: the sidebar shows the
  workspace's stored sessions with their model and last write, because that is what a task is.
- `sharpcoreagent history` — the archive on the command line: no verb lists it (id, local time, model, message
  count, title), `history show <id>` prints one transcript as a Markdown document, and `history export <id>` is the
  same document under the name a redirect uses. `--workspace` picks the archive, like every other command.
- `GET /api/sessions/{id}` — one stored session projected for a viewer: role, text, the tools that ran and whether
  a tool failed. A 404 when the file is gone, because an old task can be deleted between the list and the click.
- The desktop sidebar's task rows are **buttons** that open that session read-only in the transcript area: it says
  whose past it is showing, and says that what you send next goes to the live session, because viewing is not
  resuming.

## Requirements

- **FR-001**: Listing the archive never fails the caller: a session file that does not parse is skipped, and the
  rest are still listed. The store wraps a broken file in `SessionFormatException`, so that is the exception a
  reader has to know about — the first version of this reader caught `IOException` and let the whole list die on
  the one file it was written to survive.
- **FR-002**: Order is `UpdatedAtUtc` descending, and the id is the file's name without its extension, because that
  is the timestamp a developer recognises.
- **FR-003**: The title is the first user message: line endings flattened to spaces, trimmed, clipped at 80
  characters with an ellipsis. A session with no user message says `(no prompt)` rather than showing nothing.
- **FR-004**: `GET /api/sessions` answers `[]` on a workspace with no archive, and it reads through
  `ISessionStore` — not a second hand-written JSON parser — so the on-disk format has one owner.
- **FR-005**: No new dependency, no new file format and no new folder: history is a *reader* of what already exists.
- **FR-006**: `history` takes no flags of its own and refuses the ones that describe a turn or the index: a command
  that prints a file must not accept `--provider` and then ignore it.
- **FR-007**: `history show` without an id, an unknown verb, or a second id is a usage error naming the shape that
  does work, rather than a session that silently is not read. An id that is not in the archive exits 2 and prints
  the folder it looked in, because the commonest mistake is asking about the wrong workspace.

## Non-goals (what is still open in P4)

- Forking a session from a historical point, and searching across the archive.
- JSON export and `--json` for the list: the table and the document are what a developer reads; a machine format is
  the next slice, with the search that needs it.
- Deleting or rotating the archive. The files are the developer's; nothing here prunes them.

## Evidence

- `SessionResume`'s six cases in the main suite: a stored session becomes the live one (messages, model, spend and
  plan mode all arrive); an id that is not in the archive is not an error; a session recorded in another workspace is
  refused by name; a model this machine cannot reach is refused with the reason and nothing is installed; a file that
  will not parse is refused rather than thrown; and a session recorded in `allow` comes back in `ask`.
- `ServeServerTests.ResumeAnswersThreeWaysAndOnlyOneOfThemIsASession`: over a real loopback listener, the three status
  codes and their bodies, including a path with a slash in the id.
- Run by hand on 2026-12-20 against a real `serve`: `POST /api/sessions/20261220T133749Z/resume` answered `200` with the
  7-message transcript, `GET /api/state` went from `tokensSpent 0` to `25057` while `approval` stayed `ask`, and both a
  missing id and `..%2Fsecret` answered `404`.
- `ResumeAnswerTests` (4 cases) in the desktop suite pin what the window makes of the three answers, including a `409`
  whose body is not JSON — a refusal must never reach the window as silence.
- `dotnet test desktop/SharpCoreAgent.Desktop.Tests -c Release`: **48 total, 48 passed**.
- Suite: 2 468 total, 2 467 passed, 3 deliberate skips, 1 failed — the failure is `FSharpToolTests`' `uses_at`, which
  exceeds its 30-second budget on a loaded machine and passes 4/4 when run alone; it is timing, not this slice.

- `SessionArchiveTests` (8 cases) in the main suite: an empty workspace lists nothing; the newest session comes
  first and carries its first prompt; a long prompt is clipped and flattened; a file that will not parse is skipped
  rather than hiding the rest; a session without a user message still gets a title; the summary's wire names are
  pinned; the detail keeps roles apart and names the tools that ran; and the detail's wire names are pinned too.
  The last two exist because the same bug arrived twice — the desktop read empty rows for a build whose binary still
  serialized `Id`/`Messages`, once for the list and once for the detail — so each projection now has a test that
  serializes it and asserts the four or five keys a client reads.
- `HistoryCommandTests` (8 cases): five over the parser (the three verbs, no id, an unknown verb, two ids) and three
  that run the command against a temp workspace — a list line that names the id, the model and the first prompt; a
  `show` that begins `# <title>` and carries `## you` and `## system (not shown)`; and a missing id that exits 2 and
  prints the folder.
- Run by hand in this repository: `history` lists eleven sessions newest first, `history show <id>` prints one, a
  bogus id exits 2 with `error: no session 'nope' in …\.sharpcoreagent\sessions.`, and clicking a task in the window
  puts `history: <title>`, `deepseek:deepseek-flash · <id> · read only` and the stored turn in the transcript.
- Suite: 2 454 total, 2 451 passed, 3 deliberate skips, 0 failed. The host builds at 0 warnings.
- `ServeServerTests` constructs the server with the new delegate, so the endpoint cannot be added without the
  call site being updated.
- The listener's `Host` check, `no-store` and `404` behaviour are unchanged: `/api/sessions` is one more `GET`
  behind the same guard, which is what makes it safe to expose on loopback.
