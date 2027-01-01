# A350Capture

Saves what the iniBuilds A350's displays draw, as the test fixtures the readers are tested on
(`tests/MSFSBlindAssist.Tests/A350/Fixtures`), and says what Blind Assist reads of a saved one. For contributors who have the aircraft.

It only reads. It never writes to the simulator, presses nothing, and does not need Blind Assist to run. It works at below-normal
priority and does nothing between two readings.

## What it needs

- The display component (three DLLs in a folder `a350-display`). It is not in this repository. Put a copy at the repository root
  before building (git ignores it; never commit it), or name an installed Blind Assist's folder with `--component`.
- For `list`, `save`, `all` and `watch`: MSFS 2024 with the iniBuilds A350 2.0.0 loaded. `read` and `gaps` need neither the
  simulator nor the component.

## Build

It is not in the solution, so build it on its own, from the repository root:

    dotnet build tools/A350Capture/A350Capture.csproj -c Debug -p:Platform=x64

The program is then `tools/A350Capture/bin/x64/Debug/net10.0-windows/A350Capture.exe`.

## Commands

| Command | What it does |
|---|---|
| `list` | The six display units with their state and displays, what draws and what is dark, and whether the component's own check finds its reading against the A350's variables wrong |
| `save NAME WHAT [SIDE]` | One capture, `v2_NAME.json` |
| `all PREFIX` | Every unit and gauge at once, one file each, and the units' states. Dark ones are named, not saved |
| `watch SECONDS PREFIX [EVERYms]` | Reads every second (or every so many ms, 250 at least) and writes a file when something new shows |
| `read FILE` | What Blind Assist says of a saved capture |
| `gaps FILE...` | The texts and shapes of a capture that no line rests on |

`WHAT` is a display (`PFD`, `ND`, `MFD`, `EWD`, `SD`), a unit (`unit_center_upper`, `inner_left` ...) or a gauge (`FCU`, `HUD`, `ISIS`,
`RMP`, `BAT`, `SFD`, `SND`). `SIDE` is `cpt` or `fo`, and `1`, `2` or `3` for an RMP. For a display, the whole unit showing it is saved, as
the fixtures are. Any other gauge can be tried as `NAME#n`, n being its place (0 is the first).

`--out FOLDER` says where the files go; without it, `%TEMP%\a350-capture`. A file that exists is never overwritten.

Examples:

    A350Capture save tcas_ra PFD cpt
    A350Capture all gate
    A350Capture watch 7200 flight1 500

### What a watch keeps

Beside the captures it writes `index_PREFIX.tsv`: the time (UTC), the file, the source and what changed. A file is written when a source's
words, colors, shapes or controls are ones it has not shown together before, so a warning that lasts a second is kept if a reading falls
in it. A number that counts, a tape that rolls and a needle that moves are not news. A dark screen writes nothing.

It stops at 400 files or 200 MB. After 60 files one source writes only what is new in red or amber. `--max-files`, `--max-mb` and
`--max-per-source` change that; for a power-up, `--max-per-source 200` is sensible. It waits when the aircraft is not there and goes on
when it is back. Ctrl+C ends it.

### What gaps can and cannot see

It takes each text and shape out of the capture in turn and reads the capture again. If no line changes, nothing rests on it. So:

- Much of the list is right to be there: scale marks, tape figures, frames, a label whose value is read under another name.
- It cannot tell a line that is wrong from one that is right, only that something was used.
- A thing drawn twice, or one of two that each suffice, is listed though it is read: taking out one changes nothing.
- It does not know what a shape means. A new symbol shows as a shape of a color and size at a place.
- What the app says from the aircraft's variables, not the draw, is not in a capture. An SD page the draw does not name is not read here.
- A dark screen, and a display no reader exists for, is not compared.

## Privacy: check a capture before you commit it

A capture holds every text on the screen. An MFD, a mailbox, a PFD or an ND can show a flight number, a route, a name or an account's ID.
The tool does not remove them. Before committing a file:

1. Run `read` and `gaps` on it, or open the file, and look at every text.
2. Take the capture again with an invented flight number, or replace the text in the file with one of the same length.
3. Check the index too: `what changed` quotes texts.

## From a capture to a fixture

1. Copy the file to `tests/MSFSBlindAssist.Tests/A350/Fixtures`. Its name must start with `v2_` (`A350NoOldVersionTests`).
2. A capture named `v2_mfd_...` needs its two screen files: run the tests of `A350MfdScreenFixtureTests` once with the environment
   variable `MSFSBA_WRITE_SCREENS=1`, and read what they wrote before you commit it.
3. Add a test that says what the capture must read as.

The part that needs no simulator is in `Logic/` and is tested by `A350CaptureToolTests`.
