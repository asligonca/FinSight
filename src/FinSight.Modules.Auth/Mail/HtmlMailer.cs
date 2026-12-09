using System.Text;
using FinSight.SharedKernel.Configuration;
using Microsoft.AspNetCore.Components;
using MimeKit;

namespace FinSight.Modules.Auth.Mail;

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
            message.Body = new TextPart("html") { Text = html };
        }
        catch (FormatException e)
        {
            throw new InvalidOperationException("Mail oluşturulamadı", e);
        }

        await mailSender.SendAsync(message, cancellationToken);
    }

    private MailboxAddress Sender()
    {
        var address = MailboxAddress.Parse(options.From);
        return string.IsNullOrWhiteSpace(options.FromName)
            ? address
            : new MailboxAddress(Encoding.UTF8, options.FromName, address.Address);
    }
}
