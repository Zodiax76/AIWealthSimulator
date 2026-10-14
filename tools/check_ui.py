"""Browser checks for the behaviour that lives in JavaScript (test cases TC-164 to TC-172 and TC-175 in docs/college/TEST-CASES.md).

    python tools/check_ui.py [--base http://127.0.0.1:5098]

Runs each case in Microsoft Edge (Playwright) against a running copy of the app on the seed data, in Development, and
prints PASS or FAIL with what it saw. Nothing is saved: forms are typed into but not submitted, except the calculator,
which only reads. A screen reader still has to be tried by hand (part of TC-172). Exit code 1 when a check fails.

It signs in about a dozen times. With the local AI off, TC-171 answers at once and those sign-ins fall within a minute,
so start the app with the login limit raised, or TC-172 and TC-175 fail on refused logins:
    $env:Security__LoginAttemptsPerMinute = "1000"; dotnet run --urls http://127.0.0.1:5098
"""
import argparse
import sys
from playwright.sync_api import sync_playwright

LOGINS = {
    "priya": ("demo@aiwealth.local", "Demo@1234", "ClientLogin"), "lakshmi": ("lakshmi@aiwealth.local", "Demo@1234", "ClientLogin"),
    "arjun": ("arjun@aiwealth.local", "Demo@1234", "ClientLogin"), "anita": ("anita@aiwealth.local", "Demo@1234", "ClientLogin"),
    "admin": ("admin@aiwealth.local", "Admin@123", "AdminLogin"),
}
results: list[tuple[str, bool, str]] = []


