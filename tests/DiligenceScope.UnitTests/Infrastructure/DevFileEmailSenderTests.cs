using DiligenceScope.Infrastructure.Email;

namespace DiligenceScope.UnitTests.Infrastructure;

// The development email log line shows only a masked recipient (decision H4).
public class DevFileEmailSenderTests
{
    [Theory]
    [InlineData("owner@example.test", "o***@example.test")]
    [InlineData("a@b.c", "a***@b.c")]
    [InlineData("no-at-sign", "***")]
    [InlineData("@example.test", "***")]
    [InlineData("", "***")]
    public void MasksTheLocalPart(string address, string expected) =>
        Assert.Equal(expected, DevFileEmailSender.MaskAddress(address));
}
