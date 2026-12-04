# Fischer Connectors - Part Description Generator

A Windows desktop app that helps engineers write **consistent part descriptions**
for Windchill. Each Windchill part has two attributes:

- **`Article_Name`** - the general classification, picked from a fixed dropdown.
- **`Article_Name_Compl`** - a free-text description. **This app builds it.**

The engineer picks an Article_Name and their own name, clicks **Next**, and gets
one entry box per description variable (e.g. `TYPE`, `OD`, `ID`). As they type,
the finished description updates live above the boxes. Required variables that
are still empty show as red `[PLACEHOLDERS]` and keep **Save and Copy
Description** greyed out; optional variables left blank simply disappear from the
description. **Save and Copy Description** puts the text on the clipboard and
records it in a **History** tab backed by a SQLite database file. A **Master
override** checkbox gives full free-text control when the generated format does
not fit the part.

Built with C# / WinForms and SQLite, in the same style as the Tooling Part Number
Generator (Fischer branding, flat card layout, navy/red outlines, self-contained
build). Ships as a self-contained folder: **no .NET, no SQLite, nothing else needs
to be installed on the Windows PC that runs it.**

## The three tabs

- **Generate Description** - the two-step flow above. Step 1 is Article_Name +
  Engineer Name; step 2 shows the live description, the format, the entry boxes
  (each with the help text from your list), and examples.
- **History** - every saved description, newest first. Filter by Article_Name and
  by engineer (two independent checklists with Select All / Clear All, combined
  with AND), search the text, and copy any past description again.
- **Article Names** - a read-only view of the whole list (Enabled / Disabled /
  All), including each format and your comments, plus the **Data check** (see
  below) when the list has mistakes in it.

## Running it (no install required)

1. Get the `dist/win-x64` folder - download it from GitHub Actions (see below) or
   build it yourself.
2. Copy the whole folder to the Windows PC (a shared network drive works if
   several engineers should share one History).
3. Double-click **`DescriptionGenerator.exe`**.

```
dist/win-x64/
  DescriptionGenerator.exe   <- double-click this to launch the app
  data/                      <- the files you edit (see below)
    article_names.xlsx
    engineers.txt
  app/                       <- the app + its runtime DLLs + DescriptionHistory.db;
                                ignore this folder
```

The root `DescriptionGenerator.exe` is a genuine, tiny apphost that loads its
managed code from `app\DescriptionGenerator.dll`; see
`tools/AppHostRewriter/Program.cs` for how and why.

## Getting a build without installing anything

Every push triggers a GitHub Actions workflow
(`.github/workflows/build-windows.yml`) that tests and compiles the app on GitHub's
servers:

1. Open the **Actions** tab on GitHub.
2. Open the latest successful **Build Windows App** run (or **Run workflow**).
3. Download the **DescriptionGenerator-win-x64** artifact and unzip it on any
   Windows PC.

> The workflow is adapted from the one used by the Part Number Generator. Its
> first run on this repository (tests, publish, launcher assembly and artifact
> upload) completed successfully.

## Editing the Article_Name list (the important part)

