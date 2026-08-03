from __future__ import annotations

import re
from datetime import date
from pathlib import Path

from docx import Document
from docx.enum.section import WD_SECTION
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_CELL_VERTICAL_ALIGNMENT
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.shared import Inches, Pt, RGBColor


ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / "docs"
OUT = DOCS / "Documentacion_Cipher_Reto_Postcuantico.docx"
LOGO = ROOT / "web" / "wwwroot" / "images" / "cipher-logo.png"

SOURCE_FILES = [
    ("Cumplimiento del reto", DOCS / "CUMPLIMIENTO_RETO.md"),
    ("Como correr offline", DOCS / "COMO_CORRER_OFFLINE.md"),
    ("Mapa tecnico de la aplicacion", DOCS / "MAPA_TECNICO_APLICACION.md"),
    ("Guia de presentacion", DOCS / "GUIA_PRESENTACION.md"),
    ("Arquitectura hibrida", DOCS / "ARQUITECTURA_HIBRIDA.md"),
    ("Integrar SDK desktop", DOCS / "INTEGRAR_SDK_DESKTOP.md"),
]


BLUE = RGBColor(31, 78, 121)
LIGHT_BLUE = "E8EEF5"
LIGHT_GRAY = "F2F4F7"
MID_GRAY = RGBColor(90, 90, 90)
BLACK = RGBColor(0, 0, 0)


def set_cell_shading(cell, fill: str) -> None:
    tc_pr = cell._tc.get_or_add_tcPr()
    shd = tc_pr.find(qn("w:shd"))
    if shd is None:
        shd = OxmlElement("w:shd")
        tc_pr.append(shd)
    shd.set(qn("w:fill"), fill)


def set_cell_margins(cell, top=80, start=120, bottom=80, end=120) -> None:
    tc = cell._tc
    tc_pr = tc.get_or_add_tcPr()
    tc_mar = tc_pr.first_child_found_in("w:tcMar")
    if tc_mar is None:
        tc_mar = OxmlElement("w:tcMar")
        tc_pr.append(tc_mar)
    for m, v in [("top", top), ("start", start), ("bottom", bottom), ("end", end)]:
        node = tc_mar.find(qn(f"w:{m}"))
        if node is None:
            node = OxmlElement(f"w:{m}")
            tc_mar.append(node)
        node.set(qn("w:w"), str(v))
        node.set(qn("w:type"), "dxa")


def set_table_width(table, widths_inches: list[float]) -> None:
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = False
    for row in table.rows:
        for idx, width in enumerate(widths_inches):
            if idx < len(row.cells):
                row.cells[idx].width = Inches(width)


def set_run_font(run, size=None, bold=None, italic=None, color=None, font="Calibri") -> None:
    run.font.name = font
    run._element.rPr.rFonts.set(qn("w:ascii"), font)
    run._element.rPr.rFonts.set(qn("w:hAnsi"), font)
    if size is not None:
        run.font.size = Pt(size)
    if bold is not None:
        run.bold = bold
    if italic is not None:
        run.italic = italic
    if color is not None:
        run.font.color.rgb = color


def setup_document() -> Document:
    doc = Document()
    section = doc.sections[0]
    section.top_margin = Inches(1)
    section.bottom_margin = Inches(1)
    section.left_margin = Inches(1)
    section.right_margin = Inches(1)
    section.header_distance = Inches(0.49)
    section.footer_distance = Inches(0.49)

    styles = doc.styles
    normal = styles["Normal"]
    normal.font.name = "Calibri"
    normal._element.rPr.rFonts.set(qn("w:ascii"), "Calibri")
    normal._element.rPr.rFonts.set(qn("w:hAnsi"), "Calibri")
    normal.font.size = Pt(11)
    normal.paragraph_format.space_after = Pt(6)
    normal.paragraph_format.line_spacing = 1.10

    for name, size, color, before, after in [
        ("Heading 1", 16, BLUE, 16, 8),
        ("Heading 2", 13, BLUE, 12, 6),
        ("Heading 3", 12, RGBColor(31, 77, 120), 8, 4),
    ]:
        style = styles[name]
        style.font.name = "Calibri"
        style._element.rPr.rFonts.set(qn("w:ascii"), "Calibri")
        style._element.rPr.rFonts.set(qn("w:hAnsi"), "Calibri")
        style.font.size = Pt(size)
        style.font.color.rgb = color
        style.font.bold = True
        style.paragraph_format.space_before = Pt(before)
        style.paragraph_format.space_after = Pt(after)
        style.paragraph_format.keep_with_next = True

    return doc


