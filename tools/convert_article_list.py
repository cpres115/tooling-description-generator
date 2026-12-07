#!/usr/bin/env python3
"""
One-time migration: the original "Art_Name_Compl_List" workbook  ->  data/article_names.xlsx

The original sheet is laid out for people (merged cells, a section-header row in the middle of
the data, multi-line format cells). This script flattens it into the clean three-sheet workbook
the Part Description Generator reads (README / Articles / Variables / Lists).

The Variables sheet carries, per variable: Required (Yes/No), Type (Text / Number / Toggle / Dropdown), Units
(e.g. "Inch (in); Millimeter (mm)", for Number), List (for Dropdown: the name of a list on the Lists sheet),
Text_If_Yes (for Toggle, e.g. "CUS"), Text_After (text the app writes after the value, e.g. "OD"), Description,
and an optional Variant for the rare variable that behaves differently in one variant. Requiredness is taken from
the original [OPT. ...] notation and then removed from the format text, so the format and the Required
column can never disagree.

The fourth sheet, Lists, holds the entries of the drop-down variables: one list per column, the list's name in
the first row.

It is deliberately strict: if an ENABLED article has a format variable that cannot be matched to
a description, or has a description line that cannot be placed, it stops with an error instead of
guessing. Disabled (work-in-progress) articles are carried over best-effort, and anything that
cannot be placed in a structured column is preserved in the Comments column.

Usage:
    python3 tools/convert_article_list.py  <original.xlsx>  <output.xlsx>  [--force]

It refuses to overwrite an existing output file unless --force is given, so re-running it can't
clobber a data file you have since edited by hand.
"""
import argparse
import re
import sys
from pathlib import Path

import openpyxl
from openpyxl.formatting.rule import FormulaRule
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.datavalidation import DataValidation

NAVY = "1B3B6E"
RED = "DA291C"

# ---------------------------------------------------------------------------------------------
# Hand-maintained mappings. Everything else is derived from the source sheet.
# ---------------------------------------------------------------------------------------------

# Format token  ->  the label the original sheet's column D used for it, where the two differ.
# (Matching is otherwise by exact, case-insensitive name.) The full original line is kept as the
# description in these cases so no wording is lost, e.g. "IF CUSTOM - SPECIFY BUILD TYPE: ...".
D_LABEL_ALIASES = {
    ("ADAPTOR", "INTERFACE A"): "INTERFACE A / B",
    ("ADAPTOR", "INTERFACE B"): "INTERFACE A / B",
    ("BASE", "BUILD TYPE"): "IF CUSTOM - SPECIFY BUILD TYPE",
    ("BRACKET", "BUILD TYPE"): "BUILD TYPE - SPECIFY BUILD TYPE",
    ("HAND TOOL", "DRIVE/SIZE"): "SIZE",
    ("FRAME", "BUILD TYPE"): "IF CUSTOM - SPECIFY BUILD TYPE",
    ("PLATE", "BUILD TYPE"): "IF CUSTOM - SPECIFY BUILD TYPE",
}

# These two articles have an "IF <condition> - <format>" block in the original. They become one
# row per branch ("variant"); the engineer picks the branch first. Anything not listed here is a
# plain single-format article.
CLASS_CODES = {"STANDARD": "STD", "MODIFIED": "MOD", "CUSTOM": "CUS"}
VARIANT_ARTICLES = {"CABLE SHUTOFF", "CRIMP DIE"}

PROPOSED_NOTE = "PROPOSED ADDITION - NOT IN CURRENT WINDCHILL LIST."

# Variables that are a single measurement the original sheet says to give "in OR mm". These become
# "number required" with the unit dropdown below. Compound entries (L x W x H, MIN-MAX ranges, "force OR
# range") stay free text because one number plus one unit cannot express them - the maintainer can switch
# any of them on in the workbook. The converter stops if one of these no longer exists in the source.
# Variables named CUSTOM are a yes/no switch: "yes" writes CUS into the description (the original list's examples:
# "... M12 TO M8 CUS", "BRACKET SENSOR CUS 3DP"). The same idea works for any future variable - see the Text_If_Yes column.
TOGGLE_TEXT = {"CUSTOM": "CUS"}
DEFAULT_UNITS = "Inch (in); Millimeter (mm)"

# Numbers whose unit is NOT chosen beside them: a plain number box (Type = Number, Units left blank). BEARING has two
# measurements, so the unit is written once, after the last of them, by the UNITS dropdown variable added below.
NUMBER_ONLY_VARIABLES = {
    ("BEARING", "OD"),
    ("BEARING", "ID"),
}

# Text the app writes right after a variable's value (Text_After), so the engineer never has to type it:
# BEARING reads ".250 OD x .120 ID (in)" - the numbers come from the number boxes, the OD / ID labels from here,
# and the unit from the UNITS dropdown.
TEXT_AFTER = {
    ("BEARING", "OD"): "OD",
    ("BEARING", "ID"): "ID",
}

# Fixed-text changes to a format, as (article, old text, new text). The old text must be present exactly once, so a
# change in the source list stops the conversion instead of being silently skipped. Runs after the OPT. prefixes are
# removed. Text that comes from the workbook is written as it stands, so the lowercase x here stays lowercase.
FORMAT_EDITS = [
    ("BEARING", "[OD] [ID]", "[OD] x [ID] [UNITS]"),
]

