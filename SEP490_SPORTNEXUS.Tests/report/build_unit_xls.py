# -*- coding: utf-8 -*-
"""Sinh file Unit Test theo template FPT từ metadata test (JSON) + kết quả chạy (trx).
python build_unit_xls.py <template.xlsx> <meta.json> <results.trx> <out.xlsx> <src_dir> [module_map.json]"""
import copy
import datetime as dt
import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from collections import OrderedDict

import openpyxl
from openpyxl.utils import get_column_letter

TPL, META, TRX, OUT, SRC = sys.argv[1:6]
MODULES = json.load(open(sys.argv[6], encoding='utf-8')) if len(sys.argv) > 6 else {}
CREATOR = 'TienDV'
TODAY = dt.datetime.now().replace(hour=0, minute=0, second=0, microsecond=0)

meta = json.load(open(META, encoding='utf-8'))
ns = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
outcome = {}
for r in ET.parse(TRX).getroot().iter('{%s}UnitTestResult' % ns['t']):
    outcome[r.get('testName')] = r.get('outcome')

# [Theory]: mỗi bộ InlineData là một test case riêng (tên trong trx có kèm tham số "Ten(a: 1, b: 2)")
expanded = []
for t in meta:
    rows = [k for k in outcome if k.startswith(t['Test'] + '(')] if t['Test'] not in outcome else []
    if not rows:
        expanded.append(t)
        continue
    for k in rows:
        args = k[len(t['Test']) + 1:-1]
        args = args if len(args) <= 120 else args[:117] + '...'
        expanded.append(dict(t, Test=k, Input=(t['Input'] + ' | ' if t['Input'] else '') + args))
meta = expanded

# ---------------- số dòng code của từng hàm (để điền "Lines of code")
loc = {}
for root, _, files in os.walk(SRC):
    for f in files:
        if not f.endswith('.cs'):
            continue
        cls = f.split('.')[0]
        lines = open(os.path.join(root, f), encoding='utf-8-sig').read().split('\n')
        i = 0
        while i < len(lines):
            m = re.match(r'(\s*)public (?:async )?(?:static )?[\w<>?,\[\] ().]+? (\w+)\(', lines[i])
            if not m or ' class ' in lines[i]:
                i += 1
                continue
            ind = len(m.group(1))
            j = i + 1
            if lines[i].rstrip().endswith(';') or '=>' in lines[i]:
                n = 1
            else:
                while j < len(lines) and not (lines[j].startswith(' ' * ind + '}') and len(lines[j]) - len(lines[j].lstrip()) == ind):
                    j += 1
                n = j - i + 1
            loc[(cls, m.group(2))] = loc.get((cls, m.group(2)), 0) + n
            i = j + 1

# ---------------- gom test theo (class, function)
funcs = OrderedDict()
for t in meta:
    funcs.setdefault((t['Class'], t['Function']), []).append(t)

wb = openpyxl.load_workbook(TPL)
T = wb['Function 1']
BLANK = copy.copy(T['AZ200']._style)
REF = {k: T[k] for k in ['A2', 'C2', 'F2', 'L2', 'A6', 'A7', 'F9', 'A10', 'B10', 'C10', 'D11', 'E11', 'F11', 'B14', 'D15', 'F15', 'A31', 'B31', 'D32', 'F32', 'A39', 'B39', 'E39', 'F39', 'F40', 'F41', 'F42', 'B40']}
BORDER_COL_WIDTH = T.column_dimensions['F'].width or 4.5


def style(cell, ref):
    cell._style = copy.copy(REF[ref]._style)


def short_class(c):
    return c.replace('Service', '') or c


used_names = set()


def sheet_name(cls, fn):
    base = re.sub(r'[\\/*?:\[\]]', '_', f'{short_class(cls)}-{fn.replace("Async", "")}')
    name = base[:31]
    k = 2
    while name.lower() in used_names:
        suffix = f'~{k}'
        name = base[:31 - len(suffix)] + suffix
        k += 1
    used_names.add(name.lower())
    return name


