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
records it in a **History** tab backed by a SQLite database file. An **Override
Text** checkbox, right under the description field, gives full free-text control
when the generated format does not fit the part.

Built with C# / WinForms and SQLite, in the same style as the Tooling Part Number
Generator (Fischer branding, flat card layout, navy/red outlines, self-contained
build). Ships as a self-contained folder: **no .NET, no SQLite, nothing else needs
to be installed on the Windows PC that runs it.**

## The three tabs

- **Generate Description** - the two-step flow above. Step 1 is Article_Name +
  Engineer Name; step 2 shows the live description, the format, the entry boxes
  (each with the help text from your list; Tab moves to the next box), and the
  **Examples** - the ones written in your list, followed by the descriptions
  engineers have already saved for that Article_Name (see **Examples and saved
  history** below).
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

The workbook has four sheets: **README** (repeats the rules below inside the file
itself), **Articles**, **Variables** and **Lists**.

### Sheet `Articles` - one row per Article_Name (or per variant)

| Column | Meaning |
| --- | --- |
| `Article_Name` | The Windchill Article_Name, exactly as in the Windchill dropdown. |
| `Enabled` | `Enabled` or `Disabled`. Only Enabled rows appear in the app's dropdown. (`TRUE/FALSE`, `Yes/No`, `1/0` also work.) |
| `Variant` | Blank for a normal article - see **Variants** below. |
| `Description_Format` | The format, written as described under **Format notation**. `TBD`, `N/A` or blank = "no format yet"; the engineer must use Override Text. |
| `Examples` | Optional. One example per line (Alt+Enter in the cell). Shown to the engineer ahead of the descriptions already saved in History. |
| `Comments` | Optional notes for you. Shown on the Article Names tab only. |

### Sheet `Variables` - one row per variable, per Article_Name

| Column | Meaning |
| --- | --- |
| `Article_Name` | Must match the Articles sheet. |
| `Variable` | The name as written inside the brackets of the format. Case is ignored. |
| `Required` | A **Yes / No dropdown - the on/off switch for "required".** Yes = the engineer must fill it in before the description can be saved. No = optional: blank is dropped from the description. Change it any time. Left blank, the format's old `[OPT. X]` shorthand decides (see **Format notation**). |
| `Type` | What kind of entry the variable is - a dropdown with four choices (see **Variable types** below): **Text** (a free-text box; also what a blank cell means), **Number** (a number box, with a unit dropdown if `Units` is filled in), **Toggle** (a Yes / No switch that adds a fixed word when it is Yes) or **Dropdown** (a list of ready-made entries). |
| `Units` | Only used when `Type` is Number. The units offered in a dropdown beside the number box, separated by semicolons: `Inch (in); Millimeter (mm)`. The text in the last brackets is what is written after the number, so `1.500` + `Inch (in)` gives `1.500 in`; the first unit is selected by default and an engineer's choice is remembered while they work. Blank = a number box on its own, with no unit of its own; when a format has several numbers and the unit should be written only once, after the last of them, leave `Units` blank and add a separate Dropdown variable for the unit (see **Numbers and units**). |
| `List` | Only used when `Type` is Dropdown. The name of a list on the **Lists** sheet (see below). |
| `Text_If_Yes` | Only used when `Type` is Toggle. The text added to the description when the engineer switches the toggle to Yes - for example `CUS`. Every toggle has its own, so a future toggle can add a different word. |
| `Text_After` | Optional, for Text, Number and Dropdown variables. Text the app writes straight after the variable's value **whenever it has one**, so the engineer never has to type it - for example `OD` on a Number variable gives `.250 OD` (if that variable also has a `Units` dropdown, the unit sits between them: `.250 in OD`). Nothing is written while the variable is blank. Written exactly as it appears in the cell. |
| `Description` | Help text shown under that variable's entry box. |
| `Variant` | Optional, rarely needed. Blank = the row applies to every variant. To make one variant differ, add a second row for the same variable with that variant's label (exactly as on the Articles sheet) and fill in only the cells that differ; blank cells are inherited from the general row. The shipped example: `CABLE SHUTOFF` / `SHUTOFF DIAMETER` is required for STANDARD and MODIFIED but optional for CUSTOM. |