Everything the app knows about Article_Names lives in **one Excel file**:
`data/article_names.xlsx`. Edit it in Excel, save, and the app picks the change up
- **no rebuild required**. The app re-reads the file each time it starts, each
time an engineer returns to the first screen, when the window is re-focused on
the first screen, and when **Reload list** is clicked. (It never re-reads in the
middle of a description, so an engineer's work is not wiped.) You can leave the
workbook open in Excel while engineers use the app; the app reads the last saved
copy.

The workbook has three sheets. The first one, **README**, repeats the rules below
inside the file itself.

### Sheet `Articles` - one row per Article_Name (or per variant)

| Column | Meaning |
| --- | --- |
| `Article_Name` | The Windchill Article_Name, exactly as in the Windchill dropdown. |
| `Enabled` | `Enabled` or `Disabled`. Only Enabled rows appear in the app's dropdown. (`TRUE/FALSE`, `Yes/No`, `1/0` also work.) |
| `Variant` | Blank for a normal article - see **Variants** below. |
| `Description_Format` | The format, written as described under **Format notation**. `TBD`, `N/A` or blank = "no format yet"; the engineer must use Master Override. |
| `Examples` | Optional. One example per line (Alt+Enter in the cell). |
| `Comments` | Optional notes for you. Shown on the Article Names tab only. |

### Sheet `Variables` - one row per variable, per Article_Name

| Column | Meaning |
| --- | --- |
| `Article_Name` | Must match the Articles sheet. |
| `Variable` | The name as written inside the brackets, **without** the `OPT.` prefix. Case is ignored. |
| `Description` | Help text shown under that variable's entry box. |

### Format notation

Same notation as the original list:

- `[TYPE]` - a **required** variable; the engineer must fill it in.
- `[OPT. MISC]` - an **optional** variable; if left blank it is dropped.
- Anything outside brackets is **fixed text**, always included
  (e.g. `[INTERFACE A] TO [INTERFACE B]` always contains the word `TO`).

The app joins everything with single spaces and removes the gap a blank optional
variable would leave.

### Variants

When one Article_Name needs different formats depending on a choice (for example
`CABLE SHUTOFF` with CLASS: STANDARD / MODIFIED / CUSTOM, or `CRIMP DIE` designed
by Fischer vs. externally), add **one row per choice** on the Articles sheet with
the same `Article_Name`, a different `Variant` label, and its own
`Description_Format`. The engineer picks the variant first and then sees only that
format's boxes. The Variables sheet is shared by Article_Name.

### Adding or changing an Article_Name

1. Add or edit its row on the **Articles** sheet.
2. Add one **Variables** row for each `[variable]` in its format.
3. Set **Enabled**.
4. Save.

### Data check

If a saved change has a mistake (a variable with no description, a bracket that is
not closed, an Enabled article with no format, duplicate rows, ...), the app still
loads everything it can, shows an amber notice on the Generate tab, and lists each
problem on the **Article Names** tab under **Data check**. Problems are only
reported for **Enabled** rows, so unfinished Disabled rows never nag you. If the
file cannot be read at all (for example it is mid-save or corrupted), the app
keeps using the last good copy and says so.

### Master override

The **Master override** checkbox switches the preview into a plain text box that
the engineer types into directly; the entry boxes are switched off. Turning it on
starts from whatever has been built so far, so an engineer can tweak rather than
retype. It is turned on automatically (and locked) for an Enabled Article_Name
that has no usable format yet. Descriptions saved this way are marked
**Override = Yes** in History.

## Engineer names

`data/engineers.txt` - one name per line, `#` starts a comment, blank lines are
ignored. **The file ships with 8 sample names - replace them with your real list.**
Edit in Notepad and save; no rebuild.

## What gets copied, and the History database

**Save and Copy Description** copies **only the `Article_Name_Compl` text** - the
exact string to paste into the Windchill free-text field. It does not include the
Article_Name, since that is chosen from Windchill's own dropdown. (The preview
shows both so the engineer sees the whole picture.) The **Copy** button on the
green "Saved" banner copies it again.

Every save is written to `DescriptionHistory.db`, a standard SQLite file created
inside `app/` on first run. Table `Descriptions`:

| Column | Meaning |
| --- | --- |
| `Id` | Auto number. |
| `ArticleName` | The Article_Name chosen. |
| `Variant` | The variant label, blank if none. |
| `Description` | The saved Art_Name_Compl text. |
| `EngineerName` | Who saved it. |
| `CreatedAtUtc` | ISO-8601 UTC timestamp. |
| `IsOverride` | 1 if Master Override was used, else 0. |

