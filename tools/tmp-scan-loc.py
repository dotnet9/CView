# -*- coding: utf-8 -*-
"""盘点三个模块库 axaml/cs 中硬编码中文文案(临时脚本)"""
import re, io, os, json, sys

root = r"E:\github\Apps\CView\src"
mods = ["CView.Modules.Gallery", "CView.Modules.Video", "CView.Modules.Music"]

# XAML 中常见文案位置: 元素文本 >...<, 属性 Content/Title/Watermark/Header/Text/ToolTip
xaml_pat = re.compile(
    r'(?:>([^<>]*[\u4e00-\u9fff][^<>]*)<)'
    r'|(?:"(?:Content|Title|Watermark|Header|Text|ToolTip\.Tip|PlaceholderText)"\s*=\s*"([^"]*[\u4e00-\u9fff][^"]*)"'
    r'|(?:ToolTip\.Tip)"\s*=\s*"([^"]*[\u4e00-\u9fff][^"]*)")',
)
attr_pat = re.compile(r'\b(\w[\w.]*?)\s*=\s*"([^"]*[\u4e00-\u9fff][^"]*)"')

report = {}
for mod in mods:
    files = {}
    base = os.path.join(root, mod)
    for dirpath, _, names in os.walk(base):
        for name in names:
            if not name.endswith((".axaml", ".axaml.cs", ".cs")):
                continue
            p = os.path.join(dirpath, name)
            text = io.open(p, encoding="utf-8-sig", errors="replace").read()
            hits = []
            if name.endswith(".axaml"):
                # 元素内文本
                for m in re.finditer(r'>([^<>]*[\u4e00-\u9fff][^<>]*)<', text):
                    s = m.group(1).strip()
                    if s:
                        hits.append(("elem", s))
                # 属性
                for m in attr_pat.finditer(text):
                    hits.append((m.group(1), m.group(2)))
            else:
                # cs 里的中文字符串字面量(排除注释行)
                for i, line in enumerate(text.splitlines(), 1):
                    stripped = re.sub(r'//.*$', '', line)
                    for m in re.finditer(r'"([^"]*[\u4e00-\u9fff][^"]*)"', stripped):
                        hits.append((f"L{i}", m.group(1)))
            if hits:
                rel = os.path.relpath(p, root)
                files[rel] = hits
    report[mod] = files

out = io.open(r"E:\github\Apps\CView\tools\tmp-loc-report.txt", "w", encoding="utf-8")
for mod, files in report.items():
    out.write(f"##### {mod}\n")
    for f, hits in sorted(files.items()):
        out.write(f"--- {f} ({len(hits)})\n")
        for where, s in hits:
            out.write(f"  [{where}] {s}\n")
out.close()

# 汇总计数
for mod, files in report.items():
    total = sum(len(v) for v in files.values())
    print(f"{mod}: {len(files)} 文件 {total} 处")
