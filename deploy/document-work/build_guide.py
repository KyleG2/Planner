from pathlib import Path
import re
from docx import Document
from docx.shared import Inches, Pt, RGBColor
from docx.oxml import OxmlElement
from docx.oxml.ns import qn
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_CELL_VERTICAL_ALIGNMENT

root = Path(__file__).resolve().parents[1]
doc = Document()
sec = doc.sections[0]
sec.page_width, sec.page_height = Inches(8.27), Inches(11.69)
sec.top_margin = sec.bottom_margin = Inches(.68)
sec.left_margin = sec.right_margin = Inches(.70)
sec.footer_distance = Inches(.30)
styles = doc.styles
for name in ('Normal', 'Title', 'Subtitle', 'Heading 1', 'Heading 2', 'Heading 3'):
    styles[name].font.name = 'Calibri'
    styles[name].font.color.rgb = RGBColor(0, 0, 0)
styles['Normal'].font.size = Pt(10.5)
styles['Normal'].paragraph_format.space_after = Pt(6)
styles['Normal'].paragraph_format.line_spacing = 1.03
styles['Title'].font.size = Pt(27)
styles['Title'].paragraph_format.space_after = Pt(12)
styles['Heading 1'].font.size = Pt(19)
styles['Heading 1'].paragraph_format.space_before = Pt(0)
styles['Heading 1'].paragraph_format.space_after = Pt(10)
styles['Heading 2'].font.size = Pt(12)
styles['Heading 2'].paragraph_format.space_before = Pt(9)
styles['Heading 2'].paragraph_format.space_after = Pt(5)
cs = styles.add_style('Command', 1)
cs.font.name = 'Consolas'; cs.font.size = Pt(8.2)
cs.paragraph_format.space_before = Pt(3)
cs.paragraph_format.space_after = Pt(7)
cs.paragraph_format.line_spacing = 1.05
cs.paragraph_format.keep_together = True
doc.core_properties.title = 'Planner app update guide'
doc.core_properties.subject = 'Personal deployment handbook for the private Planner VPS'
doc.core_properties.author = 'Kyle'

def inline(p, text):
    for n, part in enumerate(text.split('**')):
        run = p.add_run(part); run.bold = bool(n % 2)

def table(lines):
    rows = [[c.strip() for c in line.strip().strip('|').split('|')] for line in lines]
    rows = [row for row in rows if not all(re.fullmatch(r'[-:]+', cell) for cell in row)]
    t = doc.add_table(rows=0, cols=2); t.alignment = WD_TABLE_ALIGNMENT.CENTER; t.autofit = False
    t.columns[0].width, t.columns[1].width = Inches(2.28), Inches(4.59)
    for i, row in enumerate(rows):
        cells = t.add_row().cells
        cells[0].width, cells[1].width = Inches(2.28), Inches(4.59)
        for j, val in enumerate(row):
            cells[j].vertical_alignment = WD_CELL_VERTICAL_ALIGNMENT.CENTER
            p = cells[j].paragraphs[0]
            p.paragraph_format.space_after = p.paragraph_format.space_before = Pt(.5)
            r = p.add_run(val); r.font.size = Pt(9.3); r.bold = (i == 0)
            props = cells[j]._tc.get_or_add_tcPr()
            sh = OxmlElement('w:shd'); sh.set(qn('w:fill'), 'E3EAF0' if i == 0 else 'FFFFFF'); props.append(sh)
            margins = OxmlElement('w:tcMar')
            for edge in ('top','bottom','left','right'):
                e = OxmlElement('w:'+edge); e.set(qn('w:w'),'85'); e.set(qn('w:type'),'dxa'); margins.append(e)
            props.append(margins)
            cb = OxmlElement('w:tcBorders')
            for edge in ('top','left','bottom','right'):
                e = OxmlElement('w:'+edge); e.set(qn('w:val'),'single'); e.set(qn('w:sz'),'4'); e.set(qn('w:color'),'D9D9D9'); cb.append(e)
            props.append(cb)
        trpr = t.rows[-1]._tr.get_or_add_trPr(); trpr.append(OxmlElement('w:cantSplit'))
        if i == 0: trpr.append(OxmlElement('w:tblHeader'))
    borders = OxmlElement('w:tblBorders')
    for edge in ('top','left','bottom','right','insideH','insideV'):
        e = OxmlElement('w:'+edge); e.set(qn('w:val'),'single'); e.set(qn('w:sz'),'4'); e.set(qn('w:color'),'D9D9D9'); borders.append(e)
    t._tbl.tblPr.append(borders)
    doc.add_paragraph().paragraph_format.space_after = Pt(0)

lines = (root / 'UPDATE-GUIDE.md').read_text(encoding='utf-8').splitlines()
i = 0
while i < len(lines):
    line = lines[i]
    if not line.strip(): i += 1; continue
    if line == '<!-- page -->': doc.add_page_break()
    elif line.startswith('```'):
        i += 1; block = []
        while i < len(lines) and not lines[i].startswith('```'):
            block.append(lines[i]); i += 1
        doc.add_paragraph('\n'.join(block), 'Command')
    elif line.startswith('|'):
        block = []
        while i < len(lines) and lines[i].startswith('|'):
            block.append(lines[i]); i += 1
        table(block); continue
    elif line.startswith('# '): doc.add_paragraph(line[2:], 'Title' if i == 0 else 'Heading 1')
    elif line.startswith('## '): doc.add_paragraph(line[3:], 'Heading 2')
    elif line.startswith('- '): inline(doc.add_paragraph(style='List Bullet'), line[2:])
    else: inline(doc.add_paragraph(), line)
    i += 1
footer = sec.footer.paragraphs[0]; footer.alignment = WD_ALIGN_PARAGRAPH.RIGHT
r = footer.add_run('Planner update guide  |  '); r.font.size = Pt(8)
field = OxmlElement('w:fldSimple'); field.set(qn('w:instr'), 'PAGE'); footer._p.append(field)
output = root / 'Planner-Update-Guide.docx'
for tree in (doc.styles.element, doc.element):
    for border in list(tree.xpath('.//w:pBdr')):
        border.getparent().remove(border)
doc.save(output)
print(output)
