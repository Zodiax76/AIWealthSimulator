# Routes and API

Every POST needs an antiforgery token: the hidden form field, or the `RequestVerificationToken` header for JSON calls.

## Pages

| Route | Who | Purpose |
|---|---|---|
| `GET /` | Anyone | Landing page. Signed-in users are redirected to their home |
| `GET /Home/Privacy` | Anyone | Data handling and capital-market assumptions |
| `GET, POST /Account/Login` | Anyone | Sign in (rate limited) |
| `GET, POST /Account/Register` | Anyone | Create a client account, then go to onboarding (rate limited) |
| `POST /Account/Logout` | Signed in | Sign out |
| `GET /Account/AccessDenied` | Anyone | Shown for the wrong role |
| `GET /Client/Dashboard` | Client | KPIs, allocation, goal odds, holdings, AI co-pilot |
| `GET /Onboarding` | Client | Redirects to the current step |
| `GET, POST /Onboarding/Personal` · `/Kyc` · `/Bank` · `/Nominee` · `/Risk` | Client | Wizard steps. Fields use the `Input.` prefix. Skipping ahead, by GET or POST, redirects to the current step |
| `GET /Onboarding/Review` · `POST /Onboarding/Submit` | Client | Review, readiness checklist, submit |
| `GET /Investment/Funds` | Client | Catalogue with suitability and holdings |
| `GET, POST /Investment/Transact?fundId=&type=` | Client | Purchase, SIP or redemption |
| `GET /Investment/Transactions` | Client | Latest transactions |
| `GET /Investment/Goals?edit=` · `POST /Investment/SaveGoal` · `POST /Investment/DeleteGoal/{id}` | Client | Goal list and form |
| `GET /Investment/Planner/{id}?extraSip=&haircut=&model=` | Client | Monte Carlo planner with what-ifs (bookmarkable) |
| `GET /Investment/StressTest` | Client | All four scenarios on current holdings |
| `GET /Admin?SearchText=&KycStatus=&OnboardingStatus=&Page=` | Admin | Client search |
| `GET /Admin/Client/{id}` · `POST /Admin/Review` | Admin | Application detail and approve/reject (fields use the `Review.` prefix) |
| `GET /Reports` | Admin | AUM, funnel, top funds |
| `GET /demo/arthya.html` | Anyone | Arthya adviser dashboard demo. Its co-pilot calls AIWealth Advisor directly |
| `GET /health` | Anyone | Liveness |
| `GET /health/details` | Anyone | `{"status":"healthy","dataMode":"demo"\|"sql","localAi":{"available":true,"model":"aiwealth-advisor:3b","url":"http://127.0.0.1:11535"}}`. Used by the launcher. It has no client data. |

## Co-pilot JSON API

Client role only, rate limited to 12 calls a minute. Property names are camelCase. Tool outputs inside `toolCalls[].output` are snake_case JSON strings.

### `POST /AI/Insights`

No body. Returns an `AdvisorReply` with the three to five most important observations.

### `POST /AI/Ask`

```json
{
  "question": "What SIP gets Retire at 55 to 80%?",
  "history": [
    { "role": "user", "text": "Am I on track?" },
    { "role": "assistant", "text": "..." }
  ]
}
```

- `question`: required, 2–1,000 characters.
- `history`: optional, at most 20 turns. Roles other than `user` and `assistant` are dropped, as are blank turns. The server keeps the last 12, cuts each to 4,000 characters, and drops the oldest until the total is at most 16,000.
- The body is limited to 64 KB (`413` above that).

### Response: `AdvisorReply`

```json
{
  "text": "Your retirement goal has a 58.5% chance of being reached by 2044. For an 80% chance you would need ₹46,000 a month.",
  "source": "local",
  "model": "aiwealth-advisor:3b",
  "toolCalls": [
    {
      "name": "project_goal",
      "input": "{\"goal_id\":1}",
      "output": "{\"goal\":\"Retire at 55\",\"probability_percent\":58.5,\"target_confidence_percent\":80,\"required_monthly_sip_for80_percent\":46000,...}",
      "isError": false
    }
  ],
  "unverifiedFigures": []
}
```

- `source` is `"local"` when AIWealth Advisor answered, and `"rules"` for the built-in engine (local AI switched off or not running).
- `unverifiedFigures` lists any ₹ amount or percentage in `text` that doesn't match a tool result or the question. The chat shows these as "Check these figures".
- Errors: `400` for invalid input, `413` for an oversized body, `429` for rate limiting.

### Tools offered to the model

| Tool | Input | Output (main fields) |
|---|---|---|
| `get_portfolio` | none | current_value(_text), invested(_text), gain(_text), overall_return_percent, allocation[], holdings[] (value, gain, return_percent, share_of_total_gain_percent), goals[] (with goal_id), model_allocation_for_profile[] |
| `project_goal` | `goal_id` (required), `extra_monthly_sip` (0–10 L), `return_haircut_percent` (0–6), `use_model_allocation` | probability_percent, target_confidence_percent (80), required_monthly_sip_for80_percent, target_inflated, median/p10/p90_corpus, corpus_set_aside_today(_text) with its meaning, expected_return_percent, volatility_percent |
| `simulate_sip` | `years` (1–40, required), `monthly_sip`, `lump_sum`, `annual_step_up_percent`, `use_model_allocation` | total_invested(_text), median/p10/p90_value(_text), range_coverage_percent (80), range_meaning, expected_return_percent |
| `stress_test` | `scenario` ∈ EquityCrash, RateShock, RupeeFall, Stagflation | description, value_before, impact, value_after, by_asset_class[] |
| `risk_metrics` | none | expected_return_percent, volatility_percent, one_year_value_at_risk(_text), equity_percent against equity_ceiling_percent, largest_holding(_percent), by_category[], by_riskometer[], holdings_above_profile[], data_limitations |
| `compare_funds` | `funds`: 2 or 3 names or scheme codes | funds[] (category, risk_level, expense_ratio_percent, nav, min_investment, suitable_for_profile, held_value), note on missing history |
| `lookup_knowledge` | `topic` | found, articles[] (title, text), available_topics[] when nothing matches |

## Local AI endpoint (used by the app and the dashboard)

AIWealth Advisor is a private Ollama instance at `http://127.0.0.1:11535`. The app calls `POST /api/chat` with `stream: false` and `tools`, and `GET /api/tags` to check that the model is installed. See [LocalAI/README.md](../LocalAI/README.md).