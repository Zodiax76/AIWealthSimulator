"""The narrated walkthrough of AI Wealth Simulator (version 1.3): one scene per chapter, one beat per spoken line.

Each beat is (narration, action, argument). The recorder performs the action, then holds the picture for as long as
the line takes to speak (tools/record_demo_video.py). Each scene signs in as one demo person first ("as"), which is
cut from the clip, and starts on one page ("start").

Actions: wait, goto, hover, move, click, scroll, type (selector, text), select (selector, value), press (key),
keys (text typed into whatever has focus), ask (a question for the AI assistant drawer).

The database is reset to the seed before recording, so the figures are the seeded ones. Scene "stocks" buys five
shares for Rohan, which the "suggestions" scene after it takes into account (no second banking pick).
"""

CLIENT = "ClientLogin"
ADMIN = "AdminLogin"
PRIYA = ("demo@aiwealth.local", "Demo@1234", CLIENT)
ROHAN = ("rohan@aiwealth.local", "Demo@1234", CLIENT)
OPS = ("admin@aiwealth.local", "Admin@123", ADMIN)

SCENES = [
    {"id": "00-welcome", "title": "Welcome", "as": None, "start": "/", "beats": [
        ("This is AI Wealth Simulator, an educational wealth platform for Indian investors. It covers the whole journey: "
         "opening an account, getting verified, and then investing in mutual funds and stocks, with an AI that explains every number.", "move", (720, 420)),
        ("Everything is synthetic. No real money moves, no real KYC is done, and every person, fund and price is made up for practice.", "scroll", 700),
        ("Clients and the operations team each have their own door, with a separate sign-in page.", "hover", "a[href='/Account/ClientLogin']"),
    ]},
    {"id": "01-onboarding", "title": "Opening an account", "as": ("sneha@aiwealth.local", "Demo@1234", CLIENT), "start": "/Onboarding/Kyc", "beats": [
        ("A new client works through seven steps: KYC, personal details, nominees, bank details, documents and a final review. "
         "The stepper shows what's done, where they are, and anything operations has sent back.", "hover", ".stepper"),
        ("The first real choice is the client type: individual, joint, NRE or NRO, or a minor. The form, the checks and the "
         "documents asked for all change with it.", "hover", "text=Two or three adult holders"),
    ]},
    {"id": "02-submit", "title": "Review and submit", "as": ("rahul@aiwealth.local", "Demo@1234", CLIENT), "start": "/Onboarding/Review", "beats": [
        ("Before submitting, the client sees everything on one page, with a link to edit each section.", "scroll", 650),
        ("After submitting, the dashboard shows the status, what operations is doing, and anything the client still needs to do.", "goto", "/Client/Dashboard"),
    ]},
    {"id": "03-operations", "title": "The operations desk", "as": OPS, "start": "/Admin", "beats": [
        ("Operations has its own dashboard: clients at every stage, applications waiting for review, and clients who may need help.", "move", (760, 260)),
        ("Charts show the onboarding funnel and every client's status, and a feed shows what happened most recently.", "scroll", 760),
        ("Client search runs on the server, with filters, sorting and paging. Each row offers the next decision for that client.", "goto", "/Admin/Clients"),
        ("Opening a client shows the readiness check, worked out on the server. Verify and Mark investment ready are separate "
         "decisions, and each one unlocks only when its checks pass.", "goto", "/Admin/Client/6"),
    ]},
    {"id": "04-assist", "title": "Reviewing and assisting", "as": OPS, "start": "/Admin/Client/4?tab=onboarding", "beats": [
        ("Every section gets its own review, verified or sent back with a remark, and the bar at the top jumps straight to each one.", "hover", ".section-nav"),
        ("If a client is stuck, an admin can fill in a section for them. The page says clearly who is editing.", "goto", "/Admin/Assist/3/Personal"),
        ("Each changed field is highlighted with what it was before, and a reason is required.", "type", ("[name='Input.Pincode']", "380099")),
        ("Everything lands in the activity log: status changes, reviews, assisted edits, client replies and notes, across every client.", "goto", "/Admin/Activity"),
        ("", "select", ("select[name='kind']", "assist")),
    ]},
    {"id": "05-dashboard", "title": "The investor's dashboard", "as": PRIYA, "start": "/Client/Dashboard", "beats": [
        ("Once a client is investment ready, the dashboard becomes a wealth overview: current value, what it cost, total returns, "
         "and XIRR, the yearly return that allows for when each rupee went in.", "hover", ".kpi-row"),
        ("The chart replays every transaction at each day's synthetic price, so you see the portfolio grow against what was invested.", "click", "[data-range='Max']"),
        ("Below it: the allocation, recent transactions, upcoming SIP instalments, and an AI insight card.", "scroll", 640),
    ]},
    {"id": "06-insights", "title": "AI insights", "as": PRIYA, "start": "/Investment/Insights", "beats": [
        ("The AI insights page is the portfolio's health check. Five fixed rules give a score out of ten.", "hover", ".health-gauge"),
        ("Each check says what was found, why it matters, and the data behind it: diversification, concentration, risk fit, cost and goals.", "hover", "#check-concentration"),
        ("It compares your mix with the model mix for your risk profile, and shows which holdings moved your returns. "
         "The AI assistant can put all of this into words, but the rules decide every status and every number.", "scroll", 700),
    ]},
    {"id": "07-explore", "title": "Exploring funds", "as": PRIYA, "start": "/Investment/Schemes", "beats": [
        ("There are twelve fictional funds, with search, filters and sorting, each card showing its one-year and three-year return, "
         "its riskometer and its cost.", "move", (840, 420)),
        ("", "select", ("select[name='assetClass']", "Equity")),
        ("Each fund has an AI perspective: how it performed against its peers, how much it swings, what it costs, and whether it fits your profile.", "goto", "/Investment/Scheme/2"),
        ("", "hover", ".perspective"),
        ("Compare puts up to three funds or stocks on one chart, each starting at a hundred, with their key facts side by side.", "goto", "/Investment/Compare?ids=1&ids=2&ids=16"),
    ]},
    {"id": "08-stocks", "title": "Stocks", "as": ROHAN, "start": "/Investment/Stocks", "beats": [
        ("The simulator also has fifteen fictional companies, one per sector. A single company is riskier than a fund, so every stock sits at Very High on the riskometer.", "scroll", 300),
        ("Shares are bought in whole numbers: the amount is simply the number of shares times today's price.", "goto", "/Investment/Trade?schemeId=16"),
        ("", "type", ("#Quantity", "5")),
        ("The order goes through the same checks as a fund purchase, and the shares appear in the holdings straight away.", "click", "form[action='/Investment/Trade'] button[type='submit']"),
    ]},
    {"id": "09-suggestions", "title": "AI suggestions", "as": ROHAN, "start": "/Investment/Suggestions", "beats": [
        ("AI suggestions answer what to do next. They come from clear rules, so they're the same every time, and each one can be explained.", "move", (640, 180)),
        ("A fund for each part of the model mix, the best return after costs among the funds the riskometer allows.", "hover", "text=Funds for your model mix"),
        ("Rebalancing moves for any asset class more than five points off the model mix, in rupees.", "hover", "h2:has-text('Rebalancing')"),
        ("The SIP each goal needs for an eighty percent chance, from two thousand simulated market paths. And for a Growth "
         "profile like Rohan's, up to three stocks from sectors he doesn't own yet.", "hover", "h2:has-text('Stocks')"),
    ]},
    {"id": "10-assistant", "title": "The AI assistant", "as": PRIYA, "start": "/Client/Dashboard", "beats": [
        ("The AI assistant opens from any page. Its language model runs privately on this computer; here it's switched off, "
         "so mock mode answers instead, from exactly the same tools.", "ask", "What do you suggest I invest in?"),
        ("Every answer has the same frame: what it found, the data behind it, and the limitation. You can open each tool call, "
         "and a check flags any number that no tool produced.", "click", "#copilotLog .msg:last-child details summary"),
        ("It answers what-if questions too, with a deterministic calculator, labelled as an illustration, not a promise.", "ask", "What if I invest 10,000 a month for 15 years at 12%?"),
    ]},
    {"id": "11-planning", "title": "Planning", "as": PRIYA, "start": "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12&StepUpPercent=5&LumpSum=0", "beats": [
        ("The SIP calculator updates as you type, and the server still does the maths.", "hover", ".calc-form"),
        ("Give it a target and it works out the monthly SIP you'd need to reach it.", "type", ("#Input_TargetAmount", "10000000")),
        ("Goals are cards: the target today and after inflation, progress so far, the chance of getting there, and the SIP for an eighty percent chance.", "goto", "/Investment/Goals"),
        ("Stress tests replay a market shock, such as a two thousand eight style crash, on the holdings you really have.", "goto", "/Investment/StressTest"),
    ]},
    {"id": "12-extras", "title": "Made for presenting", "as": PRIYA, "start": "/Client/Dashboard", "beats": [
        ("A few touches make it easy to demonstrate. The eye hides every rupee figure, charts included, when you're sharing your screen.", "click", "[data-toggle-amounts]"),
        ("", "click", "[data-toggle-amounts]"),
        ("Control and K opens quick search, to jump to any fund, stock or page.", "press", "Control+k"),
        ("", "keys", "flexi"),
        ("", "press", "Escape"),
        ("And there's a dark mode, which also follows your computer's setting.", "click", ".topbar [aria-label='Theme']"),
        ("", "click", "[data-set-theme='dark']"),
    ]},
    {"id": "13-close", "title": "Under the hood", "as": None, "start": "/Home/Design", "beats": [
        ("Underneath, it's a single ASP.NET Core MVC app with plain ADO.NET and SQL Server, plus built-in demo data when SQL Server "
         "isn't there. One design system, shown on its own page, styles every screen in light and dark.", "scroll", 600),
        ("Over four hundred automated tests cover the rules, both data stores and every page. On Windows or a Mac, one set-up file "
         "creates the database and the local AI, and one start file runs everything. That's AI Wealth Simulator.", "scroll", -600),
    ]},
]