# Help text that has to change because of the above, as (article, variable, old text, new text). The old text must match
# the source exactly, so a change in the source list stops the conversion instead of being silently skipped.
DESCRIPTION_EDITS = [
    ("BEARING", "OD", "in OR mm (UNITS THE PART IS DESIGNED IN)",
     "NUMBER ONLY - THE UNIT IS PICKED ONCE, UNDER UNITS (in OR mm: UNITS THE PART IS DESIGNED IN)"),
    ("BEARING", "ID", "in OR mm (UNITS THE PART IS DESIGNED IN)",
     "NUMBER ONLY - THE UNIT IS PICKED ONCE, UNDER UNITS (in OR mm: UNITS THE PART IS DESIGNED IN)"),
]

# Variables that exist only in the workbook (the source list has no line for them): the row is inserted straight after
# the variable named in "after", so the sheet reads in the same order as the format.
ADDED_VARIABLES = [
    {"after": ("BEARING", "ID"),
     "row": {"Article_Name": "BEARING", "Variable": "UNITS", "Required": "Yes", "Type": "Dropdown", "Units": "",
             "List": "Units", "Text_If_Yes": "", "Text_After": "",
             "Description": "UNIT OF THE OD AND ID ABOVE, WRITTEN ONCE AFTER THEM, AS (in) OR (mm) (UNITS THE PART IS DESIGNED IN)",
             "Variant": ""}},
]

# An example added to the Examples cell (the source list had none for these articles): (article, example).
EXAMPLE_ADDITIONS = [
    ("BEARING", "BEARING BALL .250 OD x .120 ID (in)"),
]

# The Lists sheet: list name -> entries. Each list is one column; a variable uses it by having Type = Dropdown and the
# list's name in its List cell. An entry written "Shown => written" is picked as "Shown" and writes "written".
#   Units          - used by BEARING / UNITS: the engineer picks Inches or Millimeters and the description gets (in) or (mm).
#   Bearing Type, Hand Tool Type - come straight from the original help text for BEARING / TYPE and HAND TOOL / TYPE
#                    (which both end "ETC."), and are NOT switched on: a dropdown only offers what is on the list, so
#                    making those variables dropdowns is the maintainer's call.
LISTS = {
    "Units": ["Inches => (in)", "Millimeters => (mm)"],
    "Bearing Type": ["BALL", "MOUNTED", "ROLLER", "SLEEVE", "LINEAR"],
    "Hand Tool Type": ["SCREWDRIVER", "HAMMER", "PLIERS"],
}
NUMERIC_VARIABLES = {
    ("COIL MANDREL TOOL", "MANDREL DIAMETER"),
    ("GAUGE", "SIZE"),
    ("RAIL", "LENGTH"),
    ("SHAFT", "DIAMETER"),
    ("SHAFT", "LENGTH"),
    ("THREADED INSERT", "LENGTH"),
}


def collapse(s):
    return re.sub(r"\s+", " ", s).strip()


def key(s):
    return collapse(s).upper()


def parse_tokens(fmt):
    """[A] [OPT. B]  ->  [('A', False), ('B', True)]"""
    out = []
    for raw in re.findall(r"\[([^\]]*)\]", fmt or ""):
        name = collapse(raw)
        opt = bool(re.match(r"^OPT\.?\s", name, re.I))
        name = re.sub(r"^OPT\.?\s+", "", name, flags=re.I)
        out.append((name, opt))
    return out


def read_blocks(ws):
    """Group the sheet's rows into one block per Article_Name (column B starts a block)."""
    blocks, cur, proposed = [], None, False
    for r in range(9, ws.max_row + 1):
        b = ws[f"B{r}"].value
        if b is not None and str(b).strip():
            text = str(b)
            if text.upper().startswith("PROPOSED ADDITIONS"):
                proposed, cur = True, None
                continue
            cur = {"row": r, "name": text, "rows": [], "proposed": proposed}
            blocks.append(cur)
        if cur is not None:
            cur["rows"].append(r)
    for bl in blocks:
        r0 = bl["row"]
        c = ws[f"C{r0}"].value
        bl["C"] = c if isinstance(c, str) else None
        bl["enabled"] = ws[f"H{r0}"].value is True or str(ws[f"H{r0}"].value).strip().upper() in ("TRUE", "YES", "ENABLED")
        bl["G"] = [collapse(str(ws[f"G{r}"].value)) for r in bl["rows"] if ws[f"G{r}"].value]
        bl["D"] = [str(ws[f"D{r}"].value).strip() for r in bl["rows"] if ws[f"D{r}"].value]
        bl["E"] = [str(ws[f"E{r}"].value).strip() for r in bl["rows"] if ws[f"E{r}"].value]
    return blocks


def split_d_line(line):
    if ":" in line:
        label, rest = line.split(":", 1)
        return collapse(label), collapse(rest)
    return None, collapse(line)


