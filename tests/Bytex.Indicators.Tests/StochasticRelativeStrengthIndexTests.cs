using Bytex.Indicators.Tests.Support;

namespace Bytex.Indicators.Tests;

// Stochastic RSI: the stochastic oscillator applied to Wilder RSI readings, unsmoothed,
// StochRSI = 100 * (RSI - min(RSI over the range)) / (max(RSI over the range) - min(RSI over the range)).
// The range holds initialized RSI readings only, so with RSI period p and range r the first value is on input p + r.
// A flat RSI range reads 50, the middle, which is the engine's convention for Stochastics as well.
public class StochasticRelativeStrengthIndexTests
{
    private static readonly decimal[] WorkedCloses = [10m, 12m, 10m, 14m, 12m, 13m];

    [Fact]
    public void Values_match_a_hand_computed_table()
    {
        // RSI period 2, range 3. Wilder RSI from the changes +2, -2, +4, -2, +1:
        //   close 3 (10): avg gain (2 + 0) / 2 = 1,     avg loss (0 + 2) / 2 = 1      RSI = 100 - 100 / (1 + 1)    = 50
        //   close 4 (14): avg gain (1 * 1 + 4) / 2 = 2.5, avg loss (1 * 1 + 0) / 2 = 0.5  RSI = 100 - 100 / (1 + 5) = 250 / 3
        //   close 5 (12): avg gain (2.5 + 0) / 2 = 1.25, avg loss (0.5 + 2) / 2 = 1.25     RSI = 50
        //   close 6 (13): avg gain (1.25 + 1) / 2 = 1.125, avg loss (1.25 + 0) / 2 = 0.625 RSI = 100 - 100 / 2.8     = 450 / 7
        // Range 3 over the RSI readings: close 5 sees 50, 250/3, 50 -> (50 - 50) / (250/3 - 50) = 0;
        // close 6 sees 250/3, 50, 450/7 -> (450/7 - 50) / (250/3 - 50) = (100/7) / (100/3) = 3/7 -> 300 / 7.
        StochasticRelativeStrengthIndex stochRsi = new(2, 3);

        for (int i = 0; i < 4; i++)
        {
            stochRsi.UpdateRaw(WorkedCloses[i]);
            Assert.False(stochRsi.IsInitialized, $"after {i + 1} inputs");
            Assert.Equal(0m, stochRsi.Value);
        }

        stochRsi.UpdateRaw(WorkedCloses[4]);
        Assert.True(stochRsi.IsInitialized);
        Check.Close(0m, stochRsi.Value);

        stochRsi.UpdateRaw(WorkedCloses[5]);
        Check.Close(300m / 7m, stochRsi.Value);
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(5, 5)]
    [InlineData(14, 14)]
    [InlineData(6, 1)]
    [InlineData(3, 9)]
    public void Values_match_the_naive_reference_on_a_long_series(int rsiPeriod, int rangePeriod)
    {
        decimal[] closes = Series.Closes;
        decimal?[] want = Reference.StochasticRsi(closes, rsiPeriod, rangePeriod);
        StochasticRelativeStrengthIndex stochRsi = new(rsiPeriod, rangePeriod);
        int defined = 0;

        for (int i = 0; i < closes.Length; i++)
        {
            stochRsi.UpdateRaw(closes[i]);
            Assert.Equal(want[i].HasValue, stochRsi.IsInitialized);
            if (want[i] is { } expected)
            {
                defined++;
                Check.Close(expected, stochRsi.Value, because: $"index {i}");
            }
        }

        Assert.True(defined > 0, "the series is long enough for a first value");
    }

    [Fact]
    public void It_stays_between_zero_and_one_hundred()
    {
        StochasticRelativeStrengthIndex stochRsi = new(5, 5);

        foreach (decimal close in Series.Closes)
        {
            stochRsi.UpdateRaw(close);
            Assert.InRange(stochRsi.Value, 0m, 100m);
        }
    }

