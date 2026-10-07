"""Takes the screenshots in docs/screenshots from a running copy of the app.

    python tools/take_screenshots.py [--base http://127.0.0.1:5098] [--only 18,26]

Start the app first on SQL Server with the seed data (SQL Scripts 02 to 04), in Development so the demo logins show:
    set ASPNETCORE_ENVIRONMENT=Development & set ASPNETCORE_URLS=http://127.0.0.1:5098 & dotnet run --no-launch-profile
Uses the installed Microsoft Edge through Playwright. Nothing is saved in the app: the pages are only opened (and a few
form fields typed into, without saving).
"""
import argparse
import pathlib
from playwright.sync_api import sync_playwright

ROOT = pathlib.Path(__file__).resolve().parent.parent
OUT = ROOT / "docs" / "screenshots"
CLIENT_PW, ADMIN_PW = "Demo@1234", "Admin@123"
WHO = {
    "priya": ("demo@aiwealth.local", CLIENT_PW, "ClientLogin"),
    "rohan": ("rohan@aiwealth.local", CLIENT_PW, "ClientLogin"),
    "rahul": ("rahul@aiwealth.local", CLIENT_PW, "ClientLogin"),
    "sneha": ("sneha@aiwealth.local", CLIENT_PW, "ClientLogin"),
    "vikram": ("vikram@aiwealth.local", CLIENT_PW, "ClientLogin"),
    "arjun": ("arjun@aiwealth.local", CLIENT_PW, "ClientLogin"),
    "admin": ("admin@aiwealth.local", ADMIN_PW, "AdminLogin"),
}

