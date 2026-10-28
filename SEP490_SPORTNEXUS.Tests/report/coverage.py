# -*- coding: utf-8 -*-
"""So danh sách hàm của mọi interface service với các hàm đã có test case (meta.json).
python coverage.py <IServices dir> <Implementations dir> <meta.json> [thư mục hiện thực khác ...]"""
import json
import os
import re
import sys

idir, impl, meta = sys.argv[1:4]
impl_dirs = [impl] + sys.argv[4:]
tested = {}
for t in json.load(open(meta, encoding='utf-8')):
    tested.setdefault(t['Class'], set()).add(t['Function'])

# interface -> lớp hiện thực
impl_of = {}
for d in impl_dirs:
    for f in os.listdir(d):
        if not f.endswith('.cs'):
            continue
        src = open(os.path.join(d, f), encoding='utf-8-sig').read()
        for m in re.finditer(r'class (\w+)\s*(?:\([^)]*\))?\s*:\s*([\w, <>]+)', src):
            for i in re.findall(r'\bI\w+', m.group(2)):
                impl_of.setdefault(i, []).append(m.group(1))

missing, total = [], 0
for f in sorted(os.listdir(idir)):
    src = open(os.path.join(idir, f), encoding='utf-8-sig').read()
    for m in re.finditer(r'interface (\w+)\s*\{(.*?)\n    \}', src, re.S):
        iface, body = m.group(1), m.group(2)
        classes = impl_of.get(iface, [iface[1:]])
        for fn in re.findall(r'^\s*(?:Task(?:<.*?>)?|ApiResponse<.*?>|int|bool|string\??|void)\s+(\w+)\s*\(', body, re.M):
            total += 1
            if not any(fn in tested.get(c, set()) for c in classes):
                missing.append(f'{classes[0]}.{fn}')
print(f'interface functions: {total}, tested: {total - len(missing)}, missing: {len(missing)}')
for x in missing:
    print('  ', x)