    [Fact]
    public void A_new_high_of_the_RSI_reads_100_and_a_new_low_reads_0()
    {
        StochasticRelativeStrengthIndex stochRsi = new(2, 3);
        foreach (decimal close in new[] { 10m, 12m, 10m, 14m, 12m, 9m, 8m, 7m, 20m })
        {
            stochRsi.UpdateRaw(close);
        }

        // A jump from 7 to 20 pushes the RSI above everything in its window.
        Check.Close(100m, stochRsi.Value);

        // Three falling closes in a row make each RSI reading lower than the one before, so the last is the lowest of the range.
        foreach (decimal close in new[] { 15m, 10m, 5m })
        {
            stochRsi.UpdateRaw(close);
        }

        Check.Close(0m, stochRsi.Value);
    }

    [Fact]
    public void A_flat_RSI_range_reads_the_midpoint()
    {
        // No losses at all keeps the RSI at 100, so its range is empty.
        StochasticRelativeStrengthIndex stochRsi = new(3, 4);
        for (int i = 1; i <= 10; i++)
        {
            stochRsi.UpdateRaw(i);
        }

        Assert.True(stochRsi.IsInitialized);
        Assert.Equal(50m, stochRsi.Value);

        // A price that does not move at all has no gains and no losses; the RSI convention gives 100 there too.
        StochasticRelativeStrengthIndex still = new(3, 4);
        for (int i = 0; i < 10; i++)
        {
            still.UpdateRaw(25m);
        }

        Assert.Equal(50m, still.Value);
    }

    [Fact]
    public void It_becomes_initialized_on_input_rsiPeriod_plus_rangePeriod()
    {
        StochasticRelativeStrengthIndex stochRsi = new(4, 3);

        for (int i = 1; i <= 6; i++)
        {
            stochRsi.UpdateRaw(10m + (i % 3));
            Assert.True(stochRsi.HasInputs);
            Assert.False(stochRsi.IsInitialized, $"after {i} inputs");
        }

        stochRsi.UpdateRaw(11m);
        Assert.True(stochRsi.IsInitialized);
    }

    [Fact]
    public void Each_period_is_refused_under_its_own_name()
    {
        Assert.Equal("rsiPeriod", Assert.Throws<ArgumentOutOfRangeException>(() => new StochasticRelativeStrengthIndex(0, 14)).ParamName);
        Assert.Equal("rangePeriod", Assert.Throws<ArgumentOutOfRangeException>(() => new StochasticRelativeStrengthIndex(14, 0)).ParamName);
        Assert.Equal("rangePeriod", Assert.Throws<ArgumentOutOfRangeException>(() => new StochasticRelativeStrengthIndex(14, -3)).ParamName);
    }

    [Fact]
    public void Its_name_carries_the_parameters()
    {
        Assert.Equal("STOCHRSI(14,14)", new StochasticRelativeStrengthIndex().Name);
        Assert.Equal("STOCHRSI(2,3)", new StochasticRelativeStrengthIndex(2, 3).Name);
    }

    [Fact]
    public void It_reads_the_close_of_a_bar()
    {
        StochasticRelativeStrengthIndex fromBars = new(2, 3);
        StochasticRelativeStrengthIndex fromValues = new(2, 3);

        foreach (decimal close in WorkedCloses)
        {
            fromBars.Update(Make.Bar(close + 1m, close - 1m, close));
            fromValues.UpdateRaw(close);
        }

        Assert.Equal(fromValues.Value, fromBars.Value);
        Assert.True(fromBars.IsInitialized);
    }

    [Fact]
    public void Reset_clears_the_inner_RSI_and_the_range()
    {
        StochasticRelativeStrengthIndex stochRsi = new(2, 3);
        foreach (decimal close in WorkedCloses)
        {
            stochRsi.UpdateRaw(close);
        }

        stochRsi.Reset();

        Assert.False(stochRsi.HasInputs);
        Assert.False(stochRsi.IsInitialized);
        Assert.Equal(0m, stochRsi.Value);

        // If the RSI or the window had kept state the replay would not reproduce the worked example.
        foreach (decimal close in WorkedCloses)
        {
            stochRsi.UpdateRaw(close);
        }

        Check.Close(300m / 7m, stochRsi.Value);
    }
}