def build_sheet(code, cls, fn, tests):
    ws = wb.copy_worksheet(T)
    ws.title = sheet_name(cls, fn)
    # xóa phần ma trận mẫu (từ dòng 9)
    for row in ws.iter_rows(min_row=9, max_row=max(ws.max_row, 60), max_col=max(ws.max_column, 30)):
        for c in row:
            c.value = None
            c._style = copy.copy(BLANK)
    for k in range(9, max(ws.max_row, 60) + 1):
        ws.row_dimensions[k].height = None
    ws.column_dimensions['D'].width = 58
    for rng in list(ws.merged_cells.ranges):
        if rng.min_row >= 9:
            ws.unmerge_cells(str(rng))
    ws['C2'] = code
    ws['L2'] = fn
    ws['C3'] = CREATOR
    ws['L3'] = CREATOR
    ws['C4'] = loc.get((cls, fn), 0) or 1
    ws['C5'] = f'{cls}.{fn}: ' + MODULES.get(f'{cls}.{fn}', {}).get('desc', 'Kiểm tra các nhánh xử lý và thông báo trả về của hàm')
    n = len(tests)
    cols = [get_column_letter(6 + i) for i in range(n)]
    last_col = get_column_letter(max(6 + n - 1, 20))
    for i, col in enumerate(cols):
        ws.column_dimensions[col].width = BORDER_COL_WIDTH
        c = ws[f'{col}9']
        c.value = f'UTCID{i + 1:02d}'
        style(c, 'F9')

    r = 10
    ws[f'A{r}'] = 'Condition'
    style(ws[f'A{r}'], 'A10')
    ws[f'B{r}'] = 'Precondition '
    style(ws[f'B{r}'], 'B10')
    r += 1

    def value_rows(label, ref_label, values_of, start):
        """Ghi một nhóm (nhãn + các giá trị) và đánh dấu 'O' cho test có giá trị đó."""
        rr = start
        if label:
            ws[f'B{rr}'] = label
            style(ws[f'B{rr}'], ref_label)
            rr += 1
        distinct = []
        for t in tests:
            for v in values_of(t):
                if v not in distinct:
                    distinct.append(v)
        for v in distinct:
            ws[f'D{rr}'] = v
            style(ws[f'D{rr}'], 'D11')
            for i, t in enumerate(tests):
                c = ws[f'{cols[i]}{rr}']
                style(c, 'F15')
                if v in values_of(t):
                    c.value = 'O'
            rr += 1
        return rr

    split = lambda s: [x.strip() for x in s.split('|') if x.strip()]
    r = value_rows(None, 'B10', lambda t: ['Can connect with server'] + split(t['Pre']), r)
    r = value_rows('Input', 'B14', lambda t: split(t['Input']) or ['(không có tham số đặc biệt)'], r)
    for k in range(11, r + 1):
        style(ws[f'A{k}'], 'A10')
    cond_end = r
    r += 1
    ws[f'A{r}'] = 'Confirm'
    style(ws[f'A{r}'], 'A31')
    ws[f'B{r}'] = 'Return'
    style(ws[f'B{r}'], 'B31')
    r = value_rows(None, 'B31', lambda t: [t['Ret']] if t['Ret'] else [], r + 1)
    ws[f'B{r}'] = 'Exception'
    style(ws[f'B{r}'], 'B31')
    r = value_rows(None, 'B31', lambda t: [t['Exc']] if t['Exc'] else [], r + 1)
    ws[f'B{r}'] = 'Log message'
    style(ws[f'B{r}'], 'B31')
    r = value_rows(None, 'B31', lambda t: [t['Msg']] if t['Msg'] else [], r + 1)

    for k in range(cond_end + 2, r):
        style(ws[f'A{k}'], 'A31')
    res = r + 1
    labels = [('Type(N : Normal, A : Abnormal, B : Boundary)', 'E39'), ('Passed/Failed', 'F40'), ('Executed Date', 'F41'), ('Defect ID', 'F42')]
    ws[f'A{res}'] = 'Result'
    style(ws[f'A{res}'], 'A39')
    fails = []
    for k, (lab, ref) in enumerate(labels):
        rr = res + k
        ws[f'B{rr}'] = lab
        style(ws[f'B{rr}'], 'B39')
        ws.merge_cells(f'B{rr}:D{rr}')
        for i, t in enumerate(tests):
            c = ws[f'{cols[i]}{rr}']
            style(c, ref)
            o = outcome.get(t['Test'])
            if k == 0:
                c.value = t['Type']
            elif k == 1:
                c.value = 'P' if o == 'Passed' else ('F' if o == 'Failed' else '')
            elif k == 2:
                c.value = TODAY if o else None
                c.number_format = 'dd/mm/yyyy'
                al = copy.copy(c.alignment)
                al.textRotation = 90
                c.alignment = al
            elif k == 3 and o == 'Failed':
                c.value = DEFECTS.get(t['Test'], '')
                al = copy.copy(c.alignment)
                al.textRotation = 90
                al.wrap_text = False
                c.alignment = al
                fails.append(t)
    ws.row_dimensions[res + 2].height = 62
    tr, pr = res, res + 1
    ws['A7'] = f'=COUNTIF(F{pr}:HQ{pr},"P")'
    ws['C7'] = f'=COUNTIF(F{pr}:HQ{pr},"F")'
    ws['F7'] = '=SUM(O7,- A7,- C7)'
    ws['L7'] = f'=COUNTIF(E{tr}:HQ{tr},"N")'
    ws['M7'] = f'=COUNTIF(E{tr}:HQ{tr},"A")'
    ws['N7'] = f'=COUNTIF(E{tr}:HQ{tr},"B")'
    ws['O7'] = '=COUNTA(E9:HT9)'
    ws.freeze_panes = 'F10'
    return ws.title


