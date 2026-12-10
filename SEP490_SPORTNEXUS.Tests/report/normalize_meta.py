# -*- coding: utf-8 -*-
"""Chuẩn hóa Class/Function trong meta.json về lớp + hàm thật của mã nguồn (ghi đè meta.json).
Class mặc định lấy từ tên lớp test (vd ShopFlowTests -> ShopFlow), Function có thể ghép "A / B", "A + B", "A (ghi chú)".
Lấy hàm đầu tiên, rồi tìm lớp mã nguồn khai báo hàm đó (ưu tiên lớp có tên gần với lớp test / ghi chú).
python normalize_meta.py <meta.json> <thư mục nguồn ...>"""
import json
import os
import re
import sys

META, SRC_DIRS = sys.argv[1], sys.argv[2:]

# Ghi chú trong ngoặc -> lớp service (khi tên hàm trùng ở nhiều lớp)
HINTS = {
    'voucher': 'VoucherService', 'rút tiền': 'WithdrawalService', 'withdrawals': 'WithdrawalService',
    'facilityreview': 'FacilityReviewService', 'đánh giá cơ sở': 'AdminFacilityReviewService',
    'cơ sở': 'AdminFacilityService', 'khóa giải': 'AdminTournamentService', 'mở khóa giải': 'AdminTournamentService',
    'kèo đội': 'LfgService', 'court-blocks': 'TournamentCourtService', 'admin': None,
}

# Các test mà tên lớp test / tên hàm không suy ra được lớp: (lớp test, hàm) -> lớp
OVERRIDES = {
    ('AdminUserManagementFix', 'CreateAsync'): 'AccountService', ('AdminUserManagementFix', 'DeleteAsync'): 'AccountService',
    ('AdminUserManagementFix', 'GetAllAsync'): 'AccountService', ('AdminUserManagementFix', 'UpdateAsync'): 'AccountService',
    ('AdminFinanceFix', 'GetAllAsync'): 'WithdrawalService', ('CheckInWindow', 'UpdateSettingsAsync'): 'AdminFairPlayService',
    ('OwnerBusinessFix', 'ProcessDueAsync'): 'TournamentService', ('PostGisDistance', 'CreateAsync'): 'LfgService',
    ('FairPlayAntiBombing', 'SeedSystemAccount'): 'Database (Migration)', ('TeamFlowFix', 'DB'): 'Database (Migration)',
    ('PostGisDistance', 'FacilityLocationGeographyGist'): 'Database (Migration)',
    ('FacilityReviewService', 'CreateAsync'): 'FacilityReviewService',  # CreateAsync_12 tạo kèo LFG trước khi đánh giá
}
KEYWORDS = {'static', 'async', 'override', 'virtual', 'new', 'public', 'internal', 'readonly', 'unsafe', 'extern', 'sealed', 'abstract'}

def method_name(line):
    """Tên hàm của một dòng khai báo public/internal (bỏ qua kiểu trả về dạng tuple, generic)."""
    if not re.match(r'\s*(?:public|internal)\s', line) or re.search(r'\b(?:class|record|struct|interface)\b', line):
        return None
    depth = 0
    for i, ch in enumerate(line):
        if ch in '(<':
            if ch == '(' and depth == 0:
                m = re.search(r'(\w+)\s*(?:<[^()]*>)?\s*$', line[:i])
                if m and m.group(1) not in KEYWORDS and '=' not in line[:i]:
                    return m.group(1)
            depth += 1
        elif ch in ')>':
            depth = max(depth - 1, 0)
        elif ch in '=;{':
            return None
    return None


# hàm -> các lớp khai báo hàm đó
owners = {}
files_of = {}  # lớp -> file (tên lớp chính) khai báo nó
for d in SRC_DIRS:
    for root, dirs, files in os.walk(d):
        dirs[:] = [x for x in dirs if x not in ('bin', 'obj')]
        for f in files:
            if not f.endswith('.cs'):
                continue
            cls = f.split('.')[0]  # mỗi file một lớp chính (lớp partial: Ten.Phan.cs)
            for line in open(os.path.join(root, f), encoding='utf-8-sig'):
                name = method_name(line)
                if name:
                    owners.setdefault(name, set()).add(cls)
                    continue
                m = re.search(r'^\s*(?:public |internal )?(?:static |sealed |partial )*class (\w+)', line)
                if m:
                    files_of.setdefault(m.group(1), set()).add(cls)


def words(s):
    return set(re.findall(r'[A-Z][a-z]+|[a-z]+', s))


