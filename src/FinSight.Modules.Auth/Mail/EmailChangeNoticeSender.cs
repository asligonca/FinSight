using System.Globalization;

namespace FinSight.Modules.Auth.Mail;

internal interface IEmailChangeNoticeSender
{
    Task SendAsync(string currentEmail, string newEmail, CancellationToken cancellationToken = default);
}

internal sealed class EmailChangeNoticeSender(HtmlMailer mailer) : IEmailChangeNoticeSender
{
    // Yeni adres tam gösterilmez (a***@example.com): uyarı mailini okuyan kişi tanısın ama adres ifşa olmasın
    public Task SendAsync(string currentEmail, string newEmail, CancellationToken cancellationToken = default) =>
        mailer.SendAsync<EmailChangeNotice>(
            currentEmail,
            "FinSight: E-posta adresin değiştirilmek isteniyor",
            new Dictionary<string, object?> { ["MaskedNewEmail"] = Mask(newEmail) },
            cancellationToken);

    internal static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0)
        {
            return "***";
        }

        // Java charAt(0) vekil çiftin (surrogate) yarısını keserdi; C#'ta ilk karakter bütün olarak alınır
        var firstLength = char.IsHighSurrogate(email[0]) && at > 1 ? 2 : 1;
        return string.Create(CultureInfo.InvariantCulture, $"{email[..firstLength]}***{email[at..]}");
    }
}
