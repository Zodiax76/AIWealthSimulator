# ADR-013: Every AI request runs an explicit hook pipeline and leaves a trace

## Status
Accepted.

## Date
2026-10-13

## Context
The professor's brief requires an AI hook API: pre-processing guardrails (validation, authorisation, prompt-injection
and sensitive-data checks, routing, budgets), controlled tool-calling hooks, post-generation citation and schema
validation, a safe fallback, and an execution trace an administrator can inspect, "more than decorative logging".
Before this, the checks that existed (a tool allowlist, per-client tools, a numeric grounding check, a rate limit) were
written inline in `AIService` and left no record of what happened in a request.

## Decision
- **One contract.** `IAiHook` has a name, a stage (Pre, Retrieval, Context, Post), an order and a failure mode, and
  returns Passed, Modified, Blocked or Skipped with a detail. `IToolCallHook` checks one tool call before it runs.
- **One pipeline** (`AiPipeline`) runs the hooks by stage and order around the generation step, stops at the first
  block, sends a post-generation block to a fallback, and records every hook as a trace stage with its outcome, time
  and detail. The copilot, insights, admin summaries and the learning assistant all go through it.
- **Guards fail closed, helpers fail open.** Validation, authorisation, injection, the token budget, the tool policy and
  every post-generation check block the request if they throw; redaction, routing, retrieval and the numeric check
  are skipped instead, because they can't make an answer unsafe by being absent.
- **Authorisation on the server**, from the signed-in user's claims, never the request body: a client only about their
  own record, and the copilot only for an investment-ready client (as the UI already did); admin summaries for admins.
- **Tool calls** pass the allowlist offered for that request, JSON-schema argument validation, an ownership check on
  goal ids and a call limit; a refused call isn't executed and the model gets the reason as the tool's error. There is
  no tool for SQL, files, a shell or orders.
- **Traces** are stored in `AiTraces` and `AiTraceStages` (questions after identifier redaction) and shown in the AI
  Laboratory.

## Alternatives considered
- **ASP.NET Core middleware or action filters.** They see HTTP requests, not the stages inside one AI request (a tool
  call happens in the middle of generation), and they can't express "after the model, before the person sees it".
- **Logging only.** Rejected by the brief: the hooks change what happens (they block, redact, trim, fall back), and the
  trace records those decisions.
- **A third-party guardrails framework.** Most are Python services or call a cloud model. A small typed C# pipeline is
  testable with the existing scripted model and adds no dependency.

## Consequences
- Each blocked path has a test that fails closed (22 pipeline tests), and every request's decisions are visible.
- Small behaviour changes, deliberately: a client who can't invest yet is refused by the API, not only hidden by the UI;
  a question must be 2 to 1,000 characters on the server too.
- Prompt-injection detection is rule-based: a heuristic, not a guarantee. The other layers (the reference-only source
  block, tools that can't do harm, output checks) are there because no detector is complete.
