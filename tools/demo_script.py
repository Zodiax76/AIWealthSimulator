"""The narrated walkthrough of AI Wealth Simulator: one scene per chapter, one beat per spoken line.

Each beat is (narration, action, argument). The recorder performs the action, then holds the picture for as long as
the line takes to speak (tools/record_demo_video.py). Each scene signs in as one demo person first ("as"), which is
cut from the clip, and starts on one page ("start").

The database is reset to the seed before recording, so the figures are the seeded ones. Scene "stocks" buys five
shares for Rohan, which the "suggestions" scene after it takes into account (no second banking pick).
"""

CLIENT = "ClientLogin"
ADMIN = "AdminLogin"

SCENES = [
    {"id": "00-welcome", "title": "Welcome", "as": None, "start": "/", "beats": [
        ("This is AI Wealth Simulator, an educational platform for Indian investors. It covers the whole journey: opening an "
         "account, getting verified, and then investing in mutual funds and stocks, with an AI assistant that explains every number.", "wait", None),
        ("Everything here is synthetic. No real money moves, no real KYC is done, and every person, fund and price is made up for practice.", "scroll", 420),
        ("There are two separate doors: Client Login for investors, and Admin Login for the operations team who verify them.", "hover", "a[href='/Account/ClientLogin']"),
    ]},
    {"id": "01-onboarding", "title": "Opening an account", "as": ("sneha@aiwealth.local", "Demo@1234", CLIENT), "start": "/Onboarding/Kyc", "beats": [
        ("A new client registers, then works through seven steps: KYC, personal details, nominees, bank details, documents, "
         "and a final review. The bar at the top always shows where they are.", "move", (960, 250)),
        ("The first real choice is the client type: individual, joint, NRE or NRO, or a minor. The form, the checks and the "
         "documents asked for all change with it.", "hover", "text=Two or three adult holders"),
    ]},
    {"id": "02-joint", "title": "A joint account", "as": ("vikram@aiwealth.local", "Demo@1234", CLIENT), "start": "/Onboarding/Personal", "beats": [
        ("Here is a joint account. The second holder has their own details and PAN. While operations is reviewing, "
         "everything is locked, so nothing changes under the reviewer's feet.", "scroll", 560),
    ]},
    {"id": "03-submit", "title": "Review and submit", "as": ("rahul@aiwealth.local", "Demo@1234", CLIENT), "start": "/Onboarding/Review", "beats": [
        ("Before submitting, the client sees everything on one page, with a link to edit each section.", "scroll", 650),
        ("After submitting, the dashboard shows the status, what operations is doing, and any action the client still needs to take.", "goto", "/Client/Dashboard"),
    ]},
    {"id": "04-operations", "title": "The operations desk", "as": ("admin@aiwealth.local", "Admin@123", ADMIN), "start": "/Admin", "beats": [
        ("Operations signs in through the admin door. The dashboard counts clients at every stage of onboarding.", "move", (700, 420)),
        ("Client search runs on the server, with filters, sorting and paging. Each row offers the next decision for that client's status.", "goto", "/Admin/Clients"),
        ("The More menu holds the rest: review, assist, request corrections, verify, and reports.", "click", "tr:has-text('Rahul') button:has-text('More')"),
        ("Opening a client shows the readiness check, worked out on the server. Verify Client and Mark Investment Ready are "
         "separate decisions, and each one unlocks only when its checks pass.", "goto", "/Admin/Client/6"),
    ]},
    {"id": "05-assist", "title": "Reviewing and assisting", "as": ("admin@aiwealth.local", "Admin@123", ADMIN), "start": "/Admin/Client/4?tab=onboarding", "beats": [
        ("Every section gets its own review: verified, or changes required, with a remark the client will see.", "scroll", 520),
        ("If a client is stuck, an admin can fill in a section for them. The page says clearly who is editing, a reason is "
         "required, and every old and new value goes into an audit log. The client can even be asked to confirm the change.", "goto", "/Admin/Assist/3/Bank"),
        ("The history keeps every step, with who did it and when.", "goto", "/Admin/Client/1?tab=history"),
    ]},
    {"id": "06-funds", "title": "Investing in mutual funds", "as": ("demo@aiwealth.local", "Demo@1234", CLIENT), "start": "/Client/Dashboard", "beats": [
        ("Once a client is investment ready, the simulator opens up. Priya's dashboard shows her portfolio, her gains, and the AI assistant.", "scroll", 380),
        ("There are twelve fictional funds across equity, debt, hybrid, gold and liquid, each with its riskometer, cost and one-year return.", "goto", "/Investment/Schemes"),
        ("Each fund has three years of synthetic daily prices, made by a fixed formula, so the numbers are the same on every computer.", "goto", "/Investment/Scheme/2"),
        ("", "click", "a:has-text('3Y')"),
        ("Holdings show what each fund cost, what it's worth today, and the realised and unrealised profit, worked out on average cost.", "goto", "/Investment/Holdings"),
        ("SIPs invest a fixed amount every month, and the transactions page keeps the full ledger.", "goto", "/Investment/Sip"),
    ]},
    {"id": "07-stocks", "title": "Stocks", "as": ("rohan@aiwealth.local", "Demo@1234", CLIENT), "start": "/Investment/Stocks", "beats": [
        ("The simulator also has fifteen fictional listed companies. Because one company is riskier than a whole fund, every "
         "stock sits at Very High on the riskometer.", "scroll", 320),
        ("Each company has its own synthetic price history, and a volatility figure that shows how much it swings.", "goto", "/Investment/Scheme/16"),
        ("Shares are bought in whole numbers. The amount is simply the number of shares times today's price.", "goto", "/Investment/Trade?schemeId=16"),
        ("", "type", ("#Quantity", "5")),
        ("The order goes through the same checks as a fund purchase, and the shares appear in the holdings straight away.", "click", "form[action='/Investment/Trade'] button[type='submit']"),
    ]},
    {"id": "08-suggestions", "title": "AI suggestions", "as": ("rohan@aiwealth.local", "Demo@1234", CLIENT), "start": "/Investment/Suggestions", "beats": [
        ("This is where the AI helps you decide what to do next. The suggestions come from clear rules, so they're the same "
         "every time and each one can be explained. The AI assistant then puts them into plain words.", "move", (640, 180)),
        ("First, a fund for each part of the model mix for your risk profile: the best return after costs among the funds your riskometer allows.", "hover", "text=Funds for your model mix"),
        ("Next, rebalancing. Any asset class more than five points away from the model mix gets a buy or a sell in rupees, "
         "and the page says how much new money that needs, or how much it frees.", "hover", "h2:has-text('Rebalancing')"),
        ("Then the SIP each goal needs. The Monte Carlo engine runs two thousand market paths and finds the monthly amount that gives an eighty percent chance.", "hover", "text=SIP for each goal"),
        ("And stocks. Rohan has a Growth profile, so up to ten percent of his portfolio can go into direct shares. The rules pick "
         "up to three companies from sectors he doesn't own yet, ranked by return for the risk taken, with share counts that fit "
         "the budget. Each Buy button opens a ready-filled order.", "hover", "h2:has-text('Stocks')"),
    ]},
    {"id": "09-cautious", "title": "Suggestions for a cautious investor", "as": ("demo@aiwealth.local", "Demo@1234", CLIENT), "start": "/Investment/Suggestions", "beats": [
        ("Priya has a Balanced profile. Direct shares are above her riskometer limit, so instead of stock picks she gets a plain "
         "reason, and diversified funds cover her equity share.", "hover", "text=Direct shares don't suit"),
        ("For her retirement goal, the rules suggest raising the SIP to reach an eighty percent chance.", "hover", "text=Retire at 55"),
    ]},
    {"id": "10-assistant", "title": "The AI assistant", "as": ("demo@aiwealth.local", "Demo@1234", CLIENT), "start": "/Client/Dashboard", "beats": [
        ("The AI assistant answers questions about your own money. Its language model runs privately on this computer. Here "
         "it's switched off, so mock mode answers instead, from exactly the same tools.", "hover", "#copilot"),
        ("Ask what to invest in, and it calls the suggestions tool and explains the result.", "ask", "What do you suggest I invest in?"),
        ("Every figure comes from a server calculation. You can open each tool call under the answer, and a grounding check "
         "flags any number that no tool produced.", "click", "#copilotLog .msg:last-child details summary"),
        ("It answers what-if questions too, with a deterministic SIP calculator, labelled as an illustration, not a promise.", "ask", "What if I invest 10,000 a month for 15 years at 12%?"),
    ]},
    {"id": "11-planning", "title": "Planning and reports", "as": ("demo@aiwealth.local", "Demo@1234", CLIENT), "start": "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12&StepUpPercent=0&LumpSum=0", "beats": [
        ("The SIP calculator shows, year by year, how a monthly investment could grow at a return you assume.", "hover", "canvas"),
        ("The goal planner runs a Monte Carlo simulation and shows the range of outcomes, from cautious to hopeful.", "goto", "/Investment/Planner/1"),
        ("Stress tests apply a market shock, such as a two thousand eight style crash, to the holdings you really have.", "goto", "/Investment/StressTest"),
        ("Reports cover profile, onboarding, holdings, transactions and SIPs, with CSV export and print to PDF.", "goto", "/Reports?report=transactions"),
    ]},
    {"id": "12-close", "title": "Under the hood", "as": ("admin@aiwealth.local", "Admin@123", ADMIN), "start": "/Reports/Admin", "beats": [
        ("Operations gets reports too: assets by class, the onboarding funnel, and clients by type and status.", "scroll", 400),
        ("Underneath, it's a single ASP.NET Core MVC app with plain ADO.NET and SQL Server, plus a built-in demo data mode when "
         "SQL Server isn't there. Three hundred and seventy-six automated tests cover the rules, both data stores and every page.", "scroll", -400),
        ("On Windows or a Mac, one set-up file creates the database and downloads the local AI, and one start file runs everything. "
         "That's AI Wealth Simulator.", "move", (960, 300)),
    ]},
]
