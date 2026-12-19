#!/usr/bin/env python3
"""
Member-level editing of C# files, used to port WinForms sources.

  csmembers.py list   FILE                 lists the members of the outermost type(s): line range, kind, name
  csmembers.py remove FILE NAME [NAME...]  removes every member whose name matches (overloads included),
                                            with its doc comments and attributes
  csmembers.py keep   FILE NAME [NAME...]  inverse of remove (the type shell is kept)

A NAME may be "Type.Member" to restrict it to one (possibly nested) type, or a regex wrapped in slashes.
The parser is lexical: it skips strings, chars and comments and tracks braces, which is enough for the WinForms
sources (one type per file, members separated by braces or semicolons).
"""
import re, sys

def strip_code(text):
    """Returns text with the contents of comments, strings and chars replaced by spaces (same length/lines)."""
    out = list(text)
    i, n = 0, len(text)
    def blank(a, b):
        for k in range(a, b):
            if out[k] != '\n':
                out[k] = ' '
    while i < n:
        c = text[i]
        if text.startswith('//', i):
            j = text.find('\n', i)
            j = n if j < 0 else j
            blank(i, j); i = j
        elif text.startswith('/*', i):
            j = text.find('*/', i + 2)
            j = n if j < 0 else j + 2
            blank(i, j); i = j
        elif c == '"' or (c in '@$' and i + 1 < n and text[i + 1] in '"@$'):
            # Find the opening quote and the prefix.
            j = i
            verbatim = interp = False
            while text[j] in '@$':
                verbatim |= text[j] == '@'; interp |= text[j] == '$'; j += 1
            if text[j] != '"':
                i += 1; continue
            raw = text.startswith('"""', j)
            if raw:
                q = j
                while q < n and text[q] == '"': q += 1
                quotes = q - j
                end = text.find('"' * quotes, q)
                end = n if end < 0 else end + quotes
                blank(j + quotes, end - quotes); i = end; continue
            j += 1
            depth = 0
            while j < n:
                ch = text[j]
                if interp and ch == '{':
                    if text.startswith('{{', j): j += 2; continue
                    depth += 1
                elif interp and ch == '}' and depth > 0:
                    depth -= 1
                elif depth == 0 and not verbatim and ch == '\\':
                    j += 2; continue
                elif depth == 0 and ch == '"':
                    if verbatim and text.startswith('""', j): j += 2; continue
                    break
                j += 1
            blank(i + 1, j); i = j + 1
        elif c == "'":
            j = i + 1
            while j < n and text[j] != "'":
                j += 2 if text[j] == '\\' else 1
            blank(i + 1, j); i = j + 1
        else:
            i += 1
    return ''.join(out)

DECL_NAME = re.compile(r'''
    (?:\boperator\s*\S+|\bthis\s*\[)                          # operators / indexers
  | \b(?:class|struct|interface|enum|record|delegate\s+[\w<>\[\],.?\s]+?)\s+(\w+)
  | (\w+)\s*(?:<[^>]*>)?\s*(?:\(|\{|=>|=|;|\bwhere\b)        # methods, properties, fields
''', re.X)

def _top_level_split(h, token):
    """Index of the first `token` outside parentheses/brackets/angle brackets of generic types, or -1."""
    depth = 0
    i = 0
    while i < len(h):
        c = h[i]
        if c in '([':
            depth += 1
        elif c in ')]':
            depth -= 1
        elif depth == 0 and h.startswith(token, i):
            if token == '=' and (h.startswith('=>', i) or h.startswith('==', i) or (i and h[i - 1] in '!<>=')):
                i += 2; continue
            return i
        i += 1
    return -1

def member_name(header):
    h = re.sub(r'\[[^\[\]]*(?:\[[^\]]*\][^\[\]]*)*\]', ' ', header)   # attributes
    h = re.sub(r'\s+', ' ', h).strip()
    m = re.search(r'\b(?:class|struct|interface|enum|record)\s+(\w+)', h)
    if m and '(' not in h[:m.start()]:
        return m.group(1), 'type'
    for tok in ('=>', '='):
        k = _top_level_split(h, tok)
        if k >= 0:
            h = h[:k].strip()
    if re.search(r'\bevent\b', h):
        m = re.search(r'(\w+)\s*(?:\{.*)?$', h)
        return (m.group(1) if m else '?'), 'event'
    if re.search(r'\bdelegate\b', h):
        m = re.search(r'(\w+)\s*(?:<[^()]*>)?\s*\(', h)
        return (m.group(1) if m else '?'), 'delegate'
    if re.search(r'\boperator\b', h): return 'operator', 'operator'
    if re.search(r'\bthis\s*\[', h): return 'this', 'indexer'
    k = h.find('(')
    if k >= 0:
        m = re.search(r'(~?\w+)\s*(?:<[^()]*>)?\s*$', h[:k])
        if m: return m.group(1).lstrip('~'), 'method'
    k = h.find('{')
    if k >= 0:
        m = re.search(r'(\w+)\s*$', h[:k])
        if m: return m.group(1), 'property'
    m = re.search(r'(\w+)\s*$', h)
    if m: return m.group(1), 'field'
    return h[:40], '?'

