"""Point 4: the fine-tuned models load and are served through the app. Drives the real pages and records, for each
AI request, the model the server says answered, the outcome and the route (from the JSON the page receives).

    python serve_check.py <base url> <label>
"""
import json
import sys
from playwright.sync_api import sync_playwright

sys.stdout.reconfigure(encoding="utf-8")
BASE, LABEL = sys.argv[1], sys.argv[2]
OUT = r"F:\Dhruv\Dhruv\Msc IT\AIWealthSimulator-env\scratch"
replies = []


def capture(resp):
    if "/AI/" in resp.url and resp.request.method == "POST":
        try:
            d = resp.json()
            replies.append((resp.url.split("/AI/")[1], d.get("model"), d.get("outcome"), d.get("route"), (d.get("text") or "")[:140].replace("\n", " "), bool(d.get("quiz")), len(d.get("citations") or [])))
        except Exception as e:  # noqa: BLE001
            replies.append((resp.url, "?", f"status {resp.status}", str(e)[:60], "", False, 0))


with sync_playwright() as pw:
    b = pw.chromium.launch(channel="msedge")
    ctx = b.new_context(viewport={"width": 1440, "height": 900})
    p = ctx.new_page()
    p.on("response", capture)
    p.goto(f"{BASE}/Account/ClientLogin"); p.fill("#Email", "demo@aiwealth.local"); p.fill("#Password", "Demo@1234")
    p.click("form button[type=submit]"); p.wait_for_load_state("networkidle")

    def ask(mode_label, text, wait_s=240):
        if mode_label:
            p.click(f"label[for={mode_label}]")
        n = len(replies)
        p.fill("#learnInput", text)
        p.locator("[data-ai-chat] button[type=submit]").click()
        for _ in range(wait_s):
            if len(replies) > n:
                break
            p.wait_for_timeout(1000)
        p.wait_for_timeout(800)

    p.goto(BASE + "/Learn"); p.wait_for_load_state("networkidle")
    ask("modeAsk", "What is an exit load, and does the simulator charge one?")
    ask("modeQuiz", "exit load")
    if replies and replies[-1][5]:
        p.locator(".quiz-option").first.click(); p.wait_for_timeout(500)
    ask("modeTutor", "I think an exit load is a yearly fee")
    p.screenshot(path=f"{OUT}\\serve-{LABEL}-learn.png", full_page=True)

    # The copilot (portfolio route, tools) through the drawer's endpoint, from the signed-in page.
    p.goto(BASE + "/Client/Dashboard"); p.wait_for_load_state("networkidle")
    token = p.locator('#copilot input[name="__RequestVerificationToken"]').first.get_attribute("value")
    n = len(replies)
    p.evaluate("""async t => { await fetch('/AI/Ask', {method:'POST', headers:{'Content-Type':'application/json','RequestVerificationToken':t},
                   body: JSON.stringify({question:'How much is my portfolio worth?', history:[]})}); }""", token)
    p.wait_for_timeout(1500)
    b.close()

for r in replies:
    print(f"{LABEL} | {r[0]:6} | model={r[1]} | {r[2]} | route={r[3]} | quiz={r[5]} | citations={r[6]} | {r[4]}")
json.dump(replies, open(f"{OUT}\\serve-{LABEL}.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
