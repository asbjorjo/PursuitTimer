using Microsoft.Extensions.Time.Testing;

namespace PursuitTimer.Tests;

public class SettingsStoreTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly MemoryStore _values = new();
    private readonly SettingsStore _store;

    public SettingsStoreTests()
    {
        _store = new SettingsStore(_values, new FakeTimeProvider(Now));
    }

    [Fact]
    public void NothingStored_GivesDefaults()
    {
        TimingSettings settings = _store.GetTimingSettings();

        Assert.False(settings.Monochrome);
        Assert.True(ColorHelper.SameColor(TimingSettings.Default.Above, settings.Above));
        Assert.True(ColorHelper.SameColor(TimingSettings.Default.Within, settings.Within));
        Assert.True(ColorHelper.SameColor(TimingSettings.Default.Below, settings.Below));
        Assert.Equal(0, _store.GetHistoryRetentionMonths());
    }

    [Fact]
    public void TimingSettings_RoundTrip()
    {
        TimingSettings saved = new(true, Color.FromRgb(1, 2, 3), Color.FromRgb(40, 50, 60), Color.FromRgb(200, 100, 0));

        _store.SaveTimingSettings(saved);
        TimingSettings loaded = _store.GetTimingSettings();

        Assert.True(loaded.Monochrome);
        Assert.True(ColorHelper.SameColor(saved.Above, loaded.Above));
        Assert.True(ColorHelper.SameColor(saved.Within, loaded.Within));
        Assert.True(ColorHelper.SameColor(saved.Below, loaded.Below));
    }

    [Fact]
    public void ColorsAreStoredAsHex()
    {
        _store.SaveTimingSettings(TimingSettings.Default with { Above = Color.FromRgb(0x12, 0x34, 0x56) });

        Assert.Equal("#123456", ((string)_values.Values[SettingsStore.KeyColorAbove]).ToUpperInvariant());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a color")]
    [InlineData("#12345")]
    public void InvalidStoredColor_FallsBackToDefault(string stored)
    {
        _values.Set(SettingsStore.KeyColorWithin, stored);

        Assert.True(ColorHelper.SameColor(TimingSettings.Default.Within, _store.GetTimingSettings().Within));
    }

    [Fact]
    public void Monochrome_RoundTrip()
    {
        _store.SaveMonochrome(true);

        Assert.True(_store.GetMonochrome());
        Assert.True(_store.GetTimingSettings().Monochrome);
    }

    [Fact]
    public void Forever_HasNoCutoff()
    {
        _store.SaveHistoryRetentionMonths(0);

        Assert.Null(_store.GetHistoryCutoff());
    }

    [Theory]
    [InlineData(1, 2026, 10, 29)]
    [InlineData(3, 2026, 8, 29)]
    [InlineData(6, 2026, 5, 29)]
    [InlineData(12, 2025, 11, 29)]
    public void Retention_GivesCutoffMonthsBack(int months, int year, int month, int day)
    {
        _store.SaveHistoryRetentionMonths(months);

        Assert.Equal(months, _store.GetHistoryRetentionMonths());
        Assert.Equal(new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Utc), _store.GetHistoryCutoff());
    }

    [Fact]
    public void Cutoff_IsUtc()
    {
        _store.SaveHistoryRetentionMonths(1);

        Assert.Equal(DateTimeKind.Utc, _store.GetHistoryCutoff()!.Value.Kind);
    }
}

public class TimingTargetStoreTests
{
    private readonly MemoryStore _values = new();
    private readonly TimingTargetStore _store;

    public TimingTargetStoreTests()
    {
        _store = new TimingTargetStore(_values);
    }

    [Fact]
    public void NothingStored_GivesNoTarget()
    {
        Assert.Equal(new TimingTarget(), _store.GetTimingTarget());
    }

    [Fact]
    public void Target_RoundTrip()
    {
        TimingTarget target = TestData.Target(12.34, 0.5, 0.25);

        _store.SaveTimingTarget(target);

        Assert.Equal(target, _store.GetTimingTarget());
        Assert.Equal(12.34, _values.Values[TimingTargetStore.KeyTarget]);
    }
}
