#!/usr/bin/env python3
"""列出 NSIS 安装包里的文件，确认里面有程序，并且没有配置文件。"""
import subprocess
import sys

setup = sys.argv[1]
listing = subprocess.check_output(["7z", "l", setup], text=True, errors="replace")
print(listing)
needed = ["HuaciLangdu.exe", "README.txt"]
missing = [name for name in needed if name not in listing]
if missing:
    raise SystemExit("安装包里缺少: " + ", ".join(missing))
if "config.json" in listing:
    raise SystemExit("安装包里不该带 config.json")
print("setup ok", setup)