def parse(text):
    """Returns [(type_path, start_line, end_line, kind, name)] for the members of all types (0-based inclusive)."""
    code = strip_code(text)
    lines = text.split('\n')
    members = []
    stack = []            # open types: (name, depth at which the type body starts)
    depth = 0
    body_depth = None     # depth of the member body being skipped
    cur_start = None      # first line of the pending declaration (doc comments and attributes included)
    header = []           # code of the pending declaration
    for ln, cl in enumerate(code.split('\n')):
        stripped = lines[ln].strip()
        in_type_body = bool(stack) and depth == stack[-1][1] and body_depth is None
        if in_type_body and cur_start is None and stripped and not stripped.startswith('#'):
            cur_start = ln
        seg_start = 0
        for k, ch in enumerate(cl):
            if body_depth is not None:
                if ch == '{':
                    depth += 1
                elif ch == '}':
                    depth -= 1
                    if depth == body_depth:
                        rest = cl[k + 1:].strip()
                        body_depth = None
                        if rest.startswith('=') or rest.startswith('('):
                            # "{ get; } = value;" continues until ';'
                            header.append(' {} ')
                            seg_start = k + 1
                            continue
                        name, kind = member_name(' '.join(header))
                        members.append((tuple(t[0] for t in stack), cur_start, ln, kind, name))
                        cur_start = None; header = []; seg_start = k + 1
                continue
            if ch == '{':
                hdr = ' '.join(header) + ' ' + cl[seg_start:k]
                hdr_noattr = re.sub(r'\[[^\]]*\]', ' ', hdr)
                tm = re.search(r'\b(class|struct|interface|enum|record)\s+(\w+)', hdr_noattr)
                is_type = tm and '(' not in hdr_noattr[:tm.start()] and '=' not in hdr_noattr[:tm.start()]
                if is_type:
                    if stack and cur_start is not None:
                        members.append((tuple(t[0] for t in stack), cur_start, None, 'type', tm.group(2)))
                    depth += 1
                    stack.append((tm.group(2), depth))
                elif stack and depth == stack[-1][1]:
                    depth += 1
                    body_depth = depth - 1
                    header.append(cl[seg_start:k])
                    seg_start = k
                    continue
                else:
                    depth += 1      # namespace
                cur_start = None; header = []; seg_start = k + 1
            elif ch == '}':
                depth -= 1
                if stack and depth == stack[-1][1] - 1:
                    tname, _ = stack.pop()
                    for idx in range(len(members) - 1, -1, -1):
                        p, s, e, kd, nm = members[idx]
                        if kd == 'type' and nm == tname and e is None:
                            members[idx] = (p, s, ln, kd, nm)
                            break
                cur_start = None; header = []; seg_start = k + 1
            elif ch == ';':
                if stack and depth == stack[-1][1] and cur_start is not None:
                    header.append(cl[seg_start:k])
                    name, kind = member_name(' '.join(header))
                    members.append((tuple(t[0] for t in stack), cur_start, ln, kind, name))
                cur_start = None; header = []; seg_start = k + 1
        if body_depth is None:
            header.append(cl[seg_start:])
            if stack and depth == stack[-1][1] and cur_start is None:
                header = []
    return members

def matches(member, names):
    path, s, e, kind, name = member
    for n in names:
        if n.startswith('/') and n.endswith('/'):
            if re.fullmatch(n[1:-1], name): return True
        elif '.' in n:
            t, m = n.rsplit('.', 1)
            if path and path[-1] == t and name == m: return True
        elif name == n:
            return True
    return False

def main():
    cmd, path = sys.argv[1], sys.argv[2]
    names = sys.argv[3:]
    text = open(path, encoding='utf-8-sig').read()
    members = parse(text)
    if cmd == 'list':
        for p, s, e, kind, name in members:
            print(f'{s + 1}-{(e or 0) + 1}\t{".".join(p)}\t{kind}\t{name}')
        return
    lines = text.split('\n')
    drop = set()
    hits = set()
    for m in members:
        if m[2] is None: continue
        sel = matches(m, names)
        if cmd == 'keep':
            sel = not sel and m[3] != 'type'
            if m[3] != 'type' and any(m[1] >= o[1] and m[2] <= o[2] and o[3] == 'type' and matches(o, names) for o in members if o[2] is not None):
                sel = False
        if sel:
            hits.add(m[4])
            drop.update(range(m[1], m[2] + 1))
    out = [l for i, l in enumerate(lines) if i not in drop]
    # collapse runs of blank lines
    res = []
    for l in out:
        if l.strip() == '' and res and res[-1].strip() == '':
            continue
        res.append(l)
    open(path, 'w', encoding='utf-8').write('\n'.join(res))
    if cmd == 'remove':
        missing = [n for n in names if not n.startswith('/') and n.split('.')[-1] not in hits]
        if missing:
            print('not found:', ' '.join(missing), file=sys.stderr)

if __name__ == '__main__':
    main()
