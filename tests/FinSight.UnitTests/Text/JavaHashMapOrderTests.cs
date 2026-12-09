using FinSight.SharedKernel.Text;

namespace FinSight.UnitTests.Text;

public class JavaHashMapOrderTests
{
    [Theory]
    [InlineData("hello", 99162322)]
    [InlineData("", 0)]
    [InlineData("firstName", 132835675)]
    public void StringHashCode_matchesJava(string text, int expected)
        => JavaHashMapOrder.StringHashCode(text).Should().Be(expected);

    [Fact]
    public void Order_registerFields_matchesMeasuredJavaErrorsOrder()
    {
        JavaHashMapOrder.Order(["firstName", "email", "password"]).Should().Equal("firstName", "password", "email");
        JavaHashMapOrder.Order(["firstName", "lastName", "email", "password"]).Should().Equal("firstName", "lastName", "password", "email");
    }

    [Fact]
    public void Order_loginAndReauthFields_matchMeasuredJavaOrder()
    {
        JavaHashMapOrder.Order(["email", "password"]).Should().Equal("password", "email");
        JavaHashMapOrder.Order(["newPassword", "reauthenticationProvided"]).Should().Equal("reauthenticationProvided", "newPassword");
        JavaHashMapOrder.Order(["newEmail", "reauthenticationProvided"]).Should().Equal("reauthenticationProvided", "newEmail");
    }

    [Fact]
    public void Order_httpMethods_matchMeasuredJavaOrder()
    {
        JavaHashMapOrder.Order(["PATCH", "GET"]).Should().Equal("GET", "PATCH");
        JavaHashMapOrder.Order(["GET", "POST"]).Should().Equal("POST", "GET");
    }

    [Fact]
    public void Order_collisionsKeepInsertionOrder_andTableGrowsPastTwelveEntries()
    {
        var keys = Enumerable.Range(0, 13).Select(i => $"key{i}").ToList();

        var ordered = JavaHashMapOrder.Order(keys);

        ordered.Should().BeEquivalentTo(keys);
        ordered.Should().HaveCount(13);
        JavaHashMapOrder.Order(keys).Should().Equal(ordered);
    }
}
