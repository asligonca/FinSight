using System.Security.Claims;
using FinSight.Api.Security;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace FinSight.UnitTests.Users;

// ICurrentUser: Java `Long.valueOf(jwt.getSubject())`
public class CurrentUserTests
{
    private static HttpContextCurrentUser For(params Claim[] claims)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) });
        return new HttpContextCurrentUser(accessor);
    }

    [Theory]
    [InlineData("2", 2L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("+7", 7L)]       // Long.valueOf("+7") = 7
    public void UserId_isTheNumericSubClaim(string subject, long expected)
    {
        For(new Claim("sub", subject)).UserId.Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData(" 2")]
    [InlineData("2.5")]
    [InlineData("9223372036854775808")]
    public void UserId_nonNumericSubject_throwsInvalidOperation(string subject)
    {
        var user = For(new Claim("sub", subject));

        var act = () => user.UserId;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void UserId_withoutSubClaimOrHttpContext_throwsInvalidOperation()
    {
        var act = () => For(new Claim(ClaimTypes.NameIdentifier, "2")).UserId;
        act.Should().Throw<InvalidOperationException>();

        var accessor = Substitute.For<IHttpContextAccessor>();
        var noContext = () => new HttpContextCurrentUser(accessor).UserId;
        noContext.Should().Throw<InvalidOperationException>();
    }
}
