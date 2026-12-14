using Bytex.Indicators.Tests.Support;

namespace Bytex.Indicators.Tests;

// KAMA (Kaufman, 1995): efficiency ER = |x[t] - x[t-n]| / sum(|x[i] - x[i-1]|) over the last n changes,
// sc = (ER * (fast - slow) + slow)^2 with fast = 2 / (fastPeriod + 1) and slow = 2 / (slowPeriod + 1),
// KAMA[t] = KAMA[t-1] + sc * (x[t] - KAMA[t-1]). The engine seeds with the mean of the first n inputs; the first
// adaptive step is therefore the (n + 1)-th input, which is also the first one with a full window of n changes.
public class KaufmanAdaptiveMovingAverageTests
{
    [Fact]
    public void A_straight_path_smooths_with_the_fast_constant_squared()
    {
        // n = 2, fast period 2 (2/3), slow period 3 (1/2). Prices 10, 10, 14: seed = mean(10, 10) = 10.
        // ER = |14 - 10| / (0 + 4) = 1, so sc = (2/3)^2 = 4/9 and KAMA = 10 + 4/9 * (14 - 10) = 10 + 16/9.
        KaufmanAdaptiveMovingAverage kama = new(2, 2, 3);

        kama.UpdateRaw(10m);
        kama.UpdateRaw(10m);
        Assert.Equal(10m, kama.Value);
        Assert.False(kama.IsInitialized);

        kama.UpdateRaw(14m);

        Check.Close(10m + 16m / 9m, kama.Value);
        Check.Close(1m, kama.Efficiency);
        Assert.True(kama.IsInitialized);
    }

    [Fact]
    public void A_path_that_goes_nowhere_smooths_with_the_slow_constant_squared()
    {
        // Prices 10, 12, 10: seed = 11. ER = |10 - 10| / (2 + 2) = 0, so sc = (1/2)^2 = 1/4 and
        // KAMA = 11 + 1/4 * (10 - 11) = 10.75.
        KaufmanAdaptiveMovingAverage kama = new(2, 2, 3);

        kama.UpdateRaw(10m);
        kama.UpdateRaw(12m);
        Assert.Equal(11m, kama.Value);
        kama.UpdateRaw(10m);

        Assert.Equal(10.75m, kama.Value);
        Assert.Equal(0m, kama.Efficiency);
    }

    [Fact]
    public void Values_match_a_hand_computed_table()
    {
        // n = 2, fast 2 (2/3), slow 3 (1/2): sc = (ER / 6 + 1/2)^2.
        // x    window       net  path  ER    sc       KAMA
        // 10   -                                      10
        // 12   -                                      11      (seed, mean of 10 and 12)
        // 10   10 12 10     0    4     0     1/4      11 + (10 - 11) / 4 = 10.75
        // 13   12 10 13     1    5     1/5   64/225   10.75 + 64/225 * 2.25 = 10.75 + 0.64 = 11.39
        // 13   10 13 13     3    3     1     4/9      11.39 + 4/9 * 1.61
        KaufmanAdaptiveMovingAverage kama = new(2, 2, 3);
        decimal[] inputs = [10m, 12m, 10m, 13m, 13m];
        decimal[] want = [10m, 11m, 10.75m, 11.39m, 11.39m + 4m / 9m * 1.61m];

        for (int i = 0; i < inputs.Length; i++)
        {
            kama.UpdateRaw(inputs[i]);
            Check.Close(want[i], kama.Value, because: $"index {i}");
        }
    }

    [Theory]
    [InlineData(2, 2, 3)]
    [InlineData(10, 2, 30)]
    [InlineData(5, 3, 8)]
    [InlineData(7, 4, 4)]
    public void Values_match_the_naive_reference_on_a_long_series(int lookback, int fast, int slow)
    {
        decimal[] closes = Series.Closes;
        decimal?[] want = Reference.Kama(closes, lookback, fast, slow);
        KaufmanAdaptiveMovingAverage kama = new(lookback, fast, slow);

        for (int i = 0; i < closes.Length; i++)
        {
            kama.UpdateRaw(closes[i]);
            if (want[i] is { } expected)
            {
                Check.Close(expected, kama.Value, because: $"index {i}");
            }
        }
    }

