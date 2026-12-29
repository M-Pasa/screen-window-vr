"""Compile report/report.html to report/CSE462_Final_Report.pdf via headless Chrome/Edge."""
from __future__ import annotations

import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

BROWSER_CANDIDATES = [
    Path(r"C:\Program Files\Google\Chrome\Application\chrome.exe"),
    Path(r"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"),
    Path(r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"),
    Path(r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"),
]


def find_browser() -> Path:
    for candidate in BROWSER_CANDIDATES:
        if candidate.exists():
            return candidate
    raise FileNotFoundError("Neither Chrome nor Edge was found for headless PDF printing.")


def count_pdf_pages(pdf_path: Path) -> int:
    data = pdf_path.read_bytes()
    # Count /Type /Page dictionary objects while excluding /Type /Pages
    matches = re.findall(rb"/Type\s*/Page\b(?!s)", data)
    return len(matches)


def main() -> int:
    report_dir = Path(__file__).resolve().parent
    html_path = report_dir / "report.html"
    pdf_path = report_dir / "CSE462_Final_Report.pdf"

    if not html_path.exists():
        print(f"ERROR: Missing source file {html_path}", file=sys.stderr)
        return 1

    browser = find_browser()
    uri = html_path.resolve().as_uri()

    with tempfile.TemporaryDirectory(prefix="cse462_pdf_") as profile_dir:
        cmd = [
            str(browser),
            "--headless=new",
            "--disable-gpu",
            "--no-pdf-header-footer",
            f"--user-data-dir={profile_dir}",
            f"--print-to-pdf={pdf_path}",
            uri,
        ]
        result = subprocess.run(cmd, capture_output=True, text=True, check=False)
        if result.returncode != 0 or not pdf_path.exists():
            print(f"ERROR: Browser PDF export failed (code {result.returncode}).", file=sys.stderr)
            if result.stderr:
                print(result.stderr, file=sys.stderr)
            return 1

    pages = count_pdf_pages(pdf_path)
    size_kb = pdf_path.stat().st_size / 1024.0
    print(f"Generated {pdf_path.name}: {pages} page(s), {size_kb:.1f} KB")
    if pages > 8:
        print(f"ERROR: Report exceeds 8-page limit ({pages} pages).", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