def strip_opt(fmt):
    """'[TYPE] [OPT. MISC]' -> '[TYPE] [MISC]' (optionality now lives in the Variables sheet's Required column)."""
    return re.sub(r"\[\s*OPT\.?\s+", "[", fmt or "", flags=re.I)


def add_toggle_columns(name, rows_for_article, variables, notes):
    """
    Fill Required / Type / Units / List / Text_If_Yes / Text_After on this article's Variables rows (the ones appended since the
    article's rows were first seen). A variable that is required in some variants and optional in others gets
    the majority value on its general row plus a small Variant row for each variant that differs.
    """
    mine = [v for v in variables if v["Article_Name"] == name and "Required" not in v]
    extra_rows = []
    for v in mine:
        notation = {}  # variant label -> required?
        for r in rows_for_article:
            for tok, opt in parse_tokens(r["Description_Format"]):
                if key(tok) == key(v["Variable"]):
                    notation[r["Variant"]] = not opt
        if notation:
            votes = list(notation.values())
            general = votes.count(True) >= votes.count(False)
        else:
            general = True  # a described variable no format uses (disabled work-in-progress): default Required
        v["Required"] = "Yes" if general else "No"
        for variant, req in notation.items():
            if variant and req != general:
                extra_rows.append({"Article_Name": name, "Variable": v["Variable"], "Required": "Yes" if req else "No",
                                   "Type": "", "Units": "", "List": "", "Text_If_Yes": "", "Text_After": "",
                                   "Description": "", "Variant": variant})
                notes.append(f"{name} / {v['Variable']}: {'required' if req else 'optional'} in variant '{variant}' but "
                             f"{'required' if general else 'optional'} in the others -> added a Variant row for it")
        with_units = (name, v["Variable"]) in NUMERIC_VARIABLES
        number_only = (name, v["Variable"]) in NUMBER_ONLY_VARIABLES
        toggle_text = TOGGLE_TEXT.get(v["Variable"], "")
        v["Type"] = "Number" if (with_units or number_only) else ("Toggle" if toggle_text else "Text")
        v["Units"] = DEFAULT_UNITS if with_units else ""
        v["List"] = ""
        v["Text_If_Yes"] = toggle_text
        v["Text_After"] = TEXT_AFTER.get((name, v["Variable"]), "")
    variables.extend(extra_rows)


