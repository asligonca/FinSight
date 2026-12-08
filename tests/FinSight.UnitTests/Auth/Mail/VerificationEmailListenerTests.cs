using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Mail;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FinSight.UnitTests.Auth.Mail;

public class VerificationEmailListenerTests
{
    private static readonly VerificationEmailRequested Event =
        new(1L, "ayse@example.com", "raw-token", VerificationPurpose.EMAIL_CHANGE);

    private readonly IVerificationEmailSender _sender = Substitute.For<IVerificationEmailSender>();
    private readonly CapturingLogger<VerificationEmailListener> _log = new();

    private VerificationEmailListener Listener() => new(_sender, _log);

    [Fact]
    public async Task Handle_validEvent_sendsMailToEmailWithRawTokenAndPurpose()
    {
        await Listener().HandleAsync(Event, CancellationToken.None);

        await _sender.Received(1).SendAsync("ayse@example.com", "raw-token", VerificationPurpose.EMAIL_CHANGE, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_senderFails_doesNotThrow()
    {
        _sender.SendAsync("ayse@example.com", "raw-token", VerificationPurpose.EMAIL_CHANGE, Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("Doğrulama maili oluşturulamadı"));

        var act = () => Listener().HandleAsync(Event, CancellationToken.None);

        await act.Should().NotThrowAsync();
        await _sender.Received(1).SendAsync("ayse@example.com", "raw-token", VerificationPurpose.EMAIL_CHANGE, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_senderFailsAsynchronously_doesNotThrow()
    {
        _sender.SendAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<VerificationPurpose>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new IOException("smtp down")));

        var act = () => Listener().HandleAsync(Event, CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_senderFails_logsOnlyUserIdAndException()
    {
        _sender.SendAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<VerificationPurpose>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("smtp down"));

        await Listener().HandleAsync(Event, CancellationToken.None);

        var entry = _log.Entries.Should().ContainSingle().Which;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().Be("Doğrulama maili gönderilemedi, userId=1");
        entry.Message.Should().NotContain("raw-token").And.NotContain("ayse@example.com");
        entry.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void ToString_event_doesNotExposeRawTokenOrEmail()
    {
        var text = Event.ToString();

        text.Should().Be("VerificationEmailRequested[userId=1, purpose=EMAIL_CHANGE]");
        text.Should().NotContain("raw-token").And.NotContain("ayse@example.com");
    }
}