def check(case: str, ok: bool, detail: str) -> None:
    results.append((case, ok, detail))
    print(f"{'PASS' if ok else 'FAIL'}  {case}  {detail}")


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", default="http://127.0.0.1:5098")
    base = ap.parse_args().base

    with sync_playwright() as p:
        browser = p.chromium.launch(channel="msedge")

        def session(who, **kw):
            ctx = browser.new_context(viewport=kw.pop("viewport", {"width": 1440, "height": 900}), **kw)
            page = ctx.new_page()
            if who:
                email, pw, door = LOGINS[who]
                page.goto(f"{base}/Account/{door}"); page.fill("#Email", email); page.fill("#Password", pw)
                page.click("form button[type=submit]"); page.wait_for_load_state("networkidle")
            return ctx, page

        theme = lambda page: page.evaluate("document.documentElement.getAttribute('data-bs-theme')")   # noqa: E731

        # TC-164 dark mode: the menu choice, a reload, and "same as this computer" following the system setting live.
        ctx, page = session("priya", color_scheme="light")
        page.goto(base + "/Investment/Holdings"); page.wait_for_load_state("networkidle")
        page.click(".topbar [aria-label='Theme']"); page.click("[data-set-theme='dark']"); page.wait_for_timeout(300)
        after_choice = theme(page)
        page.reload(); page.wait_for_load_state("networkidle")
        after_reload = theme(page)
        page.goto(base + "/Client/Dashboard"); page.wait_for_load_state("networkidle")
        other_page = theme(page)
        page.click(".topbar [aria-label='Theme']"); page.click("[data-set-theme='system']"); page.wait_for_timeout(300)
        page.emulate_media(color_scheme="dark"); page.wait_for_timeout(300)
        follows_dark = theme(page)
        page.emulate_media(color_scheme="light"); page.wait_for_timeout(300)
        follows_light = theme(page)
        # A second tab follows a change made in the first (storage event).
        other = ctx.new_page(); other.goto(base + "/Investment/Goals"); other.wait_for_load_state("networkidle")
        page.click(".topbar [aria-label='Theme']"); page.click("[data-set-theme='dark']"); other.wait_for_timeout(600)
        synced = theme(other)
        check("TC-164", (after_choice, after_reload, other_page, follows_dark, follows_light, synced) == ("dark", "dark", "dark", "dark", "light", "dark"),
              f"menu {after_choice}, reload {after_reload}, next page {other_page}, system dark {follows_dark}, system light {follows_light}, other tab {synced}")
        other.close()
        page.evaluate("localStorage.clear()")
        ctx.close()

        # TC-165 hide amounts: dashboard, chart tick, Holdings, a reload, and the Profile switch.
        ctx, page = session("priya")
        page.goto(base + "/Client/Dashboard"); page.wait_for_load_state("networkidle")
        page.click("[data-toggle-amounts]"); page.wait_for_timeout(300)
        shown = page.evaluate("[...document.querySelectorAll('.amt')].filter(s => !s.closest('.search-modal')).map(s => s.textContent)")
        all_masked = bool(shown) and all("••••" in t for t in shown)
        page.goto(base + "/Investment/Holdings"); page.wait_for_load_state("networkidle")
        holdings_masked = page.evaluate("[...document.querySelectorAll('.amt')].every(s => s.textContent.includes('••••'))")
        page.reload(); page.wait_for_load_state("networkidle")
        kept = page.evaluate("document.documentElement.classList.contains('hide-amounts')")
        page.click("[data-toggle-amounts]"); page.wait_for_timeout(300)
        back = page.evaluate("[...document.querySelectorAll('.amt')].every(s => !s.textContent.includes('••••'))")
        page.goto(base + "/Account/Profile"); page.wait_for_load_state("networkidle")
        page.check("[data-hide-amounts-choice]"); page.wait_for_timeout(200)
        page.goto(base + "/Investment/Holdings"); page.wait_for_load_state("networkidle")
        by_profile = page.evaluate("document.documentElement.classList.contains('hide-amounts')")
        check("TC-165", all_masked and holdings_masked and kept and back and by_profile,
              f"{len(shown)} figures masked on the dashboard: {all_masked}; Holdings masked: {holdings_masked}; kept after reload: {kept}; shown again: {back}; Profile switch: {by_profile}")
        page.evaluate("localStorage.clear()")
        ctx.close()

        # TC-166 search from the keyboard: Ctrl+K, typing, arrows, Enter; "/" opens it; Esc closes it.
        ctx, page = session("priya")
        page.goto(base + "/Client/Dashboard"); page.wait_for_load_state("networkidle")
        page.keyboard.press("Control+k"); page.wait_for_selector("#searchModal.show")
        page.wait_for_timeout(600)   # the cursor moves into the box once the fade ends
        focused = page.evaluate("document.activeElement.id")
        page.keyboard.type("fund"); page.wait_for_timeout(700)
        hits = page.locator("#searchResults a").count()
        page.keyboard.press("ArrowDown"); page.wait_for_timeout(100)
        moved = page.locator("#searchResults a[aria-selected='true']").get_attribute("id")
        target = page.locator("#searchResults a[aria-selected='true']").get_attribute("href")
        with page.expect_navigation():
            page.keyboard.press("Enter")
        page.wait_for_load_state("networkidle")
        landed = page.url.endswith(target)
        page.keyboard.press("/"); page.wait_for_timeout(600)
        slash = page.locator("#searchModal.show").count() == 1
        page.keyboard.press("Escape"); page.wait_for_timeout(500)
        closed = page.locator("#searchModal.show").count() == 0
        check("TC-166", focused == "searchInput" and hits >= 2 and moved == ("sr1" if hits > 1 else "sr0") and landed and slash and closed,
              f"cursor in box: {focused == 'searchInput'}; {hits} results for 'fund'; arrow moved to {moved}; Enter opened {target}: {landed}; '/' opens: {slash}; Esc closes: {closed}")
        ctx.close()

        # TC-167 calculator: the slider, a target, a range error, and the plain form with JavaScript off.
        ctx, page = session("priya")
        page.goto(base + "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12"); page.wait_for_load_state("networkidle")
        before = page.locator("[data-calc='finalValue']").inner_text()
        page.locator("input[type=range][data-sync='Input_MonthlySip']").fill("50000"); page.wait_for_timeout(900)
        slid = page.locator("[data-calc='finalValue']").inner_text()
        page.fill("#Input_TargetAmount", "10000000"); page.wait_for_timeout(900)
        target_shown = page.locator("[data-calc-target]").is_visible() and "₹" in page.locator("[data-calc='requiredSip']").inner_text()
        page.fill("#Input_MonthlySip", "5"); page.wait_for_timeout(900)
        error = page.locator("[data-calc-errors]").inner_text()
        ctx.close()
        ctx = browser.new_context(java_script_enabled=False)
        page = ctx.new_page()
        e, pw, door = LOGINS["priya"]
        page.goto(f"{base}/Account/{door}"); page.fill("#Email", e); page.fill("#Password", pw); page.click("form button[type=submit]")
        page.goto(base + "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12")
        page.fill("#Input_MonthlySip", "20000"); page.click("form[data-live-calc] noscript ~ button, form[data-live-calc] button[type=submit]")
        page.wait_for_load_state("load")
        no_js = "MonthlySip=20000" in page.url and "₹95,18,628" in page.content()
        ctx.close()
        check("TC-167", before != slid and target_shown and "Enter a monthly SIP between" in error and no_js,
              f"value {before} -> {slid} with the slider; target panel: {target_shown}; error for 5: {'Enter a monthly SIP between' in error}; without JavaScript: {no_js}")

        # TC-168 assisted edit on Bank: highlights, masked account number, and changing a field back.
        ctx, page = session("admin")
        page.goto(base + "/Admin/Clients?q=AIW100003"); page.wait_for_load_state("networkidle")
        cid = page.locator("a[href^='/Admin/Client/']").first.get_attribute("href").split("/")[-1]
        page.goto(f"{base}/Admin/Assist/{cid}/Bank"); page.wait_for_load_state("networkidle")
        ifsc = page.locator("[name='Input.Ifsc']"); original_ifsc = ifsc.input_value()
        ifsc.fill("DEMO0001234")
        page.fill("[name='Input.AccountNumber']", "123456789012"); page.wait_for_timeout(300)
        changed = page.locator(".assist-changed").count()
        summary = page.locator("[data-assist-changes]").inner_text()
        masked = "••••9012" in summary and "123456789012" not in summary
        ifsc.fill(original_ifsc); page.wait_for_timeout(300)
        after_undo = page.locator("[name='Input.Ifsc'].assist-changed").count()
        check("TC-168", changed >= 2 and masked and after_undo == 0 and "Was:" in page.content(),
              f"{changed} fields highlighted; account number masked in the summary: {masked}; IFSC changed back loses its highlight: {after_undo == 0}")
        ctx.close()

        # TC-169 compare tray.
        ctx, page = session("priya")
        page.goto(base + "/Investment/Schemes"); page.wait_for_load_state("networkidle")
        tray = page.locator("[data-compare-tray]"); boxes = page.locator("input[name=ids]")
        hidden_first = not tray.is_visible()
        boxes.nth(0).check(); one = tray.is_visible() and page.locator("[data-compare-go]").is_disabled()
        boxes.nth(1).check(); boxes.nth(2).check()
        three = page.locator("[data-compare-go]").is_enabled() and boxes.nth(3).is_disabled()
        page.click("[data-compare-go]"); page.wait_for_load_state("networkidle")
        opened = page.url.count("ids=") == 3 and "Growth of 100" in page.content()
        check("TC-169", hidden_first and one and three and opened, f"hidden at first: {hidden_first}; one ticked: {one}; three allowed, fourth blocked: {three}; opened Compare: {opened}")
        ctx.close()

        # TC-170 phone width: the menu opens and closes, and no page scrolls sideways.
        ctx, page = session("priya", viewport={"width": 390, "height": 844})
        page.goto(base + "/Client/Dashboard"); page.wait_for_load_state("networkidle")
        page.click(".topbar [data-bs-target='#sidebar']"); page.wait_for_timeout(500)
        opened = page.locator("#sidebar.show").count() == 1
        page.click("#sidebar .btn-close"); page.wait_for_timeout(500)
        closed = page.locator("#sidebar.show").count() == 0
        wide = []
        for url in ["/Client/Dashboard", "/Investment/Holdings", "/Investment/Insights", "/Investment/Schemes", "/Investment/Goals",
                    "/Investment/Calculator", "/Investment/Transactions", "/Investment/Compare?ids=1&ids=2", "/Reports?report=investments", "/Account/Profile"]:
            page.goto(base + url); page.wait_for_load_state("networkidle")
            if page.evaluate("document.documentElement.scrollWidth > window.innerWidth + 1"): wide.append(url)
        ctx.close()
        ctx, page = session("admin", viewport={"width": 390, "height": 844})
        for url in ["/Admin", "/Admin/Clients", "/Admin/Activity", "/Admin/Client/1", "/Admin/Client/8", "/Reports/Admin"]:
            page.goto(base + url); page.wait_for_load_state("networkidle")
            if page.evaluate("document.documentElement.scrollWidth > window.innerWidth + 1"): wide.append(url)
        ctx.close()
        check("TC-170", opened and closed and not wide, f"menu opens: {opened}, closes: {closed}; pages wider than the screen: {wide or 'none'}")

        # TC-171 the AI drawer: the fund page button asks straight away; a client who can't invest gets no drawer.
        ctx, page = session("priya")
        page.goto(base + "/Investment/Scheme/2"); page.wait_for_load_state("networkidle")
        page.click(".perspective [data-ask-ai]")
        page.wait_for_selector("#copilotLog .msg.ai:last-child .ai-limit", timeout=300_000)
        framed = all(page.locator("#copilotLog .msg.ai:last-child").inner_text().find(x) >= 0 for x in ["WHAT I FOUND", "Important limitation"])
        ctx.close()
        ctx, page = session("lakshmi")
        page.goto(base + "/Client/Dashboard"); page.wait_for_load_state("networkidle")
        no_drawer = page.locator("#aiDrawer").count() == 0
        no_buttons = page.locator("[data-ask-ai]:visible, [data-ask-ai-insights]:visible").count() == 0
        ctx.close()
        check("TC-171", framed and no_drawer and no_buttons, f"fund question answered in the frame: {framed}; Lakshmi has no drawer: {no_drawer} and no Ask AI buttons: {no_buttons}")

        # TC-172 stepper states (the screen reader part is by hand).
        ctx, page = session("arjun")
        page.goto(base + "/Onboarding/Documents"); page.wait_for_load_state("networkidle")
        arjun_changes = page.locator(".stepper li.changes").count()
        ctx.close()
        ctx, page = session("anita")
        page.goto(base + "/Onboarding/Personal"); page.wait_for_load_state("networkidle")
        done = page.locator(".stepper li.done .bi-check-lg").count()
        current = page.locator(".stepper li.is-current").count()
        numbered = page.locator(".stepper li:not(.done):not(.changes) .dot").count()
        labels = page.locator(".stepper .visually-hidden").all_inner_texts()
        ctx.close()
        check("TC-172", arjun_changes >= 1 and done >= 1 and current == 1 and numbered >= 1 and all(l.startswith("(") for l in labels),
              f"Arjun: {arjun_changes} step(s) marked changes required; Anita: {done} ticked, {current} current, {numbered} still numbered; spoken states: {', '.join(sorted(set(labels)))}")

        # TC-175 one theme everywhere: the app and the standalone Arthya page (/demo/arthya.html) share the choice, in both directions, live.
        ctx, app = session("priya", color_scheme="light")
        app.goto(base + "/Client/Dashboard"); app.wait_for_load_state("networkidle")
        demo = ctx.new_page(); demo.goto(base + "/demo/arthya.html"); demo.wait_for_load_state("networkidle")
        arthya = lambda: demo.evaluate("document.documentElement.getAttribute('data-theme')")   # noqa: E731
        start = arthya()
        app.click(".topbar [aria-label='Theme']"); app.click("[data-set-theme='dark']"); demo.wait_for_timeout(600)
        followed_app = arthya()
        demo.click("#themeBtn"); app.wait_for_timeout(600)
        app_followed = theme(app)
        demo.reload(); demo.wait_for_load_state("networkidle")
        kept = arthya()
        app.evaluate("localStorage.clear()")
        ctx.close()
        check("TC-175", start is None and followed_app == "dark" and app_followed == "light" and kept == "light",
              f"Arthya at first: {start or 'follows the computer'}; after Dark in the app: {followed_app}; app after Arthya's button: {app_followed}; Arthya after a reload: {kept}")

        browser.close()

    failed = [c for c, ok, _ in results if not ok]
    print(f"\n{len(results) - len(failed)} of {len(results)} checks passed" + (f"; failed: {', '.join(failed)}" if failed else ""))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
