using FinSight.Modules.Auth.Events;
using FinSight.SharedKernel.Configuration;

namespace FinSight.Modules.Auth.Mail;

internal interface IVerificationEmailSender
{
    Task SendAsync(string email, string rawToken, VerificationPurpose purpose, CancellationToken cancellationToken = default);
}

internal sealed class VerificationEmailSender(HtmlMailer mailer, AppOptions app, EmailVerificationOptions verification) : IVerificationEmailSender
{
    // Ham token burada asla loglanmaz.
    public Task SendAsync(string email, string rawToken, VerificationPurpose purpose, CancellationToken cancellationToken = default)
    {
        var verifyUrl = app.BaseUrl + "/api/auth/verify-email?token=" + rawToken;
        // Java Duration.toHours(): tam saate kırpar
        var ttlHours = (long)verification.TokenTtl.TotalHours;
        var variables = new Dictionary<string, object?> { ["VerifyUrl"] = verifyUrl, ["TtlHours"] = ttlHours };

        return purpose == VerificationPurpose.EMAIL_CHANGE
            ? mailer.SendAsync<EmailChangeVerification>(email, "FinSight: Yeni e-posta adresini doğrula", variables, cancellationToken)
            : mailer.SendAsync<VerificationEmail>(email, "FinSight: E-posta adresini doğrula", variables, cancellationToken);
    }
}
