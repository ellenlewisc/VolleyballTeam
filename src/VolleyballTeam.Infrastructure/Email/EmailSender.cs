using Azure;
using Azure.Communication.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VolleyballTeam.Infrastructure.Config;

namespace VolleyballTeam.Infrastructure.Email;

public record EmailMessage(string To, string Subject, string Html, string PlainText);

public record BulkEmailMessage(IReadOnlyList<string> Bcc, string Subject, string Html, string PlainText, string? ReplyTo);

public partial class EmailSender(IOptions<EmailOptions> options, Lazy<EmailClient> client, ILogger<EmailSender> logger)
{
    public const int MaxRecipientsPerMessage = 50;

    // ACS default sending limits are low, so a whole team gets one BCC message instead of one each.
    public async Task<bool> SendBccAsync(BulkEmailMessage message, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        if (!settings.IsConfigured)
        {
            LogBulkNotConfigured(logger, message.Bcc.Count, message.Subject);
            if (settings.LogBodyWhenNotConfigured)
            {
                var singleLineBody = message.PlainText.ReplaceLineEndings(" ");
                LogBody(logger, singleLineBody);
            }

            return false;
        }

        try
        {
            foreach (var batch in message.Bcc.Chunk(MaxRecipientsPerMessage))
            {
                var recipients = new EmailRecipients(bcc: batch.Select(address => new EmailAddress(address)));
                var content = new EmailContent(message.Subject) { Html = message.Html, PlainText = message.PlainText };
                var email = new Azure.Communication.Email.EmailMessage(settings.SenderAddress, recipients, content);
                if (message.ReplyTo is not null)
                {
                    email.ReplyTo.Add(new EmailAddress(message.ReplyTo));
                }

                await client.Value.SendAsync(WaitUntil.Started, email, cancellationToken);
            }

            return true;
        }
        catch (RequestFailedException ex)
        {
            LogBulkFailed(logger, ex, message.Bcc.Count, message.Subject);
            return false;
        }
    }

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        if (!settings.IsConfigured)
        {
            LogNotConfigured(logger, message.To, message.Subject);
            if (settings.LogBodyWhenNotConfigured)
            {
                var singleLineBody = message.PlainText.ReplaceLineEndings(" ");
                LogBody(logger, singleLineBody);
            }

            return false;
        }

        try
        {
            // Started, not Completed: delivery can take minutes and the request shouldn't wait for it.
            await client.Value.SendAsync(
                WaitUntil.Started, settings.SenderAddress, message.To, message.Subject, message.Html, message.PlainText, cancellationToken);
            return true;
        }
        catch (RequestFailedException ex)
        {
            LogFailed(logger, ex, message.To, message.Subject);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email is not configured; not sending \"{Subject}\" to {To}.")]
    private static partial void LogNotConfigured(ILogger logger, string to, string subject);

    [LoggerMessage(Level = LogLevel.Information, Message = "Unsent email body: {Body}")]
    private static partial void LogBody(ILogger logger, string body);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sending \"{Subject}\" to {To} failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception, string to, string subject);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email is not configured; not sending \"{Subject}\" to {Count} recipients.")]
    private static partial void LogBulkNotConfigured(ILogger logger, int count, string subject);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sending \"{Subject}\" to {Count} recipients failed.")]
    private static partial void LogBulkFailed(ILogger logger, Exception exception, int count, string subject);
}