The description is saved first; it is only copied once the save has succeeded, and
the banner says what actually happened. To inspect the file directly, any SQLite
viewer works (e.g. [DB Browser for SQLite](https://sqlitebrowser.org/)).

## Rebuilding from source locally

Only needed if you would rather not use GitHub Actions; editing the data files
never requires it. Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
on the machine doing the build (not the one running the app). `global.json` pins
every `dotnet` command here to an 8.0.x SDK.

```
./publish.sh          # Linux/macOS/WSL/Git Bash
publish.bat           # Windows
```

Either produces the `dist/win-x64/` layout above. To compile and run the tests:

```
dotnet build
dotnet test tests/DescriptionGenerator.Core.Tests/DescriptionGenerator.Core.Tests.csproj
```

## Project structure

```
src/DescriptionGenerator.Core/   Class library, no UI dependency: reading the xlsx,
                                  parsing formats, building descriptions, SQLite history
src/DescriptionGenerator.App/    WinForms UI (MainForm, GenerateView, HistoryView,
                                  ArticlesView, Theme, UiKit)
tests/DescriptionGenerator.Core.Tests/  xUnit tests, including one that loads the real
                                  shipped data/article_names.xlsx
tools/AppHostRewriter/           Build-time tool: generates the root DescriptionGenerator.exe
tools/convert_article_list.py    One-time migration from the original
                                  Art_Name_Compl_List spreadsheet to data/article_names.xlsx
data/                            Editable article_names.xlsx and engineers.txt
assets/                          Logo and icon (see assets/README.md)
publish.sh / publish.bat         Build a self-contained Windows release
.github/workflows/               CI: tests and builds on every push
```

## About the shipped list

`data/article_names.xlsx` was converted from the original `Art_Name_Compl_List`
spreadsheet with `tools/convert_article_list.py`: 126 Article_Names, of which 19
are Enabled (22 format rows, because `CABLE SHUTOFF` and `CRIMP DIE` use
variants). The conversion refuses to run if an Enabled article has a variable it
cannot map to a description. Wording from the original list was carried over
as-is, so the points below are still in the file for you to decide on.

### Things worth reviewing in the source list

- **HAND TOOL example vs. format.** The format is `[TYPE] [OPT. SUBTYPE]
  [OPT. DRIVE/SIZE] [OPT. MISC]`, and the example `HAND TOOL SCREWDRIVER PHILIPS
  NO.2` follows it, but `HAND TOOL NEEDLE-NOSE PLIERS 6 in` has the subtype
  (NEEDLE-NOSE) before the type (PLIERS). Either the example or the format is
  out of step.
- **Help-text wording copied verbatim from the original:** the `HAND TOOL`
  `SUBTYPE` note says "NEEDLE-NOTE"; the `BASE` `CUSTOM` note says "BRACKET" and
  the `ENCLOSURE` `CUSTOM` note says "COVER" (apparently copied from other
  articles); the `WIRE` variable is spelled `GUAGE`.
- **12 proposed additions** (CABLE, FRAME, GAUGE, MOTOR, PLATE, PROBE, RAIL,
  REFERENCE, SHAFT, SWITCH, THREADED INSERT, WIRE) were in the original list but
  not in the current Windchill dropdown. They are kept **Disabled**, with
  "PROPOSED ADDITION - NOT IN CURRENT WINDCHILL LIST." in Comments.
- **"Incomplete" markers.** Where the original marked a format as incomplete
  (for example CAVITY INSERT and CONNECTOR SHUTOFF), that was moved into
  Comments; the format itself was left as written.
- **Tidying done during conversion:** a duplicated TEST FIXTURE entry was merged
  into one row, and a stray double space in a name was collapsed.
- `CABLE SHUTOFF`'s `CLASS` variable became the **variant picker** (STANDARD /
  MODIFIED / CUSTOM) rather than a text box, with the `STD` / `MOD` / `CUS` text
  fixed in each variant's format.

## A note on how this was tested

This project was built in a Linux sandbox with no Windows machine available, so it
has **not** been run on real Windows. What was done instead:

- The app compiles with zero warnings/errors against the real WinForms reference
  assemblies.
- The Core library has an xUnit suite (133 tests, all passing) covering the format
  parser and renderer, the data-file loader and its Data check, the draft state
  (required/optional/variants/override), engineer-file handling, the history
  database, and a test that loads the real shipped workbook and checks that it is
  clean and that a set of example descriptions from the original sheet render
  exactly.
- The published `dist/win-x64` build was run under Wine (a Windows compatibility
  layer, not genuine Windows) with a virtual display, and driven end to end with
  scripted mouse/keyboard input while screenshotting each step: dropdowns, the
  variant picker (`CABLE SHUTOFF`), live substitution as values are typed,
  required/optional behaviour, the Save button enabling only when required boxes
  are filled, Save and Copy (the clipboard contents were read back and matched
  exactly), the History tab and its rows, Master Override (saved with
  `IsOverride = 1`, confirmed by reading the SQLite file with an independent tool),
  and live reload (the workbook was edited while the app was running; the new
  Article_Name, the updated count, and the Data check message appeared without a
  restart). The screenshots caught real layout problems that were then fixed:
  too little vertical room for the entry boxes at the default window size
  (taller default window, tighter spacing, and the window is now clamped to the
  screen's usable area so it can never open larger than the display), truncated
  timestamp/Override/Variant columns, and unpadded Data check text.
- Not verified: behaviour on real Windows (fonts, High-DPI scaling, the system
  clipboard), opening the generated `.xlsx` in real Microsoft Excel (it was
  written with openpyxl and read back with ExcelDataReader, not opened in Excel).
  (The GitHub Actions build, which runs the tests and produces the artifact on a
  clean machine, passed.)

Please do a quick smoke test on a real Windows PC before relying on it: launch
`DescriptionGenerator.exe`; generate a description for an article with optional
variables and one with variants (`CABLE SHUTOFF`); paste the clipboard into
Notepad; try Master Override; open **History**; then open
`data/article_names.xlsx` in Excel, make an edit, save, and confirm the app picks
it up.