Columns can be in any order and extra columns of your own are ignored; the app
finds them by header name. (A workbook from an earlier version that still has a
`Number_Required` column keeps working: Yes there means `Number` when `Type` is
blank. `Type`, when filled in, always wins.)

### Variable types

Set the `Type` cell of a Variables row to one of these:

| Type | What the engineer sees | What goes into the description |
| --- | --- | --- |
| `Text` (or blank) | A text box. | What was typed. |
| `Number` | A number box (plain digits and an optional decimal point: `1.500`, `.175`), with a unit dropdown from `Units` when that cell is filled in. | The number and, when `Units` is filled in, a space and the chosen unit, e.g. `1.500 in`. With `Units` blank, just the number. |
| `Toggle` | An on/off switch - a pill-shaped track with a round knob that slides right and turns navy - with "No" beside it, or "Yes - adds CUS" when on. **No** by default; click it or press Space to flip it (Tab reaches it, Enter moves on to the next box). | Nothing for No; the `Text_If_Yes` text for Yes, in the position where `[NAME]` sits in the format. |
| `Dropdown` | A drop-down of the entries on the list named in `List`. It starts on a prompt ("Select..." when required, "(none)" when optional) and only listed entries can be chosen. | The chosen entry's text: exactly as it is written on the list or, for an entry written `Shown => written`, the part after the arrow. |

A **Toggle** is always optional - it needs no answer, because No is a complete
answer - so its `Required` cell is ignored (the Data check says so if it is Yes).
In the shipped workbook the nine `CUSTOM` variables (`ADAPTOR`, `BASE`, `BRACKET`,
`CLAMP`, `COVER`, `ENCLOSURE`, `FRAME`, `PLATE`, `SHAFT`) are toggles with
`Text_If_Yes` = `CUS`, so switching them to Yes puts `CUS` into the description.
To make another yes/no variable, set its `Type` to `Toggle` and type the text it
should add in `Text_If_Yes` (the Data check warns if that cell is blank, because
Yes would then add nothing). `Units` on a non-Number row, `Text_If_Yes` on a
non-Toggle row, `List` on a non-Dropdown row and `Text_After` on a Toggle are
ignored and flagged by the Data check, as is an unrecognized `Type` (treated as
Text).

### Sheet `Lists` - the entries of the Dropdown variables

One list per **column**. The list's name is in the first filled-in row; the cells
below it are its entries, one per cell, in the order the engineer sees them. The
shipped sheet looks like this:

| Units | Bearing Type | Hand Tool Type |
| --- | --- | --- |
| Inches => (in) | BALL | SCREWDRIVER |
| Millimeters => (mm) | MOUNTED | HAMMER |
| | ROLLER | PLIERS |
| | SLEEVE | |
| | LINEAR | |

To use a list, set a variable's `Type` to Dropdown and type the list's name in its
`List` cell (the `List` cell offers the names from the top of the Lists sheet; case
and extra spaces do not matter). Several variables can share one list. To add a
list use the next empty column; to add an entry type it in the next empty cell
under the name. Blank cells are skipped, and an entry that is repeated is ignored
(the Data check says so). If the name in `List` is missing, wrong, or the list has
no entries, the variable is shown as an ordinary text box instead, so nobody is
left unable to finish a description, and the Data check tells you why.

**An entry can show one thing and write another.** Type it as `Shown => written`:
the engineer picks `Shown` from the dropdown and the description gets `written`.
That is how the `Units` list works - the engineer picks **Inches** or
**Millimeters**, and `(in)` or `(mm)` goes into the description. The arrow can be
typed as `=>` or `->` (more `=` or `-` before the `>` also works) or as an arrow
character (`→`, `⇒`, `⟶`), with or without spaces around it. Only the first arrow in
a cell counts, so the shown name cannot itself contain one. An entry **without** an
arrow shows and writes the same text (as `BALL` does), so lists written before this
notation existed keep working. Shown names must differ from each other (the first
one wins and the Data check names the repeat); an entry with nothing before its
arrow is skipped, and one with nothing after it is written as it is shown - the
Data check reports both. The text after the arrow is written into the description
exactly as typed (see **Capital letters and length**).

