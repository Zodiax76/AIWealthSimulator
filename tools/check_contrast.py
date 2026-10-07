"""Checks the text contrast of every page, in light and dark mode (WCAG 2.1 AA).

    python tools/check_contrast.py [--base http://127.0.0.1:5098] [--shots]

For every visible piece of text it compares the text colour with the colour actually behind it (walking up through the
page's backgrounds) and reports anything under 4.5:1, or under 3:1 for large text (24px, or 18.7px bold). Text over a
gradient or an image is left out, because a single "background colour" doesn't exist there. Run the app first, on the
seed data, in Development (see tools/take_screenshots.py). With --shots it also saves a dark-mode screenshot of each
page to ..\\AIWealthSimulator-env\\contrast\\ for a look by eye. Exit code 1 when anything fails.
"""
import argparse
import pathlib
import sys
from playwright.sync_api import sync_playwright

PAGES = {
    None: ["/", "/Account/ClientLogin", "/Account/AdminLogin", "/Account/Register", "/Account/ForgotPassword", "/Home/Privacy",
           "/Home/Design", "/no-such-page", "/demo/arthya.html"],
    "priya": ["/Client/Dashboard", "/Investment/Insights", "/Investment/Suggestions", "/Investment/Schemes", "/Investment/Stocks",
              "/Investment/Compare?ids=1&ids=2&ids=16", "/Investment/Scheme/2", "/Investment/Trade?schemeId=2", "/Investment/Holdings",
              "/Investment/Sip", "/Investment/Transactions", "/Investment/Goals", "/Investment/Planner/1",
              "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12&TargetAmount=10000000", "/Investment/StressTest",
              "/Investment/RiskProfile", "/Reports", "/Reports?report=onboarding", "/Reports?report=verification", "/Reports?report=investments",
              "/Reports?report=holdings", "/Reports?report=transactions", "/Reports?report=sip", "/Onboarding/Review", "/Onboarding/Kyc",
              "/Onboarding/Personal", "/Onboarding/Nominees", "/Onboarding/Bank", "/Onboarding/Documents", "/Account/Profile",
              "/Admin"],                                                  # a client opening an admin page: access denied
    "rohan": ["/Investment/Suggestions", "/Investment/Stocks", "/Investment/Holdings"],
    "rahul": ["/Client/Dashboard"],
    "arjun": ["/Client/Dashboard", "/Onboarding/Documents"],
    "sneha": ["/Onboarding/Kyc", "/Client/Dashboard"],
    "admin": ["/Admin", "/Admin/Clients", "/Admin/Activity", "/Admin/Client/4?tab=overview", "/Admin/Client/4?tab=onboarding",
              "/Admin/Client/4?tab=history", "/Admin/Client/8", "/Admin/Client/5?tab=history", "/Admin/Client/3?tab=assistance", "/Admin/Client/1?tab=activity", "/Admin/Client/1?tab=portfolio",
              "/Admin/Client/1?tab=ai", "/Admin/Assist/3/Bank", "/Admin/Assist/3/Personal", "/Reports/Admin", "/Reports/Admin/1",
              "/Account/Profile"],
}
LOGINS = {
    "priya": ("demo@aiwealth.local", "Demo@1234", "ClientLogin"), "rohan": ("rohan@aiwealth.local", "Demo@1234", "ClientLogin"),
    "rahul": ("rahul@aiwealth.local", "Demo@1234", "ClientLogin"), "arjun": ("arjun@aiwealth.local", "Demo@1234", "ClientLogin"),
    "sneha": ("sneha@aiwealth.local", "Demo@1234", "ClientLogin"), "admin": ("admin@aiwealth.local", "Admin@123", "AdminLogin"),
}

