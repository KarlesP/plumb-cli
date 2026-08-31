# TUI libraries for .NET

`plumb` uses **Terminal.Gui v2**. This records the alternatives and why they were not chosen, so the
question does not get reopened from scratch.

## The honest answer about ratatui

**Nothing in .NET is architecturally like ratatui.** The difference is not features, it is the
rendering model:

| | ratatui | every mature .NET option |
|---|---|---|
| Model | immediate mode | retained mode |
| A frame is | rebuilt from application state, every draw | a widget tree that persists and is mutated |
| Scroll offset, selection, filter text | your state, explicitly | the widget's state |
| Consequence | more bookkeeping, no sync problem | less bookkeeping, two sources of truth |

Immediate mode is why the ratatui plan called the doctor matrix *easier* there — a grid of cells is
just a table rebuilt from the probe result, with no widget tree to keep in step. In .NET you get a
`TableView` you have to update.

There is no immediate-mode .NET terminal framework worth depending on. Anyone who wants that model
in .NET ends up writing it. That is not a reason to switch languages, but it is worth knowing the
gap is real rather than assuming a drop-in equivalent exists.

## The options

| Library | Model | Fits | Against |
|---|---|---|---|
| **Terminal.Gui v2** ← in use | retained widget toolkit | full app model: event loop, focus, key routing, resize, `FakeDriver` for headless tests | verbose layout; v2 API still settling |
| **Consolonia** | retained, Avalonia on the console | XAML, data binding, templating, MVVM. Best fit for a team already doing Avalonia or WPF | pulls the whole Avalonia stack in for a CLI; heavy for five screens |
| **SharpConsoleUI** | retained, per-window buffers | per-cell RGBA compositing, pre/post paint hooks for blur and glow | young, small community. Effects are not what a variable-group table needs |
| **Spectre.Console** | none — writes to stdout | tables, panels, prompts, markup, 24-bit colour. Excellent at one-shot output | **no application model**: no event loop, no focus, no resize handling. What `the prior toolset` used, and why its search results could not be scrolled or filtered |

## Why Terminal.Gui stays

1. **It is already working.** `SearchScreen` and `ConfirmReplace` exist, and `TuiScreenTests` drives
   them through `FakeDriver` with no terminal — that headless-test story is the single strongest
   practical argument, and it is not something the alternatives match today.
2. **The remaining TUI work is F7**, near the end of the plan. Swapping the framework now would
   rewrite two screens to build the other three, and the three unbuilt ones are the reason to choose
   a framework at all. Decide once they are specified, not before.
3. **Spectre is not a competitor here, and is not excluded.** It solves one-shot rendering, which is
   what `OutputWriter` already does by hand. If the headless renderers ever want colour or nested
   tables, Spectre can be added for that without touching the TUI — the two coexist.

## How the bet turned out

The doctor matrix was named as the screen that would test this choice: a grid rebuilt from a probe
result is what immediate mode handles best and a retained widget tree handles worst.

It was fine, for a reason worth recording. **The probe result never changes while the screen is
open.** The table is built once from an immutable list and only the detail pane reacts to selection,
so there is no synchronisation problem to have. Retained mode costs nothing when the model is
immutable.

That is a narrower result than "Terminal.Gui is fine for matrices". A live-updating probe — a deep
run reporting endpoints as they complete — would put the table back in the position where it has to
be told what changed, and that is the case the trigger below is really about.

## When to revisit

- The doctor matrix starts updating live rather than being built once from a finished result. That
  is the case the retained tree actually handles badly; a static grid, as built, is not.
- Terminal.Gui v2's API churns enough to cost more than a migration would.
- The TUI grows past five screens and starts wanting real data binding — that is Consolonia's case.

Do not revisit because a newer library appeared. A working dependency with a headless test story is
worth more than a better one without.

## Sources

- [Terminal.Gui](https://github.com/gui-cs/Terminal.Gui)
- [Consolonia](https://github.com/Consolonia/Consolonia)
- [SharpConsoleUI, and its comparison of the field](https://nickprotop.github.io/ConsoleEx/docfx/_site/COMPARISON.html)
- [Spectre.Console](https://github.com/spectreconsole)
