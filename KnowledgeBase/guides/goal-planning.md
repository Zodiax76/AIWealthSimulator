---
title: Goal planning and projections
category: planning
version: 1
---

# Goal planning and projections

## Goals in today's rupees

Goals are planned in today's rupees and grown to the target year with inflation: cost today × (1 + inflation) ^ years.
At 6% a year, costs roughly double in 12 years. Education costs in India have tended to rise faster than general
inflation, which is why education goals often use 8% or more.

## How goal projections work (Monte Carlo)

The simulator runs 2,000 possible market paths month by month, using log-normal returns with the portfolio's expected
return and volatility and adding your SIPs. The chance of reaching a goal is the share of paths that end at or above the
target, inflated to the goal year. The same inputs always give the same result. The return assumptions are illustrative
long-run figures, not a forecast.

## Reading the result

The projection gives the chance of success and a range: the 10th percentile (a poor outcome), the median, and the 90th
percentile (a good outcome). A chance of 80% or more is shown as on track. The simulator also works out the monthly SIP
that would give an 80% chance, rounded up to ₹100.

## Earmarking

A goal can be given a share of the current portfolio, called its earmark. Only that share counts as money already set
aside for the goal; the rest of the portfolio is not double-counted for another goal.

## What-if questions

The planner can test three changes: adding to the monthly SIP, taking a few percentage points off the expected return
(a pessimistic case), or using the model mix for the risk profile instead of the current holdings. Each is a new run of
the same simulation, so the effect of one change can be seen on its own.

## The SIP calculator

The SIP calculator is simpler: it compounds a fixed monthly SIP at one fixed yearly return, with an optional yearly
step-up and lump sum, and shows the total invested and the final value. It has no randomness, so it shows a single
outcome rather than a range. Given a target amount, it works out the SIP needed at the same return.