# Lớp service mà thân hàm test thật sự gọi: "Nt.GetStatisticsAsync(" với "IAdminNotificationService Nt => Svc<...>()",
# hoặc "Svc<IWalletService>().GetAsync(" -> (lớp test, tên method test) -> {tên hàm: lớp}
TEST_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
called = {}
infra_alias = {}
for f in sorted(os.listdir(TEST_DIR), key=lambda x: x != 'Infra.cs'):
    if not f.endswith('.cs'):
        continue
    src = open(os.path.join(TEST_DIR, f), encoding='utf-8-sig').read()

    def aliases(text, base):
        a = dict(base)
        for m in re.finditer(r'\b(\w+)\s*=>\s*Svc<(I\w+)>\(\)', text):
            a[m.group(1)] = m.group(2)
        return a
    if f == 'Infra.cs':
        infra_alias = aliases(src, {})
        continue
    heads = list(re.finditer(r'class (\w+)\b|\b(?:public|private)\s+(?:async\s+)?(?:Task|void)\s+(\w+)\s*\(', src))
    tcls, alias = None, infra_alias
    for i, h in enumerate(heads):
        if h.group(1):  # alias chỉ có hiệu lực trong lớp test khai báo nó
            tcls = h.group(1)
            nxt = re.compile(r'\bclass \w+').search(src, h.end())
            alias = aliases(src[h.end():nxt.start() if nxt else len(src)], infra_alias)
            continue
        body = src[h.end():heads[i + 1].start() if i + 1 < len(heads) else len(src)]
        local = dict(alias)
        for m in re.finditer(r'\bvar\s+(\w+)\s*=\s*Svc<(I\w+)>\(\)', body):
            local[m.group(1)] = m.group(2)
        calls = {}
        for m in re.finditer(r'(?:Svc<(I\w+)>\(\)|\b(\w+))\s*\.\s*(\w+)\s*\(', body):
            iface = m.group(1) or local.get(m.group(2))
            if iface:
                calls.setdefault(m.group(3), iface[1:])
        called[(tcls, h.group(2))] = calls


def resolve(cls, fn, note, test=None):
    cands = owners.get(fn, set())
    parts = (test or '').split('.')
    real = called.get((parts[-2], parts[-1]) if len(parts) > 1 else None, {}).get(fn)
    if real and (real in cands or files_of.get(real, set()) & cands):
        return real
    for c in (cls, cls + 'Service'):
        # lớp test trùng một lớp được khai báo trong file có chứa hàm (kể cả file chứa nhiều lớp)
        if c in cands or files_of.get(c, set()) & cands:
            return c
    if not cands:
        return cls
    low = note.lower()
    for k, v in HINTS.items():
        if k in low and v in cands:
            return v
    if len(cands) == 1:
        return next(iter(cands))
    # chọn lớp có nhiều từ chung nhất với tên lớp test, ưu tiên lớp *Service
    best = max(sorted(cands), key=lambda c: (len(words(c) & words(cls)), c.endswith('Service'), -len(c)))
    return best if words(best) & words(cls) else cls


meta = json.load(open(META, encoding='utf-8'))
for t in meta:
    first_time = 'RawClass' not in t
    raw = t.get('RawFunction', t['Function'])
    first = re.split(r'\s*(?:/|\+)\s*', raw)[0]
    m = re.match(r'(?:(\w+)\.)?(\w+)\s*(?:\((.*)\))?', first.strip())
    owner, fn, note = m.group(1), m.group(2), (m.group(3) or '') + ' ' + raw
    cls = t.get('RawClass', t['Class'])
    t['RawClass'], t['RawFunction'] = cls, raw
    if owner:  # "Lop.Ham" ghi rõ lớp
        t['Class'] = owner
    elif (cls, fn) in OVERRIDES:
        t['Class'] = OVERRIDES[(cls, fn)]
    elif cls == 'RevenueStats' and fn == 'GetRevenueStatsAsync':  # test doanh thu chung cho cả Admin và chủ sân
        t['Class'] = 'OwnerDashboardService' if t['Test'].split('.')[-1].startswith('Owner') else 'AdminDashboardService'
    else:
        t['Class'] = resolve(cls, fn, note, t['Test'])
    t['Function'] = fn
    if first_time and raw != fn:  # giữ lại ghi chú gốc trong cột đầu vào để không mất ngữ cảnh
        t['Input'] = (f'[{raw}] | ' + t['Input']) if t['Input'] else f'[{raw}]'
json.dump(meta, open(META, 'w', encoding='utf-8'), ensure_ascii=False, indent=2)
print(f'normalized: {len(meta)} cases, {len({(t["Class"], t["Function"]) for t in meta})} functions')