The `Units` list is used by `BEARING` / `UNITS` (see **Numbers and units**). The
other two lists come from the original help text for `BEARING` / `TYPE` and
`HAND TOOL` / `TYPE`, and **no variable uses them yet**: both help texts end in
"ETC.", and a dropdown offers only what is on its list, so whether those variables
should be dropdowns is your call. To switch one on, set its `Type` to `Dropdown`
and its `List` to `Bearing Type` (or `Hand Tool Type`).

### Format notation

- `[TYPE]` - a variable. Whether it is required comes from its `Required` cell.
- Anything outside brackets is **fixed text**, always included
  (e.g. `[INTERFACE A] TO [INTERFACE B]` always contains the word `TO`). It is
  written exactly as you type it in the format (see **Capital letters and
  length**) - the shipped `BEARING` format uses a lowercase `x`: `[TYPE] [OD] x [ID] [UNITS] [MISC]`.
- `[OPT. MISC]` - the original list's shorthand for "optional". It still works,
  but **only when that variable's `Required` cell is blank**; if `Required` says
  Yes or No, the column wins (and the Data check points out a format that says
  `OPT.` while `Required` says Yes). The shipped workbook no longer uses `OPT.`
  at all - every variable has an explicit `Required` value. The app's own format
  line shows each variable as `[X]` or `[OPT. X]` according to what is really in
  effect.

The app joins everything with single spaces and removes the gap a blank optional
variable would leave.

### Adding or removing a variable

The app builds the entry boxes from **both** sheets, so a variable is never
silently lost:

- **Add:** put `[NAME]` in the `Description_Format` where it should appear, and
  add a `NAME` row on the Variables sheet (set `Required` and `Type`, plus `Units`
  for a Number, `List` for a Dropdown, `Text_If_Yes` for a Toggle, and `Text_After`
  if something should follow the value).
- **Remove:** delete `[NAME]` from the format and delete its Variables row.
- A Variables row that **no format places** is still offered, as an optional box
  at the **end** of the description (set `Required` to make it required), and the
  Data check tells you to add `[NAME]` to the format to choose where it goes.
- A `[NAME]` in the format with **no Variables row** still gets a box (required,
  no help text), and the Data check tells you to add the row.

### Variants

When one Article_Name needs different formats depending on a choice (for example
`CABLE SHUTOFF` with CLASS: STANDARD / MODIFIED / CUSTOM, or `CRIMP DIE` designed
by Fischer vs. externally), add **one row per choice** on the Articles sheet with
the same `Article_Name`, a different `Variant` label, and its own
`Description_Format`. The engineer picks the variant first and then sees only that
format's boxes (and only that variant's saved examples). The Variables sheet is
shared by Article_Name; use its `Variant` column only for the per-variant
differences described above.

### Adding or changing an Article_Name

1. Add or edit its row on the **Articles** sheet.
2. Add one **Variables** row for each `[variable]` in its format and set
   `Required` and `Type` (plus `Units` for a Number, `List` for a Dropdown,
   `Text_If_Yes` for a Toggle, and `Text_After` if something should follow the
   value).
3. Set **Enabled**.
4. Save.

### Data check

If a saved change has a mistake (a variable with no description, a bracket that is
not closed, an Enabled article with no format, duplicate rows, a Variables row no
format places, an unknown Variant, a Dropdown whose list is missing or empty, a list
entry with nothing before or after its arrow, ...), the app still loads everything it can,
shows an amber notice on the Generate tab, and lists each problem on the **Article
Names** tab under **Data check**. Problems are only reported for **Enabled**
rows, so unfinished Disabled rows never nag you. If the file cannot be read at all
(for example it is mid-save or corrupted), the app keeps using the last good copy
and says so.