def convert(src):
    ws = openpyxl.load_workbook(src).worksheets[0]
    blocks = read_blocks(ws)
    notes = []  # human-readable report of every judgement call, printed at the end

    articles, variables = [], []  # row dicts
    seen = {}

    for bl in blocks:
        name = collapse(bl["name"])
        if name != bl["name"]:
            notes.append(f"{bl['name']!r}: collapsed repeated spaces in the Article_Name -> {name!r}")

        comments = list(bl["G"])
        if bl["proposed"]:
            comments.insert(0, PROPOSED_NOTE)

        # --- duplicate Article_Name (only TEST FIXTURE in the current list) -------------------------
        if key(name) in seen:
            first = seen[key(name)]
            if comments:
                first["Comments"] = collapse(first["Comments"] + " | Also listed a second time in the original sheet with the note: " + " ".join(comments))
            notes.append(f"{name}: listed twice in the original sheet (row {first['_row']} and row {bl['row']}); kept one row and merged the comments")
            continue

        fmt_raw = bl["C"]
        fmt = collapse(fmt_raw) if fmt_raw and "\n" not in fmt_raw else fmt_raw
        examples = list(bl["E"])
        rows_for_article = []
        used_d = set()  # indexes of D lines consumed

        if name in VARIANT_ARTICLES:
            lines = [l for l in re.split(r"\n", fmt_raw) if l.strip()]
            branches = []
            for line in lines[1:]:
                m = re.match(r"^[\s….]*IF\s+(.+?)\s+-\s+(.*)$", line.strip())
                if not m:
                    sys.exit(f"{name}: could not parse branch line {line!r}")
                branches.append((collapse(m.group(1)), collapse(m.group(2))))
            if len(branches) != len(examples):
                sys.exit(f"{name}: expected one example per branch, found {len(branches)} branches / {len(examples)} examples")
            for (cond, branch_fmt), ex in zip(branches, examples):
                if name == "CABLE SHUTOFF":
                    code = CLASS_CODES[cond]
                    label = f"CLASS: {cond} ({code})"
                    vfmt = f"{code} {branch_fmt} [OPT. MISC]"
                    if f" {code} " not in ex:
                        sys.exit(f"{name}: example {ex!r} does not look like the {cond} branch")
                else:  # CRIMP DIE
                    label = cond
                    vfmt = f"{branch_fmt} [OPT. MISC]"
                rows_for_article.append({"Article_Name": name, "Enabled": bl["enabled"], "Variant": label,
                                         "Description_Format": vfmt, "Examples": ex, "Comments": " ".join(comments), "_row": bl["row"]})
            notes.append(f"{name}: the original 'IF ...' lines became {len(branches)} variant rows "
                         f"({'; '.join(r['Variant'] for r in rows_for_article)}); the engineer now picks the variant first"
                         + (" (this replaces the typed CLASS variable)" if name == "CABLE SHUTOFF" else ""))
        else:
            if fmt and fmt.upper().startswith("INCOMPLETE"):
                fmt = re.sub(r"^INCOMPLETE\s*-\s*", "", fmt, flags=re.I).strip()
                comments.append("FORMAT WAS MARKED INCOMPLETE IN THE ORIGINAL LIST.")
                notes.append(f"{name}: original format began 'INCOMPLETE -'; moved that flag to Comments")
            rows_for_article.append({"Article_Name": name, "Enabled": bl["enabled"], "Variant": "",
                                     "Description_Format": fmt or "", "Examples": "\n".join(examples),
                                     "Comments": " ".join(comments), "_row": bl["row"]})

        # --- variable descriptions ---------------------------------------------------------------
        tokens = []
        for r in rows_for_article:
            for tok, _opt in parse_tokens(r["Description_Format"]):
                if tok not in tokens:
                    tokens.append(tok)

        d_lines = [d for d in bl["D"] if key(d) not in ("TBD", "N/A")]
        consumed = set()
        for tok in tokens:
            alias = D_LABEL_ALIASES.get((name, tok))
            hit = None
            for i, line in enumerate(d_lines):
                label, _rest = split_d_line(line)
                if label is not None and (key(label) == key(tok) or (alias and key(label) == key(alias))):
                    hit = i
                    break
            if hit is None:
                if bl["enabled"]:
                    sys.exit(f"{name}: no description line found for variable [{tok}]")
                continue  # disabled, work-in-progress: the variable simply has no help text yet
            label, rest = split_d_line(d_lines[hit])
            consumed.add(hit)
            # Exact label -> the description is the text after the colon. Aliased label -> keep the whole
            # original line so no wording ("A / B", "IF CUSTOM - ...") is lost.
            desc = rest if key(label) == key(tok) else collapse(d_lines[hit])
            variables.append({"Article_Name": name, "Variable": tok, "Description": desc, "Variant": ""})

        add_toggle_columns(name, rows_for_article, variables, notes)

        leftovers = [collapse(l) for i, l in enumerate(d_lines) if i not in consumed]
        if name == "CABLE SHUTOFF":
            # The only line left is the CLASS description ("STANDARD (STD), MODIFIED(MOD), OR CUSTOM (CUS)"),
            # which is fully expressed by the three variant rows, so it is intentionally not carried over.
            if len(leftovers) != 1 or not key(leftovers[0]).startswith("CLASS:"):
                sys.exit(f"{name}: unexpected leftover description lines {leftovers}")
            leftovers = []
        if leftovers:
            if bl["enabled"]:
                sys.exit(f"{name}: unplaced description lines {leftovers}")
            rows_for_article[0]["Comments"] = collapse(
                rows_for_article[0]["Comments"] + " ORIGINAL VARIABLE NOTES: " + " | ".join(leftovers))
            notes.append(f"{name} (disabled): {len(leftovers)} description line(s) with no matching [variable] were kept in Comments")

        seen[key(name)] = rows_for_article[0]
        articles.extend(rows_for_article)

    present = {(v["Article_Name"], v["Variable"]) for v in variables}
    missing = sorted((NUMERIC_VARIABLES | NUMBER_ONLY_VARIABLES) - present)
    if missing:
        sys.exit(f"NUMERIC_VARIABLES / NUMBER_ONLY_VARIABLES list variables that are not in the source: {missing}")
    notes.append("Type = Number with a unit dropdown beside it (" + DEFAULT_UNITS + ") set for: "
                 + "; ".join(f"{a} / {v}" for a, v in sorted(NUMERIC_VARIABLES)))
    notes.append("Type = Number with no unit of its own (the unit comes from a UNITS dropdown variable) set for: "
                 + "; ".join(f"{a} / {v}" for a, v in sorted(NUMBER_ONLY_VARIABLES)))
    missing_after = sorted(set(TEXT_AFTER) - present)
    if missing_after:
        sys.exit(f"TEXT_AFTER lists variables that are not in the source: {missing_after}")
    notes.append("Text_After set for: " + "; ".join(f"{a} / {v} -> {t}" for (a, v), t in sorted(TEXT_AFTER.items())))
    toggles = sorted((v["Article_Name"], v["Variable"]) for v in variables if v.get("Type") == "Toggle")
    notes.append("Type = Toggle (Yes adds the Text_If_Yes) set for: " + "; ".join(f"{a} / {v} -> {TOGGLE_TEXT[v]}" for a, v in toggles))

    for a in articles:
        a["Description_Format"] = strip_opt(a["Description_Format"])
    notes.append("removed the 'OPT.' prefix from every Description_Format (the Variables sheet's Required column now says what is optional)")

    for article, old, new in FORMAT_EDITS:
        rows = [a for a in articles if a["Article_Name"] == article]
        hits = [a for a in rows if a["Description_Format"].count(old) == 1]
        if not hits:
            sys.exit(f"FORMAT_EDITS: {old!r} was not found exactly once in the format of {article}")
        for a in hits:
            a["Description_Format"] = a["Description_Format"].replace(old, new)
        notes.append(f"{article}: format text {old!r} changed to {new!r}")
    for article, variable, old, new in DESCRIPTION_EDITS:
        row = next((v for v in variables if v["Article_Name"] == article and v["Variable"] == variable and not v["Variant"]), None)
        if row is None:
            sys.exit(f"DESCRIPTION_EDITS: {article} / {variable} is not in the source")
        if row["Description"] != old:
            sys.exit(f"DESCRIPTION_EDITS: {article} / {variable} has the description {row['Description']!r}, not {old!r}")
        row["Description"] = new
        notes.append(f"{article} / {variable}: help text reworded because the unit is now picked in a separate variable")
    for item in ADDED_VARIABLES:
        article, after = item["after"]
        index = next((i for i, v in enumerate(variables) if v["Article_Name"] == article and v["Variable"] == after and not v["Variant"]), None)
        if index is None:
            sys.exit(f"ADDED_VARIABLES: {article} / {after} is not in the source")
        if any(v["Article_Name"] == article and v["Variable"] == item["row"]["Variable"] for v in variables):
            sys.exit(f"ADDED_VARIABLES: {article} already has a variable {item['row']['Variable']}")
        if item["row"]["List"] not in LISTS:
            sys.exit(f"ADDED_VARIABLES: the list {item['row']['List']!r} is not in LISTS")
        variables.insert(index + 1, dict(item["row"]))
        notes.append(f"{article}: added the variable {item['row']['Variable']} ({item['row']['Type']}, list {item['row']['List']!r}) after {after}")
    for article, example in EXAMPLE_ADDITIONS:
        row = next((a for a in articles if a["Article_Name"] == article), None)
        if row is None:
            sys.exit(f"EXAMPLE_ADDITIONS: {article} is not in the source")
        if row["Examples"]:
            sys.exit(f"EXAMPLE_ADDITIONS: {article} already has examples ({row['Examples']!r}); not overwriting them")
        row["Examples"] = example
        notes.append(f"{article}: added the example {example!r}")
    notes.append("Lists sheet: " + "; ".join(f"{name} ({len(items)} entries)" for name, items in LISTS.items())
                 + " - not used by any variable until its Type is set to Dropdown")

    return articles, variables, notes


