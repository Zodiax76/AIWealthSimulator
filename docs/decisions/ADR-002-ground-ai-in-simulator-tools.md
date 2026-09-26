# ADR-002: Ground the AI co-pilot in simulator tools

## Status
Accepted. The grounding design stands; the choice of Claude as the model is superseded by [ADR-006](ADR-006-private-local-model.md), which moved to a private local model.

## Date
2026-09-25

## Context
"AI-driven" wealth tools often let a language model produce financial figures directly. Models are unreliable at multi-step compounding and probability, and an unverifiable number in a financial answer does harm. The simulator already has a deterministic engine that can answer these questions exactly.

## Decision
Claude (`claude-opus-5`, via the official Anthropic C# SDK and the Messages API) gets three tools backed by the engine: `get_portfolio`, `project_goal` and `stress_test`. The system prompt tells it to take every figure from a tool and to test any recommendation with `project_goal` first. `AIService` runs the tool loop itself (at most 6 rounds), records each call, and returns the calls to the browser, which shows them under the answer. Without a key, or when the API fails, a rules engine answers instead and the reply is labelled with its source.

## Alternatives considered
- **Put the portfolio in the prompt and let the model reason.** Simpler, but probabilities and SIP figures would be the model's own estimates, which users can't reproduce. Rejected.
- **The SDK's beta `BetaToolRunner`.** Less loop code, but it's a beta surface, and a manual loop makes it easy to record every call and fall back safely. Rejected for now; revisit when it's stable.
- **Server-side fallback models on refusal (beta).** Would help with rare refusals, but adds a beta dependency for an educational app. A refusal gets a polite message instead. Can be added later.

## Consequences
- Answers can be checked: the numbers shown by the AI are exactly the numbers on the planner page for the same what-if.
- Several round trips per answer mean 10–60 seconds of latency. The panel shows a working state, and the endpoints are rate limited.
- The co-pilot sends portfolio data to Anthropic. The privacy page says so.