def add_footer(section) -> None:
    footer = section.footer.paragraphs[0]
    footer.alignment = WD_ALIGN_PARAGRAPH.RIGHT
    run = footer.add_run("Cipher - Sistema de Licencias Postcuantico")
    set_run_font(run, size=9, color=MID_GRAY)
    run = footer.add_run("  |  Pagina ")
    set_run_font(run, size=9, color=MID_GRAY)
    fld_begin = OxmlElement("w:fldChar")
    fld_begin.set(qn("w:fldCharType"), "begin")
    instr = OxmlElement("w:instrText")
    instr.set(qn("xml:space"), "preserve")
    instr.text = "PAGE"
    fld_end = OxmlElement("w:fldChar")
    fld_end.set(qn("w:fldCharType"), "end")
    r = footer.add_run()
    r._r.append(fld_begin)
    r._r.append(instr)
    r._r.append(fld_end)


def add_cover(doc: Document) -> None:
    if LOGO.exists():
        p = doc.add_paragraph()
        p.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p.add_run().add_picture(str(LOGO), width=Inches(1.55))

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(24)
    p.paragraph_format.space_after = Pt(4)
    r = p.add_run("Cipher")
    set_run_font(r, size=30, bold=True, color=BLACK)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_after = Pt(12)
    r = p.add_run("Sistema de Validacion de Licencias Postcuantico")
    set_run_font(r, size=18, color=BLUE)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r = p.add_run("Documentacion tecnica, cumplimiento del reto y guia de presentacion")
    set_run_font(r, size=12, color=MID_GRAY)

    doc.add_paragraph()
    table = doc.add_table(rows=4, cols=2)
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    set_table_width(table, [1.7, 4.4])
    items = [
        ("Proyecto", "Cipher - Sistema de licenciamiento postcuantico"),
        ("Reto", "Sistema de Validacion PostCuantico"),
        ("Entorno", "ASP.NET Core MVC, SQL Server, WPF, SDK .NET"),
        ("Fecha", date.today().strftime("%d/%m/%Y")),
    ]
    for row, (label, value) in zip(table.rows, items):
        for cell in row.cells:
            set_cell_margins(cell)
            cell.vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
        set_cell_shading(row.cells[0], LIGHT_GRAY)
        rp = row.cells[0].paragraphs[0]
        rr = rp.add_run(label)
        set_run_font(rr, bold=True, color=BLACK)
        rp = row.cells[1].paragraphs[0]
        rr = rp.add_run(value)
        set_run_font(rr, color=BLACK)

    p = doc.add_paragraph()
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    p.paragraph_format.space_before = Pt(34)
    r = p.add_run("Documento preparado para exposicion y defensa tecnica del reto.")
    set_run_font(r, size=10.5, italic=True, color=MID_GRAY)

    doc.add_page_break()


def add_index(doc: Document) -> None:
    doc.add_heading("Indice", level=1)
    p = doc.add_paragraph()
    p.add_run(
        "Este indice resume los apartados incluidos. Word puede actualizar campos de pagina si se requiere un indice automatico."
    )
    p.paragraph_format.space_after = Pt(10)

    table = doc.add_table(rows=1, cols=2)
    set_table_width(table, [0.7, 5.8])
    hdr = table.rows[0].cells
    hdr[0].text = "No."
    hdr[1].text = "Apartado"
    for cell in hdr:
        set_cell_shading(cell, LIGHT_BLUE)
        set_cell_margins(cell)
        for paragraph in cell.paragraphs:
            for run in paragraph.runs:
                set_run_font(run, bold=True)
    for i, (title, _) in enumerate(SOURCE_FILES, start=1):
        cells = table.add_row().cells
        cells[0].text = str(i)
        cells[1].text = title
        for cell in cells:
            set_cell_margins(cell)
            cell.vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
        cells[0].paragraphs[0].alignment = WD_ALIGN_PARAGRAPH.CENTER

    doc.add_page_break()


def clean_inline(text: str) -> str:
    text = re.sub(r"\*\*(.*?)\*\*", r"\1", text)
    text = re.sub(r"`([^`]+)`", r"\1", text)
    text = text.replace("&gt;", ">").replace("&lt;", "<").replace("&amp;", "&")
    return text


def add_rich_paragraph(doc: Document, text: str, style=None, bullet=False, number=False) -> None:
    if bullet:
        p = doc.add_paragraph(style="List Bullet")
    elif number:
        p = doc.add_paragraph(style="List Number")
    else:
        p = doc.add_paragraph(style=style)
    p.paragraph_format.space_after = Pt(6)

    pattern = re.compile(r"(\*\*.*?\*\*|`.*?`)")
    pos = 0
    for match in pattern.finditer(text):
        if match.start() > pos:
            run = p.add_run(clean_inline(text[pos:match.start()]))
            set_run_font(run)
        token = match.group(0)
        if token.startswith("**"):
            run = p.add_run(token[2:-2])
            set_run_font(run, bold=True)
        elif token.startswith("`"):
            run = p.add_run(token[1:-1])
            set_run_font(run, font="Consolas", size=9.5, color=RGBColor(45, 45, 45))
        pos = match.end()
    if pos < len(text):
        run = p.add_run(clean_inline(text[pos:]))
        set_run_font(run)


def add_code_block(doc: Document, lines: list[str]) -> None:
    if not lines:
        return
    p = doc.add_paragraph()
    p.paragraph_format.left_indent = Inches(0.2)
    p.paragraph_format.right_indent = Inches(0.2)
    p.paragraph_format.space_before = Pt(4)
    p.paragraph_format.space_after = Pt(8)
    text = "\n".join(lines)
    run = p.add_run(text)
    set_run_font(run, font="Consolas", size=8.8, color=RGBColor(35, 35, 35))


def split_table_row(line: str) -> list[str]:
    stripped = line.strip().strip("|")
    return [clean_inline(part.strip()) for part in stripped.split("|")]


def is_separator(line: str) -> bool:
    cells = split_table_row(line)
    return bool(cells) and all(re.fullmatch(r":?-{3,}:?", c.strip()) for c in cells)


def add_markdown_table(doc: Document, rows: list[list[str]]) -> None:
    if not rows:
        return
    cols = max(len(row) for row in rows)
    table = doc.add_table(rows=len(rows), cols=cols)
    table.style = "Table Grid"
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = False
    widths = [6.5 / cols] * cols
    set_table_width(table, widths)
    for r_idx, row in enumerate(rows):
        for c_idx in range(cols):
            cell = table.rows[r_idx].cells[c_idx]
            set_cell_margins(cell, top=90, bottom=90, start=120, end=120)
            cell.vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
            text = row[c_idx] if c_idx < len(row) else ""
            para = cell.paragraphs[0]
            para.paragraph_format.space_after = Pt(0)
            run = para.add_run(text)
            set_run_font(run, size=9.2, bold=(r_idx == 0), color=BLACK)
            if r_idx == 0:
                set_cell_shading(cell, LIGHT_BLUE)
    doc.add_paragraph()


def add_markdown_content(doc: Document, markdown: str, chapter_title: str) -> None:
    doc.add_heading(chapter_title, level=1)
    lines = markdown.splitlines()
    in_code = False
    code_lines: list[str] = []
    table_rows: list[list[str]] = []
    pending_number = False

    def flush_table():
        nonlocal table_rows
        if table_rows:
            add_markdown_table(doc, table_rows)
            table_rows = []

    def flush_code():
        nonlocal code_lines
        if code_lines:
            add_code_block(doc, code_lines)
            code_lines = []

    for raw in lines:
        line = raw.rstrip()
        stripped = line.strip()
        if stripped.startswith("```"):
            if in_code:
                flush_code()
                in_code = False
            else:
                flush_table()
                in_code = True
            continue
        if in_code:
            code_lines.append(line)
            continue

        if stripped.startswith("|") and stripped.endswith("|"):
            if is_separator(stripped):
                continue
            table_rows.append(split_table_row(stripped))
            continue
        else:
            flush_table()

        if not stripped:
            pending_number = False
            continue

        heading = re.match(r"^(#{1,6})\s+(.*)$", stripped)
        if heading:
            level = min(len(heading.group(1)), 3)
            text = clean_inline(heading.group(2))
            doc.add_heading(text, level=level)
            pending_number = False
            continue

        bullet = re.match(r"^[-*]\s+(.*)$", stripped)
        if bullet:
            add_rich_paragraph(doc, bullet.group(1), bullet=True)
            pending_number = False
            continue

        numbered = re.match(r"^\d+\.\s+(.*)$", stripped)
        if numbered:
            add_rich_paragraph(doc, numbered.group(1), number=True)
            pending_number = True
            continue

        # Mermaid arrows and ASCII trees read better as code-like text.
        if any(token in stripped for token in ["-->", "->", "├", "└", "│"]):
            add_code_block(doc, [stripped])
            continue

        add_rich_paragraph(doc, stripped)
        pending_number = False

    flush_table()
    flush_code()


def main() -> None:
    doc = setup_document()
    add_footer(doc.sections[0])
    add_cover(doc)

    new_section = doc.add_section(WD_SECTION.NEW_PAGE)
    add_footer(new_section)
    add_index(doc)

    for idx, (title, path) in enumerate(SOURCE_FILES):
        if idx:
            doc.add_page_break()
        text = path.read_text(encoding="utf-8")
        # Avoid repeating the original top H1 immediately under the chapter title.
        text = re.sub(r"^# .+?\n+", "", text, count=1)
        add_markdown_content(doc, text, title)

    doc.core_properties.title = "Documentacion Cipher - Reto Postcuantico"
    doc.core_properties.subject = "Cumplimiento del reto, arquitectura, modo offline y presentacion"
    doc.core_properties.author = "Cipher"
    doc.save(OUT)
    print(OUT)


if __name__ == "__main__":
    main()