AUDIT = r"""
() => {
  const parse = c => { const m = c && c.match(/rgba?\(([^)]+)\)/); if (!m) return null;
    const p = m[1].split(/[\s,\/]+/).filter(Boolean).map(Number); return { r: p[0], g: p[1], b: p[2], a: p.length > 3 ? p[3] : 1 }; };
  const over = (top, under) => ({ r: top.r * top.a + under.r * (1 - top.a), g: top.g * top.a + under.g * (1 - top.a), b: top.b * top.a + under.b * (1 - top.a), a: 1 });
  const lum = c => { const f = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.r) + 0.7152 * f(c.g) + 0.0722 * f(c.b); };
  const ratio = (a, b) => { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
  const backdrop = el => {
    const layers = [];
    for (let e = el; e; e = e.parentElement) {
      const s = getComputedStyle(e);
      if (s.backgroundImage && s.backgroundImage !== "none") return null;          // gradient or image: skip
      const c = parse(s.backgroundColor);
      if (c && c.a > 0) { layers.push(c); if (c.a >= 0.99) break; }
    }
    let base = layers.length && layers[layers.length - 1].a >= 0.99 ? layers.pop() : { r: 255, g: 255, b: 255, a: 1 };
    for (let i = layers.length - 1; i >= 0; i--) base = over(layers[i], base);
    return base;
  };
  const fails = [];
  const seen = new Set();
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  while (walker.nextNode()) {
    const node = walker.currentNode, el = node.parentElement;
    if (!el || !node.nodeValue.trim() || seen.has(el)) continue;
    seen.add(el);
    if (el.closest(".visually-hidden, .visually-hidden-focusable, script, style, noscript, option, [hidden], [aria-hidden=true], .tooltip")) continue;
    const s = getComputedStyle(el);
    if (s.visibility === "hidden" || s.display === "none" || parseFloat(s.opacity) === 0) continue;
    const rect = el.getBoundingClientRect();
    if (rect.width < 1 || rect.height < 1) continue;
    if (el.closest("button:disabled, input:disabled, .disabled, fieldset:disabled, .section-card.na, .is-busy")) continue;   // disabled or busy (spinner): exempt
    let op = 1; for (let e = el; e; e = e.parentElement) op *= parseFloat(getComputedStyle(e).opacity);
    const bg = backdrop(el); if (!bg) continue;
    let fg = parse(s.color); if (!fg) continue;
    fg = over({ ...fg, a: fg.a * op }, bg);
    const size = parseFloat(s.fontSize), bold = parseInt(s.fontWeight) >= 700;
    const need = size >= 24 || (size >= 18.66 && bold) ? 3 : 4.5;
    const r = ratio(fg, bg);
    if (r + 0.005 < need) {
      const path = []; for (let e = el; e && e !== document.body && path.length < 4; e = e.parentElement) path.unshift(e.tagName.toLowerCase() + (e.className && typeof e.className === "string" ? "." + e.className.trim().split(/\s+/).slice(0, 2).join(".") : ""));
      fails.push({ text: node.nodeValue.trim().slice(0, 50), ratio: Math.round(r * 100) / 100, need, path: path.join(" > ") });
    }
  }
  return fails;
}
"""


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", default="http://127.0.0.1:5098")
    ap.add_argument("--shots", action="store_true")
    args = ap.parse_args()
    shots = pathlib.Path(__file__).resolve().parents[2] / "AIWealthSimulator-env" / "contrast"
    if args.shots:
        shots.mkdir(parents=True, exist_ok=True)
    total = 0
    with sync_playwright() as p:
        browser = p.chromium.launch(channel="msedge")
        for scheme in ("light", "dark"):
            for who, urls in PAGES.items():
                ctx = browser.new_context(viewport={"width": 1440, "height": 900}, color_scheme=scheme)
                page = ctx.new_page()
                if who:
                    email, pw, door = LOGINS[who]
                    page.goto(f"{args.base}/Account/{door}")
                    page.fill("#Email", email); page.fill("#Password", pw)
                    page.click("form button[type=submit]"); page.wait_for_load_state("networkidle")
                for url in urls:
                    page.goto(args.base + url); page.wait_for_load_state("networkidle"); page.wait_for_timeout(300)
                    fails = page.evaluate(AUDIT)
                    if args.shots and scheme == "dark":
                        name = f"{who or 'public'}{url}".replace("/", "_").replace("?", "_").replace("&", "_").replace("=", "-")[:120]
                        page.screenshot(path=str(shots / f"{name}.png"), full_page=True)
                    for f in fails:
                        total += 1
                        print(f"[{scheme}] {who or 'public'} {url}: {f['ratio']}:1 (needs {f['need']}) \"{f['text']}\"  {f['path']}")
                ctx.close()
        browser.close()
    print(f"\n{total} contrast failure(s)" if total else "\nevery checked text meets WCAG AA contrast")
    return 1 if total else 0


if __name__ == "__main__":
    sys.exit(main())
