# Contract — the key map

Every chord the terminal binds, the action it names, and the file a developer edits to change it.

**Implementation**: `src/SharpCoreAgent.Cli/Tui/KeyMap.cs` (bindings, `Parse`, chord grammar),
`Tui/TerminalKey.cs` (decoding), `Tui/TuiKeyMapFile.cs` (the settings file).

## The default bindings

| Chord | Action | What it does |
|---|---|---|
| `Enter` | `Send` | submit the composer |
| `Shift+Enter`, `Ctrl+Enter`, `Alt+Enter` | `Newline` | insert a line break instead of sending |
| `Tab` | `ToggleMode` | plan ⇄ act |
| `Shift+Tab` | `ToggleAutoApprove` | cycle the approval mode |
| `Escape` | `Dismiss` | close the topmost dialog; clear the composer when none is open |
| `Ctrl+C` | `Abort` | stop the running turn, keep the session |
| `Ctrl+D` | `Exit` | leave, but only when the composer is empty |
| `Ctrl+L` | `Clear` | clear the transcript view |
| `Ctrl+K` | `Palette` | the command palette, which is the same list `/help` prints |
| `Ctrl+R` | `History` | search the input history |
| `Ctrl+O` | `Expand` | expand or collapse a folded block |
| `Ctrl+Y` | `Copy` | copy the focused block to the clipboard |
| `Up`, `Down` | `ScrollUp`, `ScrollDown` | scroll the transcript |
| `PageUp`, `PageDown` | `PageUp`, `PageDown` | scroll a page |
| `F1` | `Help` | the help dialog |

`Ctrl+C` is a deliberate separation: it aborts work and never exits. `Ctrl+D` exits only on an empty composer,
so a half-typed request cannot be lost to a reflex.

## Chord grammar

A chord is modifiers and a key, joined by `+`, in any order for the modifiers and case-insensitively:
`Ctrl+Shift+K`, `shift+ctrl+k` and `Ctrl+K+Shift` are the same binding. `KeyMap.TryParseChord` returns the
canonical form, which is what the settings file stores and what `Resolve` compares against — so a chord that
is written three ways cannot bind three times.

`KeyMap.TryParseAction` maps a name to a `TuiCommand` case-insensitively; `KeyMap.Parse` reads
`IEnumerable<KeyValuePair<string, string>>` overrides and reports every bad chord and every unknown action in
an `errors` list rather than stopping at the first one, because a settings file with three typos should produce
three messages.

## The settings file

`TuiKeyMapFile` reads the `keymap` object out of the settings document — the same file `config set` writes:

```json
{
  "keymap": {
    "Ctrl+J": "Newline",
    "Ctrl+Q": "Exit",
    "Ctrl+K": "clear"
  }
}
```

Rules:

- **An override replaces one action's chord**, it does not add a second binding for the action. The previous
  chord stops working — that is how a developer gets `Ctrl+J` back for their terminal.
- **An unknown action is refused by name**, never silently ignored, and the refusal lists what is valid.
- **A missing or empty `keymap` object means the defaults**, not an empty map. The defaults are the contract;
  a file that says nothing about keys gets all of them.
- **The file is read once at startup**, so a mid-session edit takes effect on the next run — the alternative
  is re-parsing a file on every keystroke.

## What a new surface must keep

The action names (`Send`, `Newline`, `ToggleMode`, `ToggleAutoApprove`, `Abort`, `Dismiss`, `Exit`, `Clear`,
`Palette`, `History`, `Expand`, `Copy`, `ScrollUp`, `ScrollDown`, `PageUp`, `PageDown`, `Help`) are the
vocabulary, and a web UI maps its own keys onto the same names. The chord table above is the terminal's
default answer, not the vocabulary itself.
