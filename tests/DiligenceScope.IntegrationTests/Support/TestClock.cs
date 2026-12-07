namespace DiligenceScope.IntegrationTests.Support;

/// <summary>A clock the tests move forward, to check expiry rules without waiting (decision H14 C).</summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}
