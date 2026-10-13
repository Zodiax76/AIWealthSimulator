---
title: Measuring risk: volatility, value at risk and stress tests
category: risk
version: 1
---

# Measuring risk: volatility, value at risk and stress tests

## Volatility

Volatility measures how much returns swing from year to year, as the standard deviation of annual returns. The simulator
estimates a portfolio's volatility from each asset class's volatility and the correlations between them, which is why a
mix of equity and debt is less volatile than equity alone.

Higher volatility does not mean a fund is bad. It means the range of outcomes over a year is wider, in both directions,
so the investor needs a longer horizon and the patience to sit through falls.

## Value at risk (VaR)

One-year 95% value at risk estimates a loss that should be exceeded in only about one year in twenty. The simulator
approximates it as portfolio value × (1.645 × volatility − expected return), assuming returns follow a normal
distribution.

It is not the worst case: real crashes can be bigger, because real returns have fatter tails than a normal
distribution. That is what stress tests explore.

## Stress tests

A stress test applies an instant shock to each asset class and shows the rupee impact on your holdings. The simulator's
scenarios are a 2008-style equity crash, a 2% rise in interest rates, the rupee falling 12%, and stagflation.

They are simplified: real crises unfold over months and hit individual funds differently. A stress test answers "how
much would I lose if this happened tomorrow", not "how likely is it".

## Interest rates and debt funds

When interest rates rise, the prices of existing bonds fall, because new bonds pay more. Funds holding long-dated bonds
fall more than funds holding short-dated ones. That is why the simulator's rate-rise scenario hits gilt and corporate
bond funds more than liquid funds.

## Concentration risk

A portfolio can look diversified by asset class yet still depend on one fund. The simulator's health check flags any
single holding above 35% of the portfolio, and its insights page lists the holdings that moved returns the most.