# Defect ID cho test thất bại (đánh số theo thứ tự)
DEFECTS = {}
for t in meta:
    if outcome.get(t['Test']) == 'Failed':
        DEFECTS[t['Test']] = f'UT-DEF-{len(DEFECTS) + 1:03d}'

rows = []
for idx, ((cls, fn), tests) in enumerate(funcs.items(), 1):
    code = f'UT{idx:03d}'
    name = build_sheet(code, cls, fn, tests)
    rows.append((idx, cls, fn, code, name, tests))

# ---------------- Functions
F = wb['Functions']
ref_row = [copy.copy(F.cell(11, c)._style) for c in range(1, 9)]
for row in F.iter_rows(min_row=11, max_row=F.max_row):
    for c in row:
        c.value = None
for idx, cls, fn, code, name, tests in rows:
    r = 10 + idx
    info = MODULES.get(f'{cls}.{fn}', {})
    vals = [idx, info.get('module', MODULES.get(cls, {}).get('module', cls)), cls, fn, code, name,
            info.get('desc', ''), info.get('pre', 'Database test đã chạy đủ migration; dịch vụ ngoài dùng bản giả')]
    for c, v in enumerate(vals, 1):
        cell = F.cell(r, c, v)
        cell._style = copy.copy(ref_row[c - 1])
    F.cell(r, 6).hyperlink = f"#'{name}'!A1"
    F.cell(r, 4).value = f'=HYPERLINK("#\'{name}\'!A1","{fn}")'
F['E7'] = ('1. Server: .NET 10 (xUnit 2.9.2), Windows 11\n2. Database: PostgreSQL 18.6 + PostGIS (database test riêng cho mỗi lớp test, sao chép từ template đã chạy đủ migration)\n'
           '3. Dịch vụ ngoài (PayOS, Firebase, Gemini, Cloudinary, SMTP, FCM, SignalR) thay bằng bản giả')
F['E6'] = 100

# ---------------- Statistics
S = wb['Statistics']
st_row = [copy.copy(S.cell(12, c)._style) for c in range(1, 10)]
st_tot = [copy.copy(S.cell(17, c)._style) for c in range(1, 10)]
st_cov = {(r, c): copy.copy(S.cell(r, c)._style) for r in range(19, 24) for c in range(1, 10)}
for row in S.iter_rows(min_row=12, max_row=S.max_row):
    for c in row:
        c.value = None