### Override Text

The **Override Text** checkbox sits directly under the `ART_NAME_COMPL` label, next
to the field it changes. Turning it on switches the preview into a plain text box
that the engineer types into directly (its outline turns red); the entry boxes are
switched off. It starts from whatever has been built so far, so an engineer can
tweak rather than retype. It is turned on automatically (and locked) for an
Enabled Article_Name that has no usable format yet. Descriptions saved this way
are marked **Override = Yes** in History.

### Numbers and units

A variable whose `Type` is Number shows a number box. Anything that is not a plain
number is shown in red, with a note under the box, and keeps Save and Copy off until
it is fixed. There are two ways to deal with units, and the shipped workbook uses
both:

**1. A unit dropdown beside each number.** Fill in the variable's `Units`
(`Inch (in); Millimeter (mm)`). The description gets the number joined to the chosen
unit (`1.500 in`, `10 mm`) - inches unless the engineer picks millimeters.
`COIL MANDREL TOOL` / `MANDREL DIAMETER` works this way and gives `0.375 in`.

**2. One unit, written once after the last number.** Leave `Units` blank on the
numbers and add a separate **Dropdown** variable for the unit, placed after them in
the format. `BEARING` is set up like this: its format is
`[TYPE] [OD] x [ID] [UNITS] [MISC]`; `OD` and `ID` are Numbers with no `Units` and
`Text_After` = `OD` / `ID`; and `UNITS` is a required Dropdown that uses the `Units`
list (`Inches => (in)`, `Millimeters => (mm)`). The engineer types `.250` and `.120`,
picks **Inches** (or **Millimeters**) in the UNITS box, and the description reads
`ROLLER .250 OD x .120 ID (in)`. The UNITS box starts on "Select...", so a unit is
never assumed: until one is picked the preview shows a red `[UNITS]` and Save and
Copy stays off. The box sits right after ID, and MISC follows the unit. To give
another article the same treatment, put `[UNITS]` (or any name you like) after its
numbers in the format, add a Variables row for it (`Type` = Dropdown, `List` =
Units) and leave the numbers' `Units` cells blank. For a unit written without
brackets (`.500 x 6.00 in`), add a second list such as `Inches => in`,
`Millimeters => mm` and point that row at it.

Labels such as `OD` come from `Text_After`, so the engineer never types them. Until a
variable has a value its placeholder shows as just `[OD]`; the label appears
together with the value, and a blank optional variable drops its label with it.

### Capital letters and length

- **What the engineer types is written in capitals**: text boxes turn what is
  typed into capitals as it goes, and the preview, the clipboard and the History
  all get the capitalized text. **Text that comes from the workbook is written
  exactly as it appears there**, so the case is yours to decide: a number's unit
  from the `Units` column (`1.500 in`), the fixed text of a format (the `x` in
  `[OD] x [ID]`), a toggle's `Text_If_Yes`, the text a Dropdown entry writes (the `(in)` of
  `Inches => (in)`), and `Text_After`. Everything shipped is already in capitals
  except the units (`in`, `mm`, `(in)`, `(mm)`) and that `x`. Two consequences to be aware of: a unit typed by hand into a free-text
  variable becomes a capital too (`300 X 200 MM`), and the Greek letter `µ` is left
  as it is rather than being turned into `Μ`. In **Override Text**, text that was
  seeded from the entry boxes stays as it was, and anything the engineer types or
  pastes there is capitalized.
- **Length counter.** Beside the format line the app shows
  `Full string: N characters`, where the string is the **Article_Name + one space +
  the Art_Name_Compl as built so far** (blank optional variables, unfilled
  placeholders and anything marked invalid are not counted; with nothing built yet
  it is just the length of the Article_Name). When the full string is **more than
  40 characters** the count turns red and a small red **Over 40 characters** note
  appears next to it (hover it for the explanation). It is a warning only - it
  does not block saving. The 40 is a constant in the code
  (`DescriptionDraft.FullStringWarningLength`), not a setting in the workbook.

