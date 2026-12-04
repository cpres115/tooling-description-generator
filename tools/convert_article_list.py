#!/usr/bin/env python3
"""
One-time migration: the original "Art_Name_Compl_List" workbook  ->  data/article_names.xlsx

The original sheet is laid out for people (merged cells, a section-header row in the middle of
the data, multi-line format cells). This script flattens it into the clean three-sheet workbook
the Part Description Generator reads (README / Articles / Variables).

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
            variables.append({"Article_Name": name, "Variable": tok, "Description": desc})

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
    ("t", "Description_Format", "The Art_Name_Compl format, written the same way as your original list. See 'Format notation' below. TBD, N/A or blank means no format is defined yet - the engineer must then use Master Override."),
    ("t", "Examples", "Optional. One example per line (press Alt+Enter inside the cell for a new line). Shown to the engineer as ARTICLE_NAME + ART_NAME_COMPL."),
    ("t", "Comments", "Optional notes for you. Shown on the app's Article Names tab, never used to build descriptions."),
    ("h2", "Sheet: Variables  (one row per variable, per Article_Name)"),
    ("t", "Article_Name", "Must match the Article_Name on the Articles sheet."),
    ("t", "Variable", "The variable's name as written inside the brackets, WITHOUT the 'OPT.' prefix. Upper/lower case does not matter."),
    ("t", "Description", "Help text shown under the variable's entry box."),
    ("h2", "Format notation (Description_Format)"),
    ("t", "[TYPE]", "A required variable. The engineer must fill it in before the description can be saved."),
    ("t", "[OPT. MISC]", "An optional variable. If the engineer leaves it blank it is dropped from the description."),
    ("t", "Plain text", "Anything outside brackets is fixed text and always included, e.g.  [INTERFACE A] TO [INTERFACE B]  always contains the word TO."),
    ("t", "Spacing", "The app joins everything with single spaces and removes the gap left by blank optional variables."),
    ("h2", "Variants (see CABLE SHUTOFF and CRIMP DIE for working examples)"),
    ("p", "When an Article_Name needs different formats depending on a choice, add one Articles row per choice. Give every row the same Article_Name, a different label in Variant, and its own Description_Format. The engineer picks the variant first, then sees only that format's entry boxes. Put the Variable descriptions for all variants on the Variables sheet once - they are shared by Article_Name."),
    ("h2", "Adding or changing an Article_Name"),
    ("p", "1) Add (or edit) its row on the Articles sheet.  2) Add one Variables row for every [variable] in its format.  3) Set Enabled.  4) Save. The app's Article Names tab shows a 'Data check' list of any mismatches it finds (for Enabled rows)."),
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
    for i, (h, w) in enumerate(zip(["Article_Name", "Variable", "Description"], [30, 30, 110]), start=1):
        c = va.cell(row=1, column=i, value=h)
        c.font, c.fill, c.border = head_font, navy_fill, border
        c.alignment = Alignment(vertical="center")
        va.column_dimensions[get_column_letter(i)].width = w
    va.row_dimensions[1].height = 24
    for r, v in enumerate(variables, start=2):
        for i, val in enumerate([v["Article_Name"], v["Variable"], v["Description"]], start=1):
            c = va.cell(row=r, column=i, value=val)
            c.font, c.alignment, c.border = body_font, top_wrap, border
    va.freeze_panes = "A2"
    va.auto_filter.ref = f"A1:C{max(len(variables) + 1, 2)}"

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
