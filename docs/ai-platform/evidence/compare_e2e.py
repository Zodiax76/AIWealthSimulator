"""End-to-end check of fund comparisons through the running app: signs in as the demo client and asks the copilot the
evaluation's seven comparison questions over HTTP (POST /AI/Ask, as the page's chat does), then records, for each, the
model that answered, the compare_funds call it made (arguments and whether the tool resolved the names) and the answer.

    python compare_e2e.py <base url> <output.json>
"""
import json
import sys
from playwright.sync_api import sync_playwright

sys.stdout.reconfigure(encoding="utf-8")
BASE, OUT = sys.argv[1], sys.argv[2]
CASES = {
    "C01": "Compare the Flexi Cap fund and the Bluechip Index fund.",
    "C02": "Which is cheaper to hold, the Corporate Bond fund or the Gilt fund?",
    "C03": "Compare the Small Cap fund with the Liquid fund. Which suits my risk profile?",
    "C04": "Compare the Gold fund of fund with the Liquid fund on risk level.",
    "C06": "Compare the expense ratios of the ELSS fund and the Flexi Cap fund.",
    "C07": "Which has the higher minimum investment, the Small Cap fund or the Midcap 150 fund?",
    "C08": "Compare the Balanced Advantage, Corporate Bond and Liquid funds.",
}
rows = []
with sync_playwright() as pw:
    b = pw.chromium.launch(channel="msedge")
    p = b.new_page()
    p.goto(f"{BASE}/Account/ClientLogin"); p.fill("#Email", "demo@aiwealth.local"); p.fill("#Password", "Demo@1234")
    p.click("form button[type=submit]"); p.wait_for_load_state("networkidle")
    p.goto(BASE + "/Client/Dashboard"); p.wait_for_load_state("networkidle")
    token = p.locator('#copilot input[name="__RequestVerificationToken"]').first.get_attribute("value")
    for cid, q in CASES.items():
        reply = p.evaluate("""async ([t, q]) => { const r = await fetch('/AI/Ask', {method:'POST', headers:{'Content-Type':'application/json','RequestVerificationToken':t},
                               body: JSON.stringify({question:q, history:[]})}); return await r.json(); }""", [token, q])
        calls = [c for c in reply.get("toolCalls", []) if c["name"] == "compare_funds"]
        resolved = [json.loads(c["output"]) for c in calls if not c["isError"]]
        row = {
            "case": cid, "question": q, "model": reply.get("model"), "outcome": reply.get("outcome"), "source": reply.get("source"),
            "compare_funds_calls": [{"arguments": c["input"], "resolved": not c["isError"],
                                     "error": json.loads(c["output"]).get("error") if c["isError"] else None} for c in calls],
            "schemes": [f["scheme_name"] for r in resolved for f in r.get("funds", [])],
            "answer": reply.get("text"),
        }
        rows.append(row)
        ok = bool(calls) and all(c["resolved"] for c in row["compare_funds_calls"])
        print(f"{cid} {'RESOLVED' if ok else 'NOT RESOLVED'} | model={row['model']} | {row['outcome']} | "
              f"args={[c['arguments'] for c in row['compare_funds_calls']]} | schemes={row['schemes']}")
    b.close()
json.dump(rows, open(OUT, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