for idx, cls, fn, code, name, tests in rows:
    r = 11 + idx
    q = f"'{name}'"
    vals = [idx, code, f'={q}!A7', f'={q}!C7', f'={q}!F7', f'={q}!L7', f'={q}!M7', f'={q}!N7', f'={q}!O7']
    for c, v in enumerate(vals, 1):
        cell = S.cell(r, c, v)
        cell._style = copy.copy(st_row[c - 1])
last = 11 + len(rows)
tot = last + 2
for c in range(1, 10):
    S.cell(tot, c)._style = copy.copy(st_tot[c - 1])
S.cell(tot, 2, 'Sub total')
for c in range(3, 10):
    col = get_column_letter(c)
    S.cell(tot, c, f'=SUM({col}12:{col}{last})')
cov = [('Test coverage', f'=(C{tot}+D{tot})*100/(I{tot})'), ('Test successful coverage', f'=C{tot}*100/(I{tot})'),
       ('Normal case', f'=F{tot}*100/I{tot}'), ('Abnormal case', f'=G{tot}*100/I{tot}'), ('Boundary case', f'=H{tot}*100/I{tot}')]
for k, (lab, f) in enumerate(cov):
    r = tot + 2 + k
    for c in range(1, 10):
        S.cell(r, c)._style = copy.copy(st_cov[(19 + k, c)])
    S.cell(r, 2, lab)
    S.cell(r, 4, f)
    S.cell(r, 5, '%')
from openpyxl.chart.reference import Reference
for ch in S._charts:
    first = ch.series[0]
    cols = 'F:H' if '$F$' in first.val.numRef.f else 'C:E'
    a, b = cols.split(':')
    first.val.numRef.f = f'Statistics!${a}${tot}:${b}${tot}'
    ch.series = [first]
    h = ch.anchor.to.row - ch.anchor._from.row
    ch.anchor._from.row = tot + 8
    ch.anchor.to.row = tot + 8 + h
S['B7'] = ('Unit test tầng Service + Helper của backend SportNexus (ASP.NET Core .NET 10). '
           f'{len(rows)} hàm, {len(meta)} test case, chạy ngày {TODAY:%d/%m/%Y}.')
S['F4'] = CREATOR
S['F5'] = CREATOR
S['F6'] = TODAY.strftime('%d/%m/%Y')

# ---------------- Cover
C = wb['Cover']
C['B4'] = 'SportNexus - Multi-Sport Booking, Matchmaking, and Community Platform'
C['B5'] = 'GFA26SE90'
C['B6'] = '=B5&"_"&"Unit Test"&"_"&"v1.0"'
C['F4'] = CREATOR
C['F5'] = TODAY.strftime('%d/%m/%Y')
C['F6'] = '1.0'
C['A11'] = TODAY.strftime('%d/%m/%Y')
C['B11'] = '1.0'
C['C11'] = 'Unit Test'
C['D11'] = 'A'
C['E11'] = f'Unit test toàn bộ tầng Service và Helper của backend: {len(rows)} hàm, {len(meta)} test case'
C['F11'] = 'Report 3 (SRS), Report 4 (SDD), mã nguồn SEP490_SPORTNEXUS_BE'

for n in ['Function 1', 'Function 2', 'Function3', 'Example']:
    if n in wb.sheetnames:
        del wb[n]
wb.save(OUT)
passed = sum(1 for t in meta if outcome.get(t['Test']) == 'Passed')
failed = sum(1 for t in meta if outcome.get(t['Test']) == 'Failed')
print(f'functions={len(rows)} cases={len(meta)} passed={passed} failed={failed} untested={len(meta) - passed - failed}')
for t in meta:
    if outcome.get(t['Test']) == 'Failed':
        print('FAILED', DEFECTS[t['Test']], t['Test'])
