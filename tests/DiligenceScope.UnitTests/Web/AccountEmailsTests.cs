using System.Text;
using DiligenceScope.Web.Auth;
using Microsoft.AspNetCore.WebUtilities;

namespace DiligenceScope.UnitTests.Web;

public class AccountEmailsTests
{
    [Fact]
    public void DecodesATokenFromAnEmailedLink()
    {
        const string token = "CfDJ8+token/with=padding";
        var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

        Assert.Equal(token, AccountEmails.DecodeToken(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64url!")]
    [InlineData("A")]
    public void ReturnsNullForAMissingOrBrokenCode(string? code) => Assert.Null(AccountEmails.DecodeToken(code));
}