### Examples and saved history

The **Examples** card on the Generate screen lists, in order:

1. the examples written on the Articles sheet (for the chosen variant), then
2. **Saved so far for <Article_Name>** - the descriptions already saved in
   History for that Article_Name (and, where there are variants, for the chosen
   variant), newest first, each distinct description listed once, with who saved
   it and when. Descriptions saved with Override Text are marked "custom text".
   At most the newest 100 are shown, and the card says when there are more.

It refreshes when a variant is chosen and right after each save. Nothing needs
configuring - it simply fills up as engineers save descriptions. If the history
database cannot be read, the card says so instead of failing.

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
| `IsOverride` | 1 if Override Text was used, else 0. |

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
                                  parsing formats, building descriptions (incl. the
                                  capitals rule), SQLite history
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

The Variables sheet's newer columns were filled in during conversion, and are
yours to change (all are plain cells; `Required` is a Yes/No dropdown, `Type` a
Text/Number/Toggle/Dropdown dropdown and `List` offers the names on the Lists sheet):

- **`Required`** - set from the original `[OPT. ...]` marks, which were then
  removed from the formats. Every variable has an explicit Yes or No. One
  per-variant difference exists: `CABLE SHUTOFF` / `SHUTOFF DIAMETER` is required
  for STANDARD and MODIFIED but optional for CUSTOM (a second row with `Variant`
  = `CLASS: CUSTOM (CUS)`).
- **`Type` = Number + `Units`** - `Number` with `Inch (in); Millimeter (mm)`
  for the **six single-measurement variables**: `COIL MANDREL TOOL` MANDREL
  DIAMETER and (all currently Disabled) `GAUGE` SIZE, `RAIL` LENGTH, `SHAFT`
  DIAMETER and LENGTH, `THREADED INSERT` LENGTH. `BEARING`'s two measurements use
  the other pattern: `Number` with no `Units`, and one `UNITS` dropdown after them
  (see **Numbers and units**).
  Compound or mixed entries were deliberately left as free text because a single
  number plus a unit cannot express them: `L x W x H`, `DIMENSIONS` (which can be
  `Ø2.0 in` or `300 x 200 mm`), `CABLE RANGE`, `CLAMP` SIZE, `WIRE RANGE/DIE WIDTH`,
  `SHUTOFF DIAMETER` (which can be `.175 in x2`), and so on. If you want any of
  them as number + unit, it is a two-cell change (`Type` = Number and a
  `Units` list) - but a compound value will then be rejected, so check the
  examples first.
- **`Type` = Toggle + `Text_If_Yes`** - the nine `CUSTOM` variables, each adding
  `CUS`. Every other variable is `Text`.
- **`Text_After` and `UNITS`** - `OD` on `BEARING` / `OD` and `ID` on `BEARING` /
  `ID`; the `BEARING` format changed from `[TYPE] [OD] [ID] [OPT. MISC]` to
  `[TYPE] [OD] x [ID] [UNITS] [MISC]`, with a new required `UNITS` row (a Dropdown
  using the `Units` list) between `ID` and `MISC`, so it reads
  `.250 OD x .120 ID (in)`. `BEARING` also gained one example,
  `BEARING BALL .250 OD x .120 ID (in)` (BALL is from the original help text for
  `TYPE`); it had none. The help text under `OD` and `ID` now says they take a
  number only.
- **`Lists`** - `Units` (`Inches => (in)`, `Millimeters => (mm)`; used by
  `BEARING` / `UNITS`), plus `Bearing Type` and `Hand Tool Type`, unused until you
  set a variable's `Type` to Dropdown (see **Sheet `Lists`**).
