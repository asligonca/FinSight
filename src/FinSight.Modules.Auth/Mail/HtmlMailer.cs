using System.Text;
using FinSight.SharedKernel.Configuration;
using Microsoft.AspNetCore.Components;
using MimeKit;

namespace FinSight.Modules.Auth.Mail;

// Razor şablonundan HTML mail üretip gönderen ortak parça (doğrulama maili, değişiklik uyarısı...)
internal sealed class HtmlMailer(IMailSender mailSender, IMailTemplateRenderer renderer, MailOptions options)
{
    public async Task SendAsync<TTemplate>(string to, string subject, IDictionary<string, object?> variables, CancellationToken cancellationToken = default)
        where TTemplate : IComponent
    {
        var html = await renderer.RenderAsync<TTemplate>(variables);

        MimeMessage message;
        try
        {
            message = new MimeMessage();
            message.From.Add(Sender());
            message.To.Add(MailboxAddress.Parse(to));
            message.Subject = subject;
            // TextPart UTF-8 ile kodlanır; başlıklar (konu, görünen ad) RFC 2047 ile UTF-8 gider
            message.Body = new TextPart("html") { Text = html };
        }
        catch (FormatException e)
        {
            // Java: MessagingException -> IllegalStateException. Bozuk adres burada yakalanır, hiçbir şey gönderilmez
            throw new InvalidOperationException("Mail oluşturulamadı", e);
        }

        await mailSender.SendAsync(message, cancellationToken);
    }

    // Alıcının gelen kutusunda "FinSight <no-reply@alanadiniz.com>" görünür. Görünen ad boşsa sadece adres.
    // MailboxAddress.Parse bozuk adresi burada yakalar (ParseException)
    private MailboxAddress Sender()
    {
        var address = MailboxAddress.Parse(options.From);
        return string.IsNullOrWhiteSpace(options.FromName)
            ? address
            : new MailboxAddress(Encoding.UTF8, options.FromName, address.Address);
    }
}