    [Fact]
    public void While_seeding_the_value_is_the_mean_of_the_inputs_so_far()
    {
        KaufmanAdaptiveMovingAverage kama = new(4);

        kama.UpdateRaw(8m);
        Assert.Equal(8m, kama.Value);
        kama.UpdateRaw(10m);
        Assert.Equal(9m, kama.Value);
        kama.UpdateRaw(15m);
        Assert.Equal(11m, kama.Value);
        kama.UpdateRaw(7m);
        Assert.Equal(10m, kama.Value);
        Assert.False(kama.IsInitialized);
    }

    [Fact]
    public void It_becomes_initialized_on_the_input_after_the_seed_window()
    {
        KaufmanAdaptiveMovingAverage kama = new(4);

        for (int i = 1; i <= 4; i++)
        {
            kama.UpdateRaw(i);
            Assert.True(kama.HasInputs);
            Assert.False(kama.IsInitialized, $"after {i} inputs");
        }

        kama.UpdateRaw(5m);
        Assert.True(kama.IsInitialized);
    }

    [Fact]
    public void A_price_path_that_never_moves_has_efficiency_zero_and_stays_put()
    {
        KaufmanAdaptiveMovingAverage kama = new(3);

        for (int i = 0; i < 10; i++)
        {
            kama.UpdateRaw(42m);
        }

        Assert.Equal(42m, kama.Value);
        Assert.Equal(0m, kama.Efficiency);
        Assert.True(kama.IsInitialized);
    }

    [Fact]
    public void It_follows_a_steady_trend_with_the_fast_constant()
    {
        // On a unit ramp every window is a straight line (ER = 1), so each step closes 4/9 of the gap
        // (fast period 2, slow period 3, as above). The gap g to the price obeys g' = (1 - 4/9) * (g + 1), whose
        // fixed point is 5/4.
        KaufmanAdaptiveMovingAverage kama = new(2, 2, 3);
        for (int i = 1; i <= 200; i++)
        {
            kama.UpdateRaw(i);
        }

        Check.Close(1.25m, 200m - kama.Value, 0.000000001m);
    }

    [Theory]
    [InlineData(0, 2, 30)]
    [InlineData(-1, 2, 30)]
    public void A_lookback_below_one_is_rejected(int lookback, int fast, int slow)
    {
        Assert.Equal("lookback", Assert.Throws<ArgumentOutOfRangeException>(() => new KaufmanAdaptiveMovingAverage(lookback, fast, slow)).ParamName);
    }

    [Fact]
    public void Each_period_is_refused_under_its_own_name()
    {
        Assert.Equal("fastPeriod", Assert.Throws<ArgumentOutOfRangeException>(() => new KaufmanAdaptiveMovingAverage(10, 0, 30)).ParamName);
        Assert.Equal("slowPeriod", Assert.Throws<ArgumentOutOfRangeException>(() => new KaufmanAdaptiveMovingAverage(10, 5, 4)).ParamName);
    }

    [Fact]
    public void Its_name_carries_the_parameters()
    {
        Assert.Equal("KAMA(10,2,30)", new KaufmanAdaptiveMovingAverage().Name);
        Assert.Equal("KAMA(5,3,8)", new KaufmanAdaptiveMovingAverage(5, 3, 8).Name);
    }

    [Fact]
    public void It_reads_the_close_of_a_bar()
    {
        KaufmanAdaptiveMovingAverage fromBars = new(2, 2, 3);
        KaufmanAdaptiveMovingAverage fromValues = new(2, 2, 3);

        foreach (decimal close in new[] { 10m, 12m, 10m, 13m })
        {
            fromBars.Update(Make.Bar(close + 1m, close - 1m, close));
            fromValues.UpdateRaw(close);
        }

        Assert.Equal(fromValues.Value, fromBars.Value);
    }

    [Fact]
    public void Reset_forgets_the_seed_and_the_window()
    {
        KaufmanAdaptiveMovingAverage kama = new(2, 2, 3);
        kama.UpdateRaw(900m);
        kama.UpdateRaw(100m);
        kama.UpdateRaw(500m);

        kama.Reset();

        Assert.False(kama.HasInputs);
        Assert.False(kama.IsInitialized);
        Assert.Equal(0m, kama.Value);
        Assert.Equal(0m, kama.Efficiency);

        // A run after Reset is the run of a new instance: the issue's second example.
        kama.UpdateRaw(10m);
        kama.UpdateRaw(12m);
        kama.UpdateRaw(10m);
        Assert.Equal(10.75m, kama.Value);
    }
}
