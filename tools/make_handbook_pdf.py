"""Prints KnowledgeBase/reference/simulator-handbook.html to simulator-handbook.pdf with Microsoft Edge (Playwright).

    python tools/make_handbook_pdf.py

The PDF is the knowledge base's PDF document: ingestion reads it page by page, so citations to it carry page numbers.
Each <section> starts a new page. The document title comes from the HTML <title>.
"""
import pathlib
from playwright.sync_api import sync_playwright

ROOT = pathlib.Path(__file__).resolve().parent.parent / "KnowledgeBase" / "reference"
SOURCE, TARGET = ROOT / "simulator-handbook.html", ROOT / "simulator-handbook.pdf"

with sync_playwright() as p:
    browser = p.chromium.launch(channel="msedge")
    page = browser.new_page()
    page.goto(SOURCE.as_uri())
    page.pdf(path=str(TARGET), format="A4", prefer_css_page_size=True, print_background=True)
    browser.close()
print(f"wrote {TARGET} ({TARGET.stat().st_size:,} bytes)")
