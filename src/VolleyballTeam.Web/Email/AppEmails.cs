using System.Globalization;
using System.Text;
using VolleyballTeam.Domain.Entities;
using VolleyballTeam.Domain.Enums;
using VolleyballTeam.Infrastructure.Email;
using VolleyballTeam.Infrastructure.Services;
using VolleyballTeam.Infrastructure.Tenancy;
using VolleyballTeam.Web.Tenancy;
using VolleyballTeam.Web.ViewModels;

namespace VolleyballTeam.Web.Email;

public record EmailBranding(string ClubName, string PrimaryColor)
{
    public static EmailBranding Default { get; } = new("Volleyball Team Manager", ClubTheme.DefaultPrimary);

    public string TextColor => ClubTheme.TextOn(PrimaryColor);

    // A light club color can't be read as link text on white, so links fall back to the default blue.
    public string LinkColor => TextColor == ClubTheme.LightText ? PrimaryColor : ClubTheme.DefaultPrimary;
}

public record InvitationEmailModel(EmailBranding Branding, string InviterName, string RoleDescription, string AcceptUrl, int ValidDays);

public record PasswordResetEmailModel(EmailBranding Branding, string FirstName, string ResetUrl);

public record AnnouncementEmailModel(
    EmailBranding Branding, string TeamName, string Title, string Body, string? AuthorName, IReadOnlyList<EventRow> Events, string TimeZoneLabel, string UnsubscribeUrl);

public class AppEmails(RazorViewRenderer renderer, EmailSender sender)
{
    public async Task<bool> SendInvitationAsync(
        Club club, string email, string inviterName, ClubRole clubRole, string? teamName, StaffRole? staffRole, string acceptUrl, CancellationToken cancellationToken)
    {
        var role = teamName is not null && staffRole is not null
            ? $"{StaffRoleNames.Describe(staffRole)} for {teamName}"
            : clubRole == ClubRole.Admin ? "a club admin" : "a club member";
        var model = new InvitationEmailModel(Brand(club), inviterName, role, acceptUrl, 7);

        var html = await renderer.RenderAsync("/Views/Emails/Invitation.cshtml", model);
        var text = $"{inviterName} invited you to join {club.Name} on Volleyball Team Manager as {role}.\n\n"
            + $"Accept the invitation (valid for 7 days):\n{acceptUrl}\n\nIf you weren't expecting this, you can ignore this email.";

        return await sender.SendAsync(new EmailMessage(email, $"You're invited to {club.Name}", html, text), cancellationToken);
    }

    public async Task<bool> SendPasswordResetAsync(Club? club, string email, string firstName, string resetUrl, CancellationToken cancellationToken)
    {
        var branding = club is null ? EmailBranding.Default : Brand(club);
        var html = await renderer.RenderAsync("/Views/Emails/PasswordReset.cshtml", new PasswordResetEmailModel(branding, firstName, resetUrl));
        var text = $"Hi {firstName},\n\nSomeone asked to reset your Volleyball Team Manager password. If it was you, choose a new one here:\n{resetUrl}\n\n"
            + "If it wasn't you, ignore this email; your password hasn't changed.";

        return await sender.SendAsync(new EmailMessage(email, "Reset your password", html, text), cancellationToken);
    }

    public async Task<bool> SendAnnouncementAsync(
        Club club, AnnouncementRow announcement, string teamName, IReadOnlyList<EventRow> events, IReadOnlyList<string> recipients,
        string? replyTo, string unsubscribeUrl, CancellationToken cancellationToken)
    {
        var timeZone = ClubTime.Label(club.TimeZoneId);
        var model = new AnnouncementEmailModel(
            Brand(club), teamName, announcement.Title, announcement.Body, announcement.AuthorName, events, timeZone, unsubscribeUrl);
        var html = await renderer.RenderAsync("/Views/Emails/Announcement.cshtml", model);

        var text = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"{teamName}: {announcement.Title}")
            .AppendLine()
            .AppendLine(announcement.Body);

        if (announcement.AuthorName is not null)
        {
            text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"- {announcement.AuthorName}");
        }

        if (events.Count > 0)
        {
            text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Coming up ({timeZone} time):");
            foreach (var item in events)
            {
                var place = item.Location is null ? "" : $", {item.Location}";
                var cancelled = item.IsCancelled ? " (CANCELLED)" : "";
                text.AppendLine(CultureInfo.InvariantCulture, $"* {EventNames.Heading(item)}{cancelled}: {EventNames.When(item)}{place}");
            }
        }

        text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Stop getting these emails: {unsubscribeUrl}");

        var message = new BulkEmailMessage(recipients, $"{teamName}: {announcement.Title}", html, text.ToString(), replyTo);
        return await sender.SendBccAsync(message, cancellationToken);
    }

    private static EmailBranding Brand(Club club) =>
        new(club.Name, ClubService.IsHexColor(club.PrimaryColor) ? club.PrimaryColor : ClubTheme.DefaultPrimary);
}
