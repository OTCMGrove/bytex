# ADX trend pullback

A long-only strategy document (no C#) that buys the first stochastic turn-up out of a pullback, and only while
the market is trending up. It is an original combination of three ideas: a trend-strength filter (ADX), a trend
direction filter (+DI against -DI, and price above a slow EMA) and a pullback trigger (the %K line crossing back above
%D while %K is still low).

## The idea

1. **Is there a trend?** ADX(14) above `adxMin` (default 20) *and* +DI above -DI *and* the close above the
   `trendEma` EMA (default 100 bars). All three must hold. A sideways market has a low ADX and is skipped.
2. **Is it a pullback that is ending?** The stochastic %K(14) crosses above %D(3) on a bar close, and %K is still below
   `oversold` (default 40) on that bar. A cross-up high in the range is a continuation, not a pullback, and is ignored.
3. **Are we allowed in?** Nothing is open (`onlyWhenFlat`), and the cooldown is not running: after a losing position closes
   there is no new entry for `cooldownBars` bars (default 12).

## Market, timeframe, entry and exit

| | |
|---|---|
| Market | `bx-market:v2/SIM/BTCUSDT` (simulated venue, spot, cash account) |
| Candles | 1-minute `last` bars; the document is evaluated once per bar close |
| Entry | Market buy of `size` BTC (default 0.25) on the bar close that satisfies all conditions above |
| Stop | `stopAtr` x ATR(14) below the fill price (default 2) |
| Target | 2R, where R is the distance to the stop |
| Trail | Stop moves to breakeven once the position is 1R in profit |
| Time stop | The position is closed after `timeStop` bars (default 120) if neither stop nor target was hit |
| Position sizing | Fixed `size` in BTC, one position at a time. No leverage, no shorting |
| Risk per trade | At most about 2 x ATR x 0.25 BTC; commission is the venue's simulated taker fee (0.1%) |

Every number above is a parameter of `strategy.json` (`trendEma`, `adxMin`, `oversold`, `stopAtr`,
`timeStop`, `cooldownBars`, `size`), so a sweep can vary them.

## Reproduce the run

Engine: commit `a0e400c3438e29dd0839bca6b081491c097606b2` of BYTEX-TRADE/bytex (`main`), .NET SDK 10.0.

The data is generated, not stored. It is the engine's own seeded random walk (seed 7, start price 50000, 1-minute
bars from 2025-01-01T00:00Z), written by the examples project:

```sh
dotnet build
dotnet run --project examples/Bytex.Examples -- write-sample-catalog ./catalog 5000
```

The Parquet segment that this writes has SHA-256
`8d2e2f1320f93395402d33a58aa51d4eda611dfa825ec61121c12e805019f747` (the file name is random, the content is not).
Then validate the document and run the backtest from the repository root:

```sh
dotnet run --project src/Bytex.Cli -- documents validate --document examples/community/otcmgrove-adx-trend-pullback/strategy.json --catalog ./catalog
dotnet run --project src/Bytex.Cli -- backtest --config examples/community/otcmgrove-adx-trend-pullback/backtest.json --output ./reports
```

The Engine writes `reports/otcmgrove-adx-trend-pullback/result.json`; the one submitted here is that file. Running it twice
gives the same result apart from the wall-clock fields (`runStarted`, `runFinished`, `elapsedSeconds`).

## Figures to check in result.json

Starting balances are 1,000,000 USDT and 10 BTC. All money is in **USDT**.

| Figure | Value | Where in `result.json` |
|---|---:|---|
| Orders | 45 | `totalOrders` |
| Fills | 33 | `fills` (length) |
| Positions, all closed | 15 | `trades.totalPositions`, `trades.closedPositions` |
| Winners / losers | 4 / 11 | `trades.winners`, `trades.losers` |
| Ending balance | 999,608.8369075 | `currencies[0].endingBalance` |
| Total P&L | -391.1630925 (-0.039 %) | `currencies[0].totalPnl` |
| Commissions | 411.6405925 | `currencies[0].totalCommissions` |
| Maximum drawdown | 537.335355 (0.054 % of the start) | `currencies[0].maxDrawdown` |
| Profit factor | 0.372 | `currencies[0].profitFactor` |

## What this does and does not show

This is a **working, validated, reproducible example of the document format**, not a claim of an edge. The data is a
random walk with a small upward drift, so there is no real trend structure for the strategy to find: on these 5,000
bars it loses a little (as above), and on a longer 20,000-bar catalog of the same generator
(`write-sample-catalog ./catalog 20000`) the same document finishes about +99.93 USDT on 63 positions, 49 % winners,
2,223 USDT of fees, which is a break-even result within the noise. The parameters were set once, before any run, and
were not tuned to either result. To judge the idea itself, point `backtest.json` at a catalog of real bars (the
`catalog import-csv` command in [the CLI guide](../../../docs/getting-started/cli.md)) and sweep the parameters out of sample.

The simulation uses the engine's default fill model, which bounds a fill by the volume of the bar (10 %), so the first
entry fills over two bars. That is the engine's behaviour, not something this document asks for.

[Strategy document guide](../../../docs/concepts/documents.md) · [Community strategy rules](../README.md) · [Contribution rules](../../../CONTRIBUTING.md)
