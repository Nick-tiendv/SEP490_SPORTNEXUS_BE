# -*- coding: utf-8 -*-
"""Sinh modules.json cho build_unit_xls.py: module (Requirement Name), mô tả và tiền điều kiện của từng hàm được test.
Mô tả lấy từ comment /// <summary> ngay trên khai báo hàm (interface trước, rồi tới lớp hiện thực).
python gen_modules.py <meta.json> <out.json> <thư mục mã nguồn ...>"""
import html
import json
import os
import re
import sys

META, OUT, DIRS = sys.argv[1], sys.argv[2], sys.argv[3:]

MODULE = [
    ('Xác thực & Tài khoản', ['Auth', 'Account', 'UserProfile', 'DeviceToken', 'AccountRules', 'FirebasePhoneVerifier', 'SmtpEmailSender']),
    ('Cơ sở & Sân', ['Facility', 'AdminFacility', 'Court', 'CourtSlot', 'OwnerDashboard', 'MasterData', 'AdminMasterData', 'CloudinaryStorageService', 'SlotHoldRules']),
    ('Đặt sân & Check-in', ['Booking', 'BookingSettlement', 'BookingReminder', 'CheckIn', 'QrTokens', 'VietnamTime']),
    ('Ví & Thanh toán', ['Wallet', 'Payment', 'Withdrawal', 'AdminWallet', 'WalletReconciliation', 'PayOsClient', 'WalletTransactionDisplay', 'PlatformSettings', 'Promotion']),
    ('Ghép kèo (LFG) & Fair Play', ['Lfg', 'LfgSettlement', 'AdminLfg', 'FairPlay', 'AdminFairPlay', 'LfgRules', 'FairPlayRules']),
    ('Đội & Giải đấu', ['Team', 'AdminTeam', 'Tournament', 'TournamentCourt', 'AdminTournament', 'SportScoringRules', 'SportTeamFormats']),
    ('Cộng đồng & Đánh giá', ['Community', 'FacilityReview', 'OwnerFacilityReview', 'AdminFacilityReview']),
    ('Báo cáo & Khiếu nại', ['Report']),
    ('Thông báo', ['Notification', 'AdminNotification', 'FcmClient', 'SignalRNotificationPusher', 'PushNotificationPusher']),
    ('Trợ lý AI', ['AiAssistant']),
    ('Thống kê Admin', ['AdminDashboard']),
]
MODULE_OF = {c: m for m, cs in MODULE for c in cs}

PURE = {'AccountRules', 'FairPlayRules', 'LfgRules', 'QrTokens', 'SportScoringRules', 'SportTeamFormats', 'VietnamTime', 'WalletTransactionDisplay'}
EXTERNAL = {'PayOsClient', 'FcmClient', 'FirebasePhoneVerifier', 'SmtpEmailSender', 'CloudinaryStorageService', 'SignalRNotificationPusher'}

# tên lớp trong meta (bỏ "Service" / "Tests") -> tên file nguồn có thể
summaries = {}  # (class-ish, fn) -> text
for d in DIRS:
    for root, _, files in os.walk(d):
        if 'worktrees' in root or os.sep + 'bin' in root or os.sep + 'obj' in root:
            continue
        for f in files:
            if not f.endswith('.cs'):
                continue
            src = open(os.path.join(root, f), encoding='utf-8-sig').read()
            owner = None
            for line_block in re.finditer(r'((?:[ \t]*///.*\n)+)[ \t]*(?:\[.*\]\s*)*(?:public |internal )?(?:static )?(?:async )?[\w<>?,\[\]. ()]+?\s(\w+)\s*\(', src):
                doc, fn = line_block.group(1), line_block.group(2)
                text = ' '.join(l.strip().lstrip('/').strip() for l in doc.splitlines())
                m = re.search(r'<summary>(.*?)</summary>', text)
                if not m:
                    continue
                desc = html.unescape(re.sub(r'<[^>]+>', '', m.group(1))).strip()
                # lớp / interface bao quanh gần nhất phía trên
                before = src[:line_block.start()]
                cm = list(re.finditer(r'(?:class|interface) (\w+)', before))
                if not cm:
                    continue
                owner = cm[-1].group(1)
                key = owner[1:] if owner.startswith('I') and owner[1:2].isupper() else owner
                key = key.replace('Service', '')
                summaries.setdefault((key, fn), desc)

meta = json.load(open(META, encoding='utf-8'))
out = {}
seen = set()
for t in meta:
    cls, fn = t['Class'], t['Function']
    if (cls, fn) in seen:
        continue
    seen.add((cls, fn))
    base = cls.replace('Service', '')
    entry = {'module': MODULE_OF.get(base, MODULE_OF.get(cls, 'Khác'))}
    desc = summaries.get((base, fn)) or summaries.get((cls, fn))
    if desc:
        entry['desc'] = desc
    if base in PURE and not fn.endswith('Async'):
        entry['pre'] = 'Hàm thuần, không cần dữ liệu trước'
    elif base in EXTERNAL:
        entry['pre'] = 'Dịch vụ ngoài giả lập bằng HttpMessageHandler / máy chủ cục bộ, không gọi mạng thật'
    out[f'{cls}.{fn}'] = entry
    out.setdefault(cls, {'module': entry['module']})
json.dump(out, open(OUT, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
n = sum(1 for k, v in out.items() if '.' in k)
print(f'functions={n}, with desc={sum(1 for k, v in out.items() if "." in k and "desc" in v)}, module Khác={[k for k, v in out.items() if "." in k and v["module"] == "Khác"]}')
