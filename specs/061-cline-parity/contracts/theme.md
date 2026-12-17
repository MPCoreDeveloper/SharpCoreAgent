# Contract — themes and colour

The tokens a palette must fill, the eleven palettes that ship, the contrast floors a test enforces, and how a
hex colour becomes a sequence a 16-colour terminal can print.

**Implementation**: `src/SharpCoreAgent.Cli/Tui/Theme.cs` (the token records), `ThemeCatalog.cs` (the
palettes), `ThemeResolution.cs` (`auto`), `ColorQuantizer.cs` (depth and SGR), `Oklab.cs` / `Rgb.cs` (math),
`tests/SharpCoreAgent.Tests/Tui/ThemeTests.cs` (the floors).

## The tokens

A `Theme` is a record with a fixed shape; every palette fills all of it. There is no "optional colour": a
renderer asks for a token and gets one.

| Group | Members | Used for |
|---|---|---|
| Identity | `Id`, `Label`, `Variant` (`Dark`/`Light`), `Background?` | `--theme <id>`, the theme picker, `auto` |
| Surfaces | `Surface`, `Raised` | the page and the one raised panel a dialog draws on |
| Text | `Text` | body text and prompts |
| Accents | `Act`, `Plan`, `Success`, `Error`, `Warning`, `Muted` | mode indicator, outcomes, dimmed metadata |
| Syntax | `Keyword`, `Type`, `StringLiteral`, `Number`, `Comment`, `Function`, `Property`, `Punctuation` | the highlighter |
| Diff | `AddedBackground`, `RemovedBackground`, `AddedSign`, `RemovedSign`, `LineNumber` | the diff renderer |

`Selection` is `Accents.Act`, and `TextOnSelection` is black or white — whichever measures better against it —
so a theme cannot ship an unreadable selection.

`Background` is `null` for the two Cline palettes on purpose: they do not repaint the terminal's own
background, they only colour what they draw. A palette that does set it gets it painted on entry and restored
on exit.

## The eleven palettes

| Id | Label | Variant |
|---|---|---|
| `auto` | Auto | resolved from the terminal's reported background |
| `dark` | Cline Dark | dark |
| `light` | Cline Light | light |
| `tokyo-night` | Tokyo Night | dark |
| `gruvbox-dark` | Gruvbox Dark | dark |
| `nord` | Nord | dark |
| `dracula` | Dracula | dark |
| `catppuccin-mocha` | Catppuccin Mocha | dark |
| `one-dark` | One Dark | dark |
| `solarized-dark` | Solarized Dark | dark |
| `solarized-light` | Solarized Light | light |

`ThemeCatalog.Find` falls back to `auto` for an unknown id rather than failing a session; `--theme` on the
command line refuses a typo instead, because a developer who typed `--theme nordd` wants to know.

## The contrast floors

Asserted for every palette by `ThemeTests`, not reviewed by eye:

- **Body text on surface ≥ 4.5:1** (WCAG AA for body text).
- **Every accent and every syntax token on surface ≥ 3:1** (the large-text / non-text floor).
- **Selection text on `Selection` ≥ 4.5:1.**

Solarized Light is the palette that makes this real: its canonical body colour (`#657b83`) measures 4.13:1 on
its own parchment background, so it ships `#586e75` — the same family one step darker — and the test records
why.

## Capability mapping

`ColorQuantizer.Detect(colorTerm, term)` answers the depth: `COLORTERM` containing `truecolor` or `24bit` is
`TrueColor`; `TERM` containing `256` is `Ansi256`; anything else is `Ansi16`. `Foreground`/`Background` turn an
`Rgb` into SGR parameters at that depth — `38;2;r;g;b`, `38;5;n`, or the nearest of the sixteen — and
`ToAnsi16`/`ToAnsi256` are the quantisers: the sixteen are chosen by squared RGB distance, and 256 is
chosen between the closest entry of the 6x6x6 cube and the closest grey ramp step. That is what runs today - `Oklab` exists and serves the contrast maths, not the quantisers - and moving them onto it is a change with a measurement behind it, not a tidy-up.

**Degradation never carries meaning.** Plan vs act, running vs paused, approved vs denied are each a glyph or
a word in every mode; colour is the second signal, never the only one. `NO_COLOR`, `TERM=dumb` and
`--color never` therefore lose hue and nothing else. The rule is the contract; the sweep that proves it - an assertion that no `ESC` byte survives in any of those modes - is T054, now closed with 14 cases - and sweeping it found that `--plain` kept the terminal's palette, so `SurfaceSelection.PaletteFor` now forces the uncoloured one.
