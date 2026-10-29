"""Parse an EF Core ModelSnapshot and emit Mermaid ER diagrams (overview + one per module)."""
import re, sys
from collections import OrderedDict, defaultdict

src, out = sys.argv[1], sys.argv[2]
text = open(src, encoding="utf-8-sig").read()

# Split into modelBuilder.Entity("...", b => { ... }); blocks
blocks = []
for m in re.finditer(r'modelBuilder\.Entity\("([^"]+)", b =>\s*\{', text):
    start, depth, i = m.end(), 1, m.end()
    while depth:
        c = text[i]
        depth += c == '{'
        depth -= c == '}'
        i += 1
    blocks.append((m.group(1), text[start:i - 1]))

def short(full): return full.split('.')[-1]
def module(full): return full.split('.Entities.')[1].split('.')[0]

def sqltype(t):
    t = t.lower()
    if t.startswith('character varying'): return 'varchar' + re.sub(r'\D', '', t)
    if t.startswith('timestamp'): return 'timestamptz'
    if t.startswith('decimal'): return 'decimal'
    return t.replace(' ', '_')

def nullable(clr, rest):
    # Reference types (string, Point) are nullable in the snapshot unless marked IsRequired()
    return clr.endswith('?') or (clr in ('string', 'byte[]', 'Point', 'Geometry') and 'IsRequired()' not in rest)

entities = OrderedDict()   # name -> dict(module, table, cols[(name,type,nullable)], pk[], unique set)
rels = []                  # (principal, dependent, fk_cols, required, unique)

for full, body in blocks:
    name = short(full)
    e = entities.setdefault(name, dict(module=module(full), table=name, cols=[], pk=[], uniq=set()))
    for pm in re.finditer(r'b\.Property<([^>]+)>\("(\w+)"\)(.*?);', body, re.S):
        clr, col, rest = pm.groups()
        ct = re.search(r'HasColumnType\("([^"]+)"\)', rest)
        e['cols'].append((col, sqltype(ct.group(1)) if ct else clr.rstrip('?').lower(), nullable(clr, rest)))
    if (k := re.search(r'b\.HasKey\(([^)]*)\)', body)):
        e['pk'] = re.findall(r'"(\w+)"', k.group(1))
    if (t := re.search(r'b\.ToTable\("(\w+)"', body)):
        e['table'] = t.group(1)
    for im in re.finditer(r'b\.HasIndex\(([^)]*)\)(.*?);', body, re.S):
        if 'IsUnique()' in im.group(2):
            e['uniq'].add(tuple(re.findall(r'"(\w+)"', im.group(1))))
    for rm in re.finditer(r'b\.HasOne\("([^"]+)"[^)]*\)(.*?);', body, re.S):
        fks = re.findall(r'"(\w+)"', re.search(r'HasForeignKey\(([^)]*)\)', rm.group(2)).group(1))
        rels.append(dict(principal=short(rm.group(1)), dep=name, fks=fks,
                         required='IsRequired()' in rm.group(2), one='WithOne' in rm.group(2)))

for r in rels:
    e = entities[r['dep']]
    r['one'] = r['one'] or tuple(r['fks']) in e['uniq'] or r['fks'] == e['pk']
fkcols = defaultdict(set)
for r in rels: fkcols[r['dep']].update(r['fks'])

def rel_line(r):
    left = '||' if r['required'] else '|o'
    right = '||' if r['one'] and r['required'] else 'o|' if r['one'] else 'o{'
    return f'    {r["principal"]} {left}--{right} {r["dep"]} : "{",".join(r["fks"])}"'

def entity_block(name, detail):
    e = entities[name]
    lines = [f'    {name} {{']
    for col, typ, nullable in e['cols']:
        keys = [k for k, on in (('PK', col in e['pk']), ('FK', col in fkcols[name])) if on]
        if not detail and not keys: continue
        uk = any(col in u and len(u) == 1 for u in e['uniq']) and 'PK' not in keys
        keys += ['UK'] if uk else []
        comment = ' "nullable"' if nullable and detail else ''
        lines.append(f'        {typ} {col}{" " + ",".join(keys) if keys else ""}{comment}')
    lines.append('    }')
    return lines

md = ['# SportNexus – Entity Relationship Diagram', '',
      'Generated from `Migrations/ApplicationDbContextModelSnapshot.cs` (latest migration state).',
      f'{len(entities)} tables, {len(rels)} foreign keys. Notation: crow\'s foot — `||` exactly one, `|o` zero or one, `o{{` zero or many.', '',
      'Regenerate after adding migrations:', '', '```bash',
      'python docs/gen_erd.py SEP490_SPORTNEXUS.Repositories/Migrations/ApplicationDbContextModelSnapshot.cs docs/ERD.md',
      '```', '', '## 1. Overview (keys only)', '', '```mermaid', 'erDiagram']
for n in entities: md += entity_block(n, False)
md += [rel_line(r) for r in rels] + ['```', '']

mods = OrderedDict()
for n, e in entities.items(): mods.setdefault(e['module'], []).append(n)
for i, (mod, names) in enumerate(mods.items(), 2):
    inside = set(names)
    mrels = [r for r in rels if r['dep'] in inside or r['principal'] in inside]
    outside = sorted({x for r in mrels for x in (r['dep'], r['principal'])} - inside)
    md += [f'## {i}. {mod}', '', 'Tables: ' + ', '.join(f'`{entities[n]["table"]}`' for n in names)]
    if outside: md += ['', 'Related tables from other modules (shown without columns): ' + ', '.join(outside)]
    md += ['', '```mermaid', 'erDiagram']
    for n in names: md += entity_block(n, True)
    md += [rel_line(r) for r in mrels] + ['```', '']

open(out, 'w', encoding='utf-8', newline='\n').write('\n'.join(md))
print(len(entities), 'entities', len(rels), 'relationships', 'modules:', list(mods))