# ---------------------------------------------------------------------------------------------
# Writing the workbook
# ---------------------------------------------------------------------------------------------
README_LINES = [
    ("h1", "Article_Name description list - how to edit this file"),
    ("p", "The Part Description Generator re-reads this workbook every time it is opened (and again whenever an engineer returns to the first screen), so changes take effect as soon as you save - no rebuild, no reinstall."),
    ("p", "Keep this file named article_names.xlsx in the app's data folder. Do not rename the Articles or Variables sheets or their header cells. Columns may be reordered, and extra columns of your own are ignored."),
    ("h2", "Sheet: Articles  (one row per Article_Name - or per variant of an Article_Name)"),
    ("t", "Article_Name", "The Windchill Article_Name, exactly as it appears in the Windchill dropdown."),
    ("t", "Enabled", "Pick Enabled or Disabled from the dropdown. Only Enabled rows appear in the app's Article_Name list. (TRUE/FALSE, Yes/No and 1/0 also work.)"),
    ("t", "Variant", "Leave blank for a normal article. Fill it in only when one Article_Name needs different formats depending on a choice (see 'Variants' below)."),
    ("t", "Description_Format", "The Art_Name_Compl format: fixed text plus [VARIABLE] placeholders. See 'Format notation' below. TBD, N/A or blank means no format is defined yet - the engineer must then use Override Text."),
    ("t", "Examples", "Optional. One example per line (press Alt+Enter inside the cell for a new line). Shown to the engineer as ARTICLE_NAME + ART_NAME_COMPL. The app also lists, below these, the descriptions engineers have already saved for the Article_Name."),
    ("t", "Comments", "Optional notes for you. Shown on the app's Article Names tab, never used to build descriptions."),
    ("h2", "Sheet: Variables  (one row per variable, per Article_Name)"),
    ("t", "Article_Name", "Must match the Article_Name on the Articles sheet."),
    ("t", "Variable", "The variable's name as written inside the brackets of the format. Upper/lower case does not matter."),
    ("t", "Required", "Pick Yes or No from the dropdown - you can switch it at any time. Yes = the engineer must fill it in before the description can be saved. No = optional: if left blank it is dropped from the description. Blank = follow the format's old OPT. shorthand (see below). Not used for Toggle variables, which are always optional."),
    ("t", "Type", "How the engineer fills the variable in - pick Text, Number, Toggle or Dropdown from the dropdown (blank = Text).  Text: a free-text box.  Number: a number box (digits with an optional decimal point, such as 1.500 or .175 - no letters) with the unit dropdown described under Units. If Units is blank it is a number box on its own - then the unit can come from a separate Dropdown variable placed after the numbers, as BEARING does with its UNITS variable.  Toggle: a Yes/No switch; Yes writes the Text_If_Yes into the description at the variable's place, No writes nothing.  Dropdown: a drop-down list of ready-made entries taken from the list named in the List column (see the Lists sheet)."),
    ("t", "Units", "Only used when Type is Number. The units the engineer can choose from; they appear as a dropdown beside the number box and are written right after that number. Separate them with semicolons, e.g.  Inch (in); Millimeter (mm).  The text inside the brackets is what is written after the number (1.500 in); the first unit is selected by default. Leave blank for a number with no unit of its own. When a format has several numbers and the unit should be written only once, after the last of them, leave Units blank and add a separate Dropdown variable for the unit after the numbers instead (see BEARING: [OD] x [ID] [UNITS])."),
    ("t", "List", "Only used when Type is Dropdown. The name of one of the lists on the Lists sheet (the text in that list's top cell; upper/lower case does not matter). The engineer can only pick entries from that list. Several variables can share one list. If the name is missing or wrong, or the list has no entries, the variable is shown as a plain text box and the Data check says so."),
    ("t", "Text_If_Yes", "Only used when Type is Toggle. The text added to the description when the engineer switches the toggle to Yes, e.g. CUS. Use a different text for each toggle you create (for example CUS for CUSTOM). A toggle is always optional - No simply adds nothing - so Required is ignored for it."),
    ("t", "Text_After", "Optional, for Text, Number and Dropdown variables. Text the app writes straight after the variable's value, whenever the variable has one, so the engineer never has to type it. Example: Text_After = OD on a Number variable gives  .250 OD  (the number comes from the entry box; if the variable also has its own Units dropdown, the unit sits between them: .250 in OD). Nothing is written while the variable is blank. Written exactly as it appears in the cell."),
    ("t", "Description", "Help text shown under the variable's entry box."),
    ("t", "Variant", "Optional, rarely needed. Leave blank so the row applies to every variant. To make one variant different, add a second row for the same variable and put that variant's label here (exactly as written on the Articles sheet); fill in only the cells that differ - blank cells are inherited from the general row. Example: CABLE SHUTOFF / SHUTOFF DIAMETER is required for STANDARD and MODIFIED but optional for CUSTOM."),
    ("h2", "Sheet: Lists  (the entries of the Dropdown variables - one list per column)"),
    ("t", "Top cell", "The list's name, e.g. Bearing Type. A Dropdown variable uses the list by having this name in its List cell on the Variables sheet."),
    ("t", "Cells below", "The entries, one per cell, in the order the engineer will see them. Blank cells are skipped and a repeated entry is ignored. An entry is written into the description exactly as it appears here. To add a list, use the next empty column; to add an entry, type it in the next empty cell under the list's name. The Lists sheet must start with the list names in its first filled-in row."),
    ("t", "Shown => written", "An entry can show one thing to the engineer and write another into the description: type  Shown => written  (an arrow made of => or -> or the arrow character). The engineer picks Shown; the description gets written. Example, as in the Units list:  Inches => (in)  is picked as Inches and writes (in);  Millimeters => (mm)  writes (mm). An entry without an arrow shows and writes the same text. Only the first arrow in a cell counts, so the shown name cannot itself contain an arrow."),
    ("t", "Lists supplied", "Units (used by BEARING / UNITS), and Bearing Type and Hand Tool Type, which come from the original help text and are not used by any variable yet: set a variable's Type to Dropdown and its List to the list's name to switch one on. A dropdown offers only what is on its list, so keep a variable as Text if engineers need to type other values."),
    ("h2", "Format notation (Description_Format)"),
    ("t", "[TYPE]", "A variable. The engineer gets an entry box for it, and whatever they type replaces [TYPE] in the description. Whether it is required comes from the Required column on the Variables sheet."),
    ("t", "Plain text", "Anything outside brackets is fixed text and always included, e.g.  [INTERFACE A] TO [INTERFACE B]  always contains the word TO. It is written exactly as you type it here (see Capital letters below)."),
    ("t", "Spacing", "The app joins everything with single spaces and removes the gap left by a blank optional variable."),
    ("t", "[OPT. MISC]", "Older shorthand for an optional variable. It is still understood, but only when that variable's Required cell is blank. When Required has a value, the Required column wins (and the app's Data check mentions it if the format says OPT. but Required says Yes)."),
    ("h2", "Capital letters and length"),
    ("p", "Whatever the engineer types is written in capitals. Text that comes from this workbook is written exactly as it appears here, so you decide its case: the fixed text in a format, a number's unit from the Units column (1.500 in), a toggle's Text_If_Yes, the entries of a Dropdown list, and Text_After. Everything shipped is in capitals except the units (in, mm, and the (in) / (mm) written by the Units list) and the x in  [OD] x [ID] [UNITS]. Under the description the app shows how many characters Article_Name + a space + the description add up to, and warns when that is more than 40."),
    ("h2", "Adding or removing a variable"),
    ("p", "To ADD a variable: put [NAME] in the Description_Format where it should appear, and add a row for NAME on the Variables sheet. To REMOVE one: delete [NAME] from the format and delete its Variables row. The app builds the entry boxes from both sheets, so nothing else needs to change - and it never silently loses a variable. If you add a Variables row but forget the format, the variable is still offered, at the END of the description, and the Data check tells you to place it. If you delete the Variables row but leave [NAME] in the format, the box is still shown (without help text) and the Data check tells you."),
    ("h2", "Variants (see CABLE SHUTOFF and CRIMP DIE for working examples)"),
    ("p", "When an Article_Name needs different formats depending on a choice, add one Articles row per choice. Give every row the same Article_Name, a different label in Variant, and its own Description_Format. The engineer picks the variant first, then sees only that format's entry boxes. The Variables sheet is shared by Article_Name; use its Variant column only for the cases described above."),
    ("h2", "Adding or changing an Article_Name"),
    ("p", "1) Add (or edit) its row on the Articles sheet.  2) Add one Variables row for every [variable] in its format, and set Required and Type (plus Units for a Number, List for a Dropdown, Text_If_Yes for a Toggle, and Text_After if something should follow the value).  3) Set Enabled.  4) Save. The app's Article Names tab shows a 'Data check' list of any mismatches it finds (for Enabled rows)."),
    ("h2", "Tip"),
    ("p", "You can keep this workbook open in Excel while engineers use the app - the app reads the last saved copy. If you save a change that has a mistake, the Data check list tells you what to fix."),
]


