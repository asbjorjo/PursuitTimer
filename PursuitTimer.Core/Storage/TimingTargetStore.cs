namespace PursuitTimer.Storage;

public class TimingTargetStore
{
    internal const string KeyTarget = "TimingTarget";
    internal const string KeyToleranceOver = "TimingToleranceOver";
    internal const string KeyToleranceUnder = "TimingToleranceUnder";

    private readonly IKeyValueStore _store;

    public TimingTargetStore(IKeyValueStore store)
    {
        _store = store;
    }

    public TimingTarget GetTimingTarget()
    {
        double target = _store.Get<double>(KeyTarget, default);
        double over = _store.Get<double>(KeyToleranceOver, default);
        double under = _store.Get<double>(KeyToleranceUnder, default);

        return new TimingTarget
        {
            Target = TimeSpan.FromSeconds(target),
            ToleranceOver = TimeSpan.FromSeconds(over),
            ToleranceUnder = TimeSpan.FromSeconds(under)
        };
    }

    public void SaveTimingTarget(TimingTarget value)
    {
        _store.Set(KeyTarget, value.Target.TotalSeconds);
        _store.Set(KeyToleranceOver, value.ToleranceOver.TotalSeconds);
        _store.Set(KeyToleranceUnder, value.ToleranceUnder.TotalSeconds);
    }
}
