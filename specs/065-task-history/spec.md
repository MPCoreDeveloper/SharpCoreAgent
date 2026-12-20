# Feature Specification: Task history

**Feature**: `065-task-history`
**Status**: implemented 2026-12-20 for list, show and export plus `GET /api/sessions`; the resume picker, fork and archive search are not built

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

- The resume picker: opening a past session in the TUI, in the panel or as a new conversation. Reading a transcript
  is not continuing it, and `serve` publishes live events rather than a stored conversation.
- Forking a session from a historical point, and searching across the archive.
- JSON export and `--json` for the list: the table and the document are what a developer reads; a machine format is
  the next slice, with the search that needs it.
- Deleting or rotating the archive. The files are the developer's; nothing here prunes them.

## Evidence

- `SessionArchiveTests` (6 cases) in the main suite: an empty workspace lists nothing; the newest session comes
  first and carries its first prompt; a long prompt is clipped and flattened; a file that will not parse is skipped
  rather than hiding the rest; a session without a user message still gets a title; and the wire names are pinned —
  `id`, `title`, `messages`, `updatedAtUtc` — because the desktop read empty rows for a build whose binary still
  serialized `Id`, which is the failure that test now prevents.
- `HistoryCommandTests` (8 cases): five over the parser (the three verbs, no id, an unknown verb, two ids) and three
  that run the command against a temp workspace — a list line that names the id, the model and the first prompt; a
  `show` that begins `# <title>` and carries `## you` and `## system (not shown)`; and a missing id that exits 2 and
  prints the folder.
- Run by hand in this repository: `history` lists eleven sessions newest first, `history show <id>` prints one, and a
  bogus id exits 2 with `error: no session 'nope' in …\.sharpcoreagent\sessions.`
- `ServeServerTests` constructs the server with the new delegate, so the endpoint cannot be added without the
  call site being updated.
- The listener's `Host` check, `no-store` and `404` behaviour are unchanged: `/api/sessions` is one more `GET`
  behind the same guard, which is what makes it safe to expose on loopback.
