"""在現行後台的 HTML 或內嵌 HTML 的 Go 原始碼中加入提問介面。"""

import argparse
import re
from pathlib import Path


MARKER = "/* LTC_LOCAL_DASHBOARD_AI */"
INSIGHTS = re.compile(r'<div\b[^>]*\bid=["\']aiInsightList["\'][^>]*>\s*</div>')


def embed(source, javascript, go_template):
    if MARKER in source:
        raise ValueError("此檔已整合地端分析。")
    matches = list(INSIGHTS.finditer(source))
    if len(matches) != 1:
        raise ValueError("找不到唯一的 AI 數據分析區塊。請選擇現行後台頁面原始碼。")
    if go_template and "`" in javascript:
        raise ValueError("地端分析腳本須相容 Go 的 HTML 原始字串。")
    index = matches[0].end()
    return source[:index] + "\n<script>\n" + MARKER + "\n" + javascript + "\n</script>" + source[index:]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dashboard", type=Path)
    args = parser.parse_args()
    current = args.dashboard.read_text(encoding="utf-8")
    script = Path(__file__).with_name("dashboard.js").read_text(encoding="utf-8")
    updated = embed(current, script, args.dashboard.suffix == ".go")
    args.dashboard.write_text(updated, encoding="utf-8")