# (file name, who, page, extra steps, options)
SHOTS = [
    ("01-landing-two-logins", None, "/", None, {"full": True}),
    ("02-registration", None, "/Account/Register", None, {}),
    ("03-admin-login", None, "/Account/AdminLogin", None, {}),
    ("04-onboarding-kyc", "sneha", "/Onboarding/Kyc", None, {"full": True}),
    ("05-onboarding-joint-holders", "vikram", "/Onboarding/Personal", None, {"full": True}),
    ("06-review-and-submit", "rahul", "/Onboarding/Review", None, {"full": True}),
    ("07-client-dashboard-submitted", "rahul", "/Client/Dashboard", None, {"full": True}),
    ("08-client-sees-corrections", "arjun", "/Client/Dashboard", None, {"full": True}),
    ("09-admin-dashboard", "admin", "/Admin", None, {"full": True}),
    ("10-admin-client-search", "admin", "/Admin/Clients", None, {"full": True}),
    ("11-admin-section-review", "admin", "/Admin/Client/4?tab=onboarding", None, {}),
    ("12-admin-assisted-edit", "admin", "/Admin/Assist/3/Personal", "assist", {"full": True}),
    ("13-readiness-panel", "admin", "/Admin/Client/6", None, {"full": True}),
    ("14-verification-history", "admin", "/Admin/Client/1?tab=history", None, {"full": True}),
    ("15-admin-reports", "admin", "/Reports/Admin", None, {"full": True}),
    ("16-scheme-nav-chart", "priya", "/Investment/Scheme/2", None, {"full": True}),
    ("17-trade", "priya", "/Investment/Trade?schemeId=2", None, {"full": True}),
    ("18-holdings-and-pnl", "priya", "/Investment/Holdings", None, {"full": True}),
    ("19-sip-plans", "priya", "/Investment/Sip", None, {}),
    ("20-client-report", "priya", "/Reports?report=investments", None, {"full": True}),
    ("21-ai-assistant-mock-mode", "priya", "/Client/Dashboard", "ask", {}),   # with the local AI stopped
    ("22-ai-assistant-local-model", "priya", "/Client/Dashboard", "ask", {"timeout": 300_000}),   # with LocalAI\start-ai.ps1 running
    ("23-scenario-calculator", "priya", "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12&StepUpPercent=5&LumpSum=0&TargetAmount=10000000", None, {"full": True}),
    # version 1.3
    ("24-design-system", None, "/Home/Design", None, {"full": True}),
    ("25-dashboard-dark-mode", "priya", "/Client/Dashboard", None, {"dark": True}),
    ("26-ai-insights", "priya", "/Investment/Insights", None, {"full": True}),
    ("27-explore-funds", "priya", "/Investment/Schemes", None, {"full": True}),
    ("28-compare", "priya", "/Investment/Compare?ids=1&ids=2&ids=16", None, {"full": True}),
    ("29-fund-ai-perspective", "priya", "/Investment/Scheme/1", None, {"full": True}),
    ("30-goal-cards", "priya", "/Investment/Goals", None, {}),
    ("31-activity-log", "admin", "/Admin/Activity", None, {}),
    ("32-quick-search", "priya", "/Client/Dashboard", "search", {}),
    ("33-hide-amounts", "priya", "/Client/Dashboard", "hide", {}),
    ("34-mobile-dashboard", "priya", "/Client/Dashboard", None, {"mobile": True, "full": True}),
    ("35-forgot-password", None, "/Account/ForgotPassword", None, {}),
    ("36-profile-and-settings", "priya", "/Account/Profile", None, {}),
    ("37-stocks", "rohan", "/Investment/Stocks", None, {"full": True}),
    ("38-ai-suggestions", "rohan", "/Investment/Suggestions", None, {"full": True}),
    ("39-why-rejected", "admin", "/Admin/Client/8", None, {}),
]


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", default="http://127.0.0.1:5098")
    ap.add_argument("--only", default="")
    args = ap.parse_args()
    only = {s.strip() for s in args.only.split(",") if s.strip()}
    OUT.mkdir(parents=True, exist_ok=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(channel="msedge")
        pages = {}
        for name, who, url, step, opt in SHOTS:
            if only and name[:2] not in only:
                continue
            key = (who, opt.get("dark", False), opt.get("mobile", False))
            if key not in pages:
                ctx = browser.new_context(
                    viewport={"width": 390, "height": 844} if opt.get("mobile") else {"width": 1440, "height": 900},
                    device_scale_factor=2 if opt.get("mobile") else 1, color_scheme="dark" if opt.get("dark") else "light")
                page = ctx.new_page()
                if who:
                    email, pw, door = WHO[who]
                    page.goto(f"{args.base}/Account/{door}")
                    page.fill("#Email", email)
                    page.fill("#Password", pw)
                    page.click("form button[type=submit]")
                    page.wait_for_load_state("networkidle")
                pages[key] = page
            page = pages[key]
            page.goto(args.base + url)
            page.wait_for_load_state("networkidle")
            page.evaluate("try{localStorage.removeItem('aiw-hide-amounts'); document.documentElement.classList.remove('hide-amounts')}catch{}")
            if step == "assist":
                page.fill("[name='Input.City']", "Gandhinagar")
                page.fill("[name='Input.Pincode']", "382010")
            elif step == "ask":
                page.click(".topbar [data-ask-ai]")
                page.wait_for_timeout(500)
                page.click("#copilot [data-copilot-ask]:has-text('What do you suggest')")
                page.wait_for_selector("#copilotLog .msg.ai:last-child .ai-limit", timeout=opt.get("timeout", 60_000))
            elif step == "search":
                page.keyboard.press("Control+k")
                page.wait_for_selector("#searchModal.show")
                page.wait_for_timeout(400)
                page.keyboard.type("flexi")
                page.wait_for_timeout(900)
            elif step == "hide":
                page.click("[data-toggle-amounts]")
            page.wait_for_timeout(900)   # charts animate in
            page.screenshot(path=str(OUT / f"{name}.png"), full_page=opt.get("full", False))
            if step == "hide":
                page.click("[data-toggle-amounts]")
            print("saved", name)
        browser.close()


if __name__ == "__main__":
    main()