def write_workbook(articles, variables, out_path):
    wb = openpyxl.Workbook()
    wb.properties.title = "Article_Name description list"
    wb.properties.creator = "Part Description Generator"

    navy_fill = PatternFill("solid", fgColor=NAVY)
    head_font = Font(name="Segoe UI", bold=True, color="FFFFFF", size=11)
    body_font = Font(name="Segoe UI", size=10)
    thin = Side(style="thin", color="B7BBC1")
    border = Border(left=thin, right=thin, top=thin, bottom=thin)
    top_wrap = Alignment(vertical="top", wrap_text=True)

    # --- README -------------------------------------------------------------------------------
    rd = wb.active
    rd.title = "README"
    rd.sheet_view.showGridLines = False
    rd.column_dimensions["A"].width = 24
    rd.column_dimensions["B"].width = 120
    row = 1
    for item in README_LINES:
        kind = item[0]
        if kind == "h1":
            c = rd.cell(row=row, column=1, value=item[1]); c.font = Font(name="Segoe UI", bold=True, size=16, color=RED)
            row += 2
        elif kind == "h2":
            row += 1
            for col in (1, 2):
                rd.cell(row=row, column=col).fill = navy_fill
            c = rd.cell(row=row, column=1, value=item[1]); c.font = head_font
            row += 1
        elif kind == "p":
            rd.merge_cells(start_row=row, start_column=1, end_row=row, end_column=2)
            c = rd.cell(row=row, column=1, value=item[1]); c.font = body_font; c.alignment = top_wrap
            rd.row_dimensions[row].height = 15 * max(1, -(-len(item[1]) // 135))
            row += 1
        else:
            a = rd.cell(row=row, column=1, value=item[1]); a.font = Font(name="Consolas", bold=True, size=10, color=NAVY); a.alignment = top_wrap
            b = rd.cell(row=row, column=2, value=item[2]); b.font = body_font; b.alignment = top_wrap
            rd.row_dimensions[row].height = 15 * max(1, -(-len(item[2]) // 120))
            row += 1

    # --- Articles -----------------------------------------------------------------------------
    ar = wb.create_sheet("Articles")
    headers = ["Article_Name", "Enabled", "Variant", "Description_Format", "Examples", "Comments"]
    widths = [30, 12, 36, 72, 52, 62]
    for i, (h, w) in enumerate(zip(headers, widths), start=1):
        c = ar.cell(row=1, column=i, value=h)
        c.font, c.fill, c.border = head_font, navy_fill, border
        c.alignment = Alignment(vertical="center")
        ar.column_dimensions[get_column_letter(i)].width = w
    ar.row_dimensions[1].height = 24
    for r, a in enumerate(articles, start=2):
        vals = [a["Article_Name"], "Enabled" if a["Enabled"] else "Disabled", a["Variant"], a["Description_Format"], a["Examples"], a["Comments"]]
        for i, v in enumerate(vals, start=1):
            c = ar.cell(row=r, column=i, value=v if v != "" else None)
            c.font, c.alignment, c.border = body_font, top_wrap, border
    last_a = max(len(articles) + 1, 2)
    ar.freeze_panes = "B2"
    ar.auto_filter.ref = f"A1:F{last_a}"
    dv = DataValidation(type="list", formula1='"Enabled,Disabled"', allow_blank=False, showErrorMessage=True,
                        errorTitle="Enabled", error="Choose Enabled or Disabled.")
    ar.add_data_validation(dv)
    dv.add("B2:B2000")
    ar.conditional_formatting.add("B2:B2000", FormulaRule(formula=['$B2="Enabled"'], fill=PatternFill("solid", bgColor="D8F0DE", fgColor="D8F0DE"), font=Font(color="1E7B34", bold=True)))
    ar.conditional_formatting.add("B2:B2000", FormulaRule(formula=['$B2="Disabled"'], fill=PatternFill("solid", bgColor="E6E7E9", fgColor="E6E7E9"), font=Font(color="5F6368")))
    ar.conditional_formatting.add("A2:A2000", FormulaRule(formula=['$B2="Disabled"'], font=Font(color="8A8D91")))

    # --- Variables ----------------------------------------------------------------------------
    va = wb.create_sheet("Variables")
    vheaders = ["Article_Name", "Variable", "Required", "Type", "Units", "List", "Text_If_Yes", "Text_After", "Description", "Variant"]
    vwidths = [30, 30, 12, 12, 34, 22, 16, 14, 110, 32]
    for i, (h, w) in enumerate(zip(vheaders, vwidths), start=1):
        c = va.cell(row=1, column=i, value=h)
        c.font, c.fill, c.border = head_font, navy_fill, border
        c.alignment = Alignment(vertical="center")
        va.column_dimensions[get_column_letter(i)].width = w
    va.row_dimensions[1].height = 24
    centered = Alignment(vertical="top", horizontal="center", wrap_text=True)
    for r, v in enumerate(variables, start=2):
        vals = [v["Article_Name"], v["Variable"], v["Required"], v["Type"], v["Units"], v["List"], v["Text_If_Yes"],
                v["Text_After"], v["Description"], v["Variant"]]
        for i, val in enumerate(vals, start=1):
            c = va.cell(row=r, column=i, value=val if val != "" else None)
            c.font, c.border = body_font, border
            c.alignment = centered if i in (3, 4, 7, 8) else top_wrap
    last_v = max(len(variables) + 1, 2)
    va.freeze_panes = "C2"
    va.auto_filter.ref = f"A1:J{last_v}"
    yn = DataValidation(type="list", formula1='"Yes,No"', allow_blank=True, showErrorMessage=True,
                        errorTitle="Required", error="Choose Yes or No (or leave blank).")
    va.add_data_validation(yn)
    yn.add("C2:C2000")
    kinds = DataValidation(type="list", formula1='"Text,Number,Toggle,Dropdown"', allow_blank=True, showErrorMessage=True,
                           errorTitle="Type", error="Choose Text, Number, Toggle or Dropdown (or leave blank for Text).")
    va.add_data_validation(kinds)
    kinds.add("D2:D2000")
    # List: offers the names at the top of the Lists sheet (a warning, not a block, so a new list can be typed in first).
    list_names = DataValidation(type="list", formula1="Lists!$A$1:$Z$1", allow_blank=True, showErrorMessage=True,
                                errorStyle="warning", errorTitle="List",
                                error="That is not the name of a list at the top of the Lists sheet. Keep it anyway?")
    va.add_data_validation(list_names)
    list_names.add("F2:F2000")
    # Required: Yes stands out in the app's red, No fades back. Type: Number is picked out in navy, Toggle in amber.
    va.conditional_formatting.add("C2:C2000", FormulaRule(formula=['$C2="Yes"'], font=Font(color=RED, bold=True)))
    va.conditional_formatting.add("C2:C2000", FormulaRule(formula=['$C2="No"'], font=Font(color="5F6368")))
    va.conditional_formatting.add("D2:D2000", FormulaRule(formula=['$D2="Number"'], fill=PatternFill("solid", bgColor="E4EAF4", fgColor="E4EAF4"), font=Font(color=NAVY, bold=True)))
    va.conditional_formatting.add("D2:D2000", FormulaRule(formula=['$D2="Toggle"'], fill=PatternFill("solid", bgColor="FFF4D6", fgColor="FFF4D6"), font=Font(color="7A5200", bold=True)))
    va.conditional_formatting.add("D2:D2000", FormulaRule(formula=['$D2="Dropdown"'], fill=PatternFill("solid", bgColor="DDF1EE", fgColor="DDF1EE"), font=Font(color="0F6B5E", bold=True)))
    va.conditional_formatting.add("D2:D2000", FormulaRule(formula=['$D2="Text"'], font=Font(color="5F6368")))

    # --- Lists --------------------------------------------------------------------------------
    ls = wb.create_sheet("Lists")
    for i, name in enumerate(LISTS, start=1):
        c = ls.cell(row=1, column=i, value=name)
        c.font, c.fill, c.border = head_font, navy_fill, border
        c.alignment = Alignment(vertical="center")
        ls.column_dimensions[get_column_letter(i)].width = 30
        for r, item in enumerate(LISTS[name], start=2):
            cell = ls.cell(row=r, column=i, value=item)
            cell.font, cell.border = body_font, border
    ls.row_dimensions[1].height = 24
    ls.freeze_panes = "A2"

    wb.active = wb.sheetnames.index("Articles")
    for s in wb.worksheets:
        s.sheet_view.tabSelected = (s.title == "Articles")
    wb.save(out_path)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("source")
    ap.add_argument("output")
    ap.add_argument("--force", action="store_true", help="overwrite the output file if it already exists")
    args = ap.parse_args()

    out = Path(args.output)
    if out.exists() and not args.force:
        sys.exit(f"{out} already exists - refusing to overwrite it (it may contain hand edits). Use --force to replace it.")

    articles, variables, notes = convert(args.source)
    write_workbook(articles, variables, out)

    enabled = sum(1 for a in articles if a["Enabled"])
    print(f"Wrote {out}")
    print(f"  Articles rows : {len(articles)}  ({enabled} Enabled, {len(articles) - enabled} Disabled)")
    print(f"  Variables rows: {len(variables)}")
    print("Judgement calls made during conversion:")
    for n in notes:
        print("  -", n)


if __name__ == "__main__":
    main()
