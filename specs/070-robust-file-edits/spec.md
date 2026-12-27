# Feature Specification: Robust file edits

**Feature**: `070-robust-file-edits`
**Status**: slice 1 (diagnosis) and slice 2 (syntax gate) implemented 2026-12-22; fuzzy auto-apply declined on purpose

## What already exists (2026-12-21, before this round)

`replace_in_file` is already a search/replace editor rather than a diff applier, and the parts of the brief that matter
most were there before the brief was written:

- **Fragments, not unified diffs.** `find`/`replace` for one fragment, `edits[]` for up to twenty applied in order, all
  in one call — so a three-line change costs one round trip and the model never re-types the file it did not change.
- **A matching ladder** (`FragmentFinder`, `src/SharpCoreAgent.Domain/Text/`): verbatim, then the file's line endings,
  then ignoring trailing whitespace, then ignoring the block's indentation. `FragmentMatchKind` reports which rung was
  needed, and the summary and the approval preview both say so.
- **Ambiguity is refused, not guessed.** A fragment that matches more than once without `all=true` fails with the count
  and the instruction to include more context. The type's own remark is the design rule: *"tolerance is about
  whitespace, never about guessing which occurrence was meant."*
- **All-or-nothing writes.** Every fragment is matched against the text the previous one produced; the file is written
  once, through a temporary file in the same directory and a move. A failed second block leaves the file untouched.
- **A checkpoint before the write**, so `undo` can restore it.

## What this round adds

- **FR-001: a failed match says where the closest thing is.** When a fragment cannot be found, the answer names the most
  similar window of lines in the file, with its line number and a similarity ratio, instead of only saying "read the
  file". A model that miscounted a blank line or dropped a using directive gets something it can correct in one turn.
  `FragmentFinder.Nearest` is the search; it runs only on the failure path, so a successful edit pays nothing for it.
- **FR-002: an edit may not leave a C# file unparsable.** Before writing, the tool parses the original and the edited
  text with Roslyn (`CSharpSyntaxTree.ParseText`) and compares syntax errors. If the edit *adds* errors — a missing
  brace, an unterminated string — the call is refused with the diagnostics (`line 41 · CS1513 · } expected`), and the
  file is left exactly as it was. An edit that keeps the file parseable, or a file that was already broken and stays
  equally broken, is written as before.
- **FR-003: only new errors block.** The comparison is a multiset of `(id, message)` per parse, so a file with two
  existing `CS1513`s that gains a third reports one new error and a file with two that gains none is written. Refusing on
  *any* error would make a workspace with a deliberately-broken file un-editable.
- **FR-004: the gate is syntax, not semantics.** Renaming a method in one file while another still calls it is a
  compile error and not a syntax error, so it passes: the tool must not pretend to be a compiler, and a semantic gate
  would refuse every rename split across two calls.

## Decisions against the brief

- **Fuzzy matching does not auto-apply, at any threshold.** The brief proposes a Levenshtein match at ≥ 0.90 as a last
  resort. Applied to source code that is exactly the failure this tool exists to prevent: two `if` blocks differing by
  one identifier are 0.95 similar, and writing into the wrong one is silent corruption that the file's syntax gate
  cannot see either. The same similarity search runs instead as *diagnosis* (FR-001): it tells the model where the
  difference is and lets it decide, which keeps the documented rule that tolerance is about whitespace and never about
  guessing.
- **No full-file fallback threshold inside the tool.** The brief suggests `write_file` under ~150 lines; that stays the
  model's choice rather than a rule the tool applies, because "this file is small" says nothing about whether the model
  has read it.
- **XML blocks instead of JSON were considered and dropped.** The tool-call arguments are produced by the provider's
  function-calling layer, so a hand-rolled envelope would be a second parser for the same problem; `find`/`replace`
  already avoids the escaping hazard, because the content travels as one JSON string that the serializer escapes once.

## Non-goals

- A semantic (type-checked) gate, whole-project diagnostics, or auto-fix. Roslyn's compilation needs reference
  assemblies and a project model, and a tool that refuses edits because an unrelated file does not compile is a tool
  nobody can use.
- Gating `write_file` with the same syntax check. It is the same idea and a separate call site; the spec says so rather
  than leaving it to be discovered.
- Editing binary files, or files whose language this build cannot parse.

## Evidence

- `FragmentDiagnosisTests` (5 cases) in the main suite: a block that is merely indented differently scores 1.0 at the
  line where the code starts; a fragment with one hallucinated line is still pointed at, with the real line and the
  numbered excerpt; line numbers are one-based and appear in the excerpt; a fragment from another codebase reports
  nothing at all; an empty file and an empty fragment have no closest place.
- `ReplaceInFileGuardsTests` (5 cases) through the real tool: a miss names `line 7`, a percentage and the excerpt; a
  replacement that drops a closing brace is refused with `CS…` in the message and the file is byte-identical afterwards;
  an edit that keeps the file parseable is written; a file that was already broken stays editable, because only new
  errors count; `.txt` is never parsed as C#.
- Two constants carry the diagnosis and both say why in the source: 0.60 is the lowest average worth reporting (this is
  a pointer, not an edit), and 0.50 is the score a line needs before the next fragment line starts looking after it.
- The first implementation scored a fixed-size window and failed its own test: a three-line fragment with one extra
  line cannot align at all, so the two lines that *were* right scored nothing. The greedy per-line pass replaced it, and
  that failure is recorded here because it is the whole argument for the shape.
- Suite: **2 479 total, 2 476 passed, 3 deliberate skips, 0 failed** (2 468 before this round). Domain, Infrastructure and
  the test project build at 0 warnings, which includes the Roslyn package arriving in Infrastructure and the six
  `PublicAPI.Unshipped.txt` lines the new public types need.
- Roslyn is referenced as `Microsoft.CodeAnalysis.CSharp` (5.9.0, the same version as the Workspaces package the C#
  front end already uses), not Workspaces: the gate parses, and nothing here needs a project system or a solution.

