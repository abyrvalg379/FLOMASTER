# -*- coding: utf-8 -*-
"""Сборка релизного zip из out/v2.8.0 (состав = содержимое папки)."""
import os
import zipfile

root = r'D:\AI\ZCode\Project\FLOMASTER\out\v2.8.0'
out = os.path.join(root, 'FLOMASTER_v2.8.0.zip')
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
    for dirpath, _, files in os.walk(root):
        for f in sorted(files):
            if f.endswith('.zip') or f in ('install_log.txt', 'install_runas.ps1'):
                continue
            full = os.path.join(dirpath, f)
            z.write(full, os.path.relpath(full, root))
print('members:', len(zipfile.ZipFile(out).namelist()), '->', out)
