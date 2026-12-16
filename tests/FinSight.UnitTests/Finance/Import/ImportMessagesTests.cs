using AwesomeAssertions;
using FinSight.Modules.Finance.Controllers;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public sealed class ImportMessagesTests
{
    [Fact]
    public void Messages_matchManualTransactionMessages()
    {
        ImportMessages.AmountNotPositive.Should().Be(TransactionRequestParser.AmountNotPositive);
        ImportMessages.AmountTooManyDecimals.Should().Be(TransactionRequestParser.AmountTooManyDecimals);
        ImportMessages.AmountTooLarge.Should().Be(TransactionRequestParser.AmountTooLarge);
        ImportMessages.DateTooOld.Should().Be(TransactionRequestParser.DateTooOld);
        ImportMessages.DateTooFar.Should().Be(TransactionRequestParser.DateTooFar);
        ImportMessages.DescriptionTooLong.Should().Be(TransactionRequestParser.DescriptionTooLong);
    }
}