- **Examples text was left as written.** The `Examples` cells on the Articles sheet
  (and the example lines in the source list) still contain lowercase text such as
  `8.15 mm` or `300 x 200 mm`. The app shows them as written; descriptions it
  generates are in capitals.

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
- The Core library has an xUnit suite (314 tests, all passing) covering the format
  parser and renderer, the data-file loader and its Data check, the draft state
  (required/optional/variants/override, the Required toggle, number and unit
  entry, the Yes/No toggles and their `Text_If_Yes`, the Dropdown type and the
  Lists sheet (including entries that show one thing and write another), one
  shared units dropdown after several numbers, `Text_After`, the capitals rule and which text it leaves alone, the
  full-string length and the over-40 warning), the
  variable-sync rules (adding or removing a variable on either sheet),
  engineer-file handling, the history database and its saved-examples query, and
  tests that load the real shipped workbook and check that it is clean, that its
  Required, Type and units settings are as intended (every `CUSTOM` is a toggle
  that adds `CUS`, `BEARING` reads `.250 OD x .120 ID (in)`), and that a set of
  example descriptions from the original sheet render exactly, in capitals.
- The published `dist/win-x64` build was run under Wine (a Windows compatibility
  layer, not genuine Windows) with a virtual display, and driven end to end with
  scripted mouse/keyboard input while screenshotting each step: dropdowns, the
  variant picker (`CABLE SHUTOFF`), live substitution as values are typed,
  required/optional behaviour, the Save button enabling only when required boxes
  are filled, Save and Copy (the clipboard contents were read back and matched
  exactly), the History tab and its rows, Override Text (saved with
  `IsOverride = 1`, confirmed by reading the SQLite file with an independent tool),
  and live reload (the workbook was edited while the app was running; the new
  Article_Name, the updated count, and the Data check message appeared without a
  restart). The screenshots caught real layout problems that were then fixed:
  too little vertical room for the entry boxes at the default window size
  (taller default window, tighter spacing, and the window is now clamped to the
  screen's usable area so it can never open larger than the display), truncated
  timestamp/Override/Variant columns, and unpadded Data check text.
- The later round of changes - clicking anywhere inside a field's outline, Tab
  order, Override Text placement, number and unit fields, the Required switch,
  variable sync and the saved-descriptions examples - was checked the same way
  under Wine. Tab walked TYPE, OD number, OD unit, ID number, ID unit, MISC, then
  Save and Copy, then Back. Clicks in the empty padding above and to the left of a
  text box focused it and put the caret at the click (they used to do nothing),
  and clicking the padding around a drop-down opened it. A unit chosen from the
  dropdown ended up in the description and on the clipboard
  (`BALL 1.5 in 10 mm SEALED`); text in a number box turned red with a note and
  blocked Save; a saved description appeared under "Saved so far", filtered by the
  chosen variant of `CABLE SHUTOFF`; and a Variables row added to the workbook
  while the app was open appeared as a new, required box at the end of the
  description (with the Data check pointing at it). Two real problems showed up
  and were fixed: a wrapped example line being cut off, and choosing a format with
  the arrow keys sending the Enter that closes the list into the first entry box.
- The third round of changes - variable types, capitals and the full-string count -
  was checked under Wine too, in a narrower way than the earlier rounds. On
  `ADAPTOR` (format `[TYPE] [INTERFACE A] TO [INTERFACE B] [OPT. CUSTOM]
  [OPT. MISC]`) the `CUSTOM` row showed a Yes / No button; switching it on (with
  Space and with the mouse) put `CUS` into the preview, and Enter on the button
  moved focus on to MISC. Lowercase typed into the entry boxes appeared as
  capitals. The count read `Full string: 28 characters` for
  `ADAPTOR THREAD M8 TO 1/4 CUS` and 30 after typing one more word into MISC. On
  `BEARING`, with Override Text on, a 46-character full string showed the red
  "Over 40 characters" note; the units seeded from the entry boxes stayed
  lowercase while text typed afterwards became capitals, and saving put
  `BALL 1.5 in 10 in SEALED, M8` on the clipboard and in the History database
  (read back with an independent SQLite tool) with `IsOverride = 1`. A layout
  problem the note caused (the format line wrapping onto two lines) was fixed by
  letting that line end in an ellipsis instead. Not exercised by hand under
  Wine: a toggle's text reaching the clipboard (it is covered by the unit tests),
  choosing a unit other than the first, and the over-40 note clearing again as the
  text is shortened.
- The fourth round of changes - `Text_After`, the Dropdown type and the new switch -
  was checked under Wine as well. For the dropdown, a scratch copy of the workbook
  had `BEARING` / `TYPE` and `HAND TOOL` / `TYPE` + `SUBTYPE` switched to Dropdown
  (SUBTYPE borrowing the `Bearing Type` list; the shipped file uses none of this).
  The required dropdown showed "Select..." and "Required - pick one", opened with
  the mouse to show its five entries in list order, and was set with the arrow keys;
  Enter moved on to the next box. On `BEARING`
  (which then had a unit dropdown beside each number - the first pattern under
  **Numbers and units**), ROLLER with `.250` and `.120` typed into the two number
  boxes gave `ROLLER .250 in OD x .120 in ID` in the preview, on the clipboard and
  in the History database (`Full string: 38 characters`), with the `x` and the
  unit lowercase. On `HAND
  TOOL` the optional dropdown showed "(none)", set `SCREWDRIVER MOUNTED` and cleared
  back to `SCREWDRIVER`. On `ADAPTOR` the `CUSTOM` switch showed a grey track and "No",
  flipped to a navy track and "Yes - adds CUS" with Space and with a mouse click
  (adding and removing `CUS` in the preview), and Enter on it moved to MISC. Not
  exercised by hand under Wine: picking an entry from the open list with the mouse,
  choosing millimeters for a measurement (covered by the unit tests), a variant row
  with its own list (also unit-tested), and the `List` cell's name suggestions in
  Excel.
- The fifth round - one `UNITS` dropdown after the numbers - was checked under Wine
  on the shipped workbook itself, with no scratch edits. `BEARING` showed TYPE (a
  text box), OD and ID (number boxes with no unit beside them), UNITS (a dropdown)
  and MISC, with `[TYPE] [OD] x [ID] [UNITS] [OPT. MISC]` as its format line and
  `BEARING BALL .250 OD x .120 ID (in)` as its example. Typing `roller`, `.250` and
  `.120` with Tab between the boxes gave `ROLLER .250 OD x .120 ID [UNITS]` with a
  red `[UNITS]` and Save and Copy greyed out; Tab from ID landed on the UNITS box,
  which showed "Select..." and "Required - pick one", and its list offered Select...
  / Inches / Millimeters. Choosing Inches with the mouse gave
  `ROLLER .250 OD x .120 ID (in)` (`Full string: 37 characters`) and enabled Save and
  Copy; the Down key switched it to `(mm)`; typing `sealed` into MISC put `SEALED`
  after the unit (`Full string: 44 characters`, with the red "Over 40 characters"
  note). Save and Copy put `ROLLER .250 OD x .120 ID (mm) SEALED` on the clipboard
  (read back) and into the History database (read with an independent SQLite tool),
  and it then appeared under "Saved so far for BEARING". As regression checks,
  `COIL MANDREL TOOL` still showed its own unit dropdown (`0.375` gave `0.375 in`)
  and the `ADAPTOR` `CUSTOM` switch still added `CUS`. Not exercised by hand:
  typing a unit into `OD` (the rejection is unit-tested), the other arrow spellings
  and the Data check messages for list entries (unit-tested), and an article with a
  second units dropdown.
- Not verified: behaviour on real Windows (fonts, High-DPI scaling, the system
  clipboard), opening the generated `.xlsx` in real Microsoft Excel (it was
  written with openpyxl and read back with ExcelDataReader, not opened in Excel).
  (The GitHub Actions build, which runs the tests and produces the artifact on a
  clean machine, passed.)

Please do a quick smoke test on a real Windows PC before relying on it: launch
`DescriptionGenerator.exe`; generate a description for an article with optional
variables and one with variants (`CABLE SHUTOFF`); paste the clipboard into
Notepad; try Override Text; open **History**; then open
`data/article_names.xlsx` in Excel, make an edit, save, and confirm the app picks
it up.
