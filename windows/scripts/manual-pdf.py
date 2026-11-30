"""Makes docs/manual/Manual do Arara.pdf from docs/manual/manual.md (spec 018).

The Markdown becomes one HTML page with the manual's look, and Microsoft Edge (or Chrome) prints
it to PDF without headers. Needs Python 3 with `markdown` (pip install markdown) and Edge, which
every Windows 10 and 11 has.

    python windows/scripts/manual-pdf.py
"""
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile

import markdown

ROOT = pathlib.Path(__file__).resolve().parents[2]
MANUAL = ROOT / "docs" / "manual"
OUT = MANUAL / "Manual do Arara.pdf"
VERSION = (ROOT / "VERSION").read_text(encoding="utf-8").strip()

BROWSERS = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Google\Chrome\Application\chrome.exe",
]

STYLE = """
@page { size: A4; margin: 18mm 17mm 20mm 17mm; }
* { box-sizing: border-box; }
body { font-family: "Segoe UI", system-ui, sans-serif; font-size: 10.5pt; line-height: 1.55; color: #15171C; }
.cover { height: 250mm; display: flex; flex-direction: column; justify-content: center; align-items: flex-start; page-break-after: always; }
.cover img { width: 46mm; margin-bottom: 10mm; }
.cover h1 { font-size: 34pt; margin: 0; color: #0B1B3F; }
.cover p { font-size: 14pt; color: #4A5163; margin: 4mm 0 0; }
.cover .version { font-size: 10.5pt; margin-top: 14mm; }
h1 { color: #0B1B3F; }
h2 { color: #0B1B3F; font-size: 18pt; border-bottom: 2px solid #1F4FD8; padding-bottom: 2mm; page-break-before: always; margin-top: 0; }
h3 { color: #0B1B3F; font-size: 12.5pt; margin: 7mm 0 2mm; page-break-after: avoid; }
a { color: #1F4FD8; text-decoration: none; }
code { font-family: "Cascadia Mono", Consolas, monospace; font-size: 9.5pt; background: #EEF3FD; padding: 0 3px; border-radius: 3px; }
pre { background: #EEF3FD; padding: 3mm 4mm; border-radius: 4px; page-break-inside: avoid; }
pre code { background: none; padding: 0; }
img { max-width: 100%; max-height: 125mm; border: 1px solid #D9DEE8; border-radius: 6px; margin: 2mm 0 1mm; page-break-inside: avoid; }
img[src$="chamada.png"], img[src$="bandeja.png"], img[src$=".svg"] { border: none; }
p:has(> img) { page-break-inside: avoid; text-align: center; margin: 3mm 0; }
table { border-collapse: collapse; width: 100%; margin: 3mm 0; page-break-inside: avoid; font-size: 9.5pt; }
th, td { border: 1px solid #D9DEE8; padding: 1.6mm 2.4mm; text-align: left; vertical-align: top; }
th { background: #E8EEFC; color: #0B1B3F; }
blockquote { margin: 3mm 0; padding: 2mm 4mm; border-left: 3px solid #1F4FD8; background: #F4F7FE; color: #2A3040; page-break-inside: avoid; }
blockquote p { margin: 1mm 0; }
.toc { page-break-after: always; }
.toc ul { list-style: none; padding-left: 0; }
.toc ul ul { padding-left: 6mm; display: none; }
.toc li { margin: 1.4mm 0; font-size: 11.5pt; }
"""


def browser():
    for b in BROWSERS:
        if pathlib.Path(b).exists():
            return b
    found = shutil.which("msedge") or shutil.which("chrome")
    if found:
        return found
    sys.exit("Edge or Chrome not found")


LIST_ITEM = re.compile(r"^\s*(?:[-*+]|\d+\.)\s")


def spaced_lists(lines):
    """GitHub starts a list right under a paragraph line; Python-Markdown needs a blank line first,
    or the items run into the paragraph. Code blocks stay as they are."""
    out, fenced = [], False
    for line in lines:
        if line.startswith("```"):
            fenced = not fenced
        elif not fenced and LIST_ITEM.match(line) and out and out[-1].strip() and not LIST_ITEM.match(out[-1]):
            out.append("")
        out.append(line)
    return out


def main():
    md = markdown.Markdown(extensions=["tables", "toc", "fenced_code", "sane_lists"],
                           extension_configs={"toc": {"toc_depth": "2"}})
    text = (MANUAL / "manual.md").read_text(encoding="utf-8")
    # The first line is the title, drawn on the cover instead.
    body = md.convert("\n".join(spaced_lists(text.splitlines()[1:])))
    # Every chapter starts a page, so the words before the first one go under the contents.
    intro, h2, chapters = body.partition("<h2")
    body = h2 + chapters
    base = MANUAL.as_uri() + "/"
    logo = (ROOT / "marca" / "arara.png").as_uri()
    html = f"""<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><base href="{base}">
<title>Manual do Arara</title><style>{STYLE}</style></head><body>
<section class="cover"><img src="{logo}" alt=""><h1>Manual do Arara</h1>
<p>Instalação e uso, passo a passo</p><p class="version">Versão {VERSION} · Windows 10 e 11</p></section>
<section class="toc">{intro}<h1>Sumário</h1>{md.toc}</section>
{body}</body></html>"""
    with tempfile.TemporaryDirectory() as tmp:
        page = pathlib.Path(tmp) / "manual.html"
        page.write_text(html, encoding="utf-8")
        out = pathlib.Path(tmp) / "manual.pdf"
        subprocess.run([browser(), "--headless=new", "--disable-gpu", "--no-pdf-header-footer",
                        "--print-to-pdf-no-header", "--allow-file-access-from-files",
                        f"--user-data-dir={pathlib.Path(tmp) / 'profile'}",
                        f"--print-to-pdf={out}", page.as_uri()],
                       check=True, capture_output=True, timeout=120)
        if not out.exists() or out.stat().st_size < 1000:
            sys.exit("the PDF wasn't written")
        shutil.copyfile(out, OUT)
    print(f"{OUT.relative_to(ROOT)} ({OUT.stat().st_size / 1024 / 1024:.1f} MB)")


if __name__ == "__main__":
    main()
