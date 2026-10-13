---
title: Gains, returns and tax
category: returns
version: 1
---

# Gains, returns and tax

## Invested amount and current value

The invested amount is what you paid for the units you still hold. The current value is those units multiplied by
today's NAV. The difference is your unrealised gain (or loss): it exists only on paper until you redeem.

When you redeem part of a holding, the simulator uses average cost: the units sold take their share of what the holding
cost, so the invested amount falls by that cost, not by the amount you received.

## Realised and unrealised gains

An unrealised gain is the rise in value of units you still hold. A realised gain is booked when you redeem: the amount
received minus the average cost of the units sold. The simulator shows both. Only realised gains are taxed, when you
redeem.

## Absolute return and XIRR

Absolute return is the gain divided by the amount invested. It ignores time, so it can't compare a holding bought last
month with one bought three years ago.

XIRR (extended internal rate of return) is the yearly rate that makes the value of all your dated cash flows add up:
each purchase as money out, each redemption and today's value as money in. It is the right measure when money went in
at different times, as with a SIP. The simulator works it out by bisection from your actual transaction dates.

## Capital gains tax as the simulator models it

As this simulator models FY 2026-27: for equity-oriented funds, gains on units held for more than 12 months are
long-term and taxed at 12.5% on gains above ₹1.25 lakh a year; gains on units held for 12 months or less are short-term
and taxed at 20%. Gains on debt funds bought on or after 1 April 2023 are taxed at the investor's income-tax slab rate,
however long they are held. This is illustrative, not tax advice.

## ELSS tax-saving funds

An Equity Linked Savings Scheme (ELSS) is an equity fund with a lock-in of three years from each investment, so every SIP
instalment has its own three-year lock-in. Under the old income-tax regime, up to ₹1.5 lakh a year invested in ELSS can
be claimed under Section 80C. The new tax regime does not offer this deduction. Check the current rules before relying
on this.
