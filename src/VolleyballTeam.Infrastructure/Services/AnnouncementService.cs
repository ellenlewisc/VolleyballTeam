using Microsoft.EntityFrameworkCore;
using VolleyballTeam.Domain.Entities;
using VolleyballTeam.Infrastructure.Data;

namespace VolleyballTeam.Infrastructure.Services;

public record AnnouncementRow(
    int Id, string Title, string Body, bool IncludeSchedule, DateTime PostedAtUtc, string? AuthorName, DateTime? EmailedAt, int RecipientCount, string UnsubscribeToken);

public record AnnouncementAudience(IReadOnlyList<string> Emails, int GuardianCount, int StaffCount, int UnsubscribedCount);

public class AnnouncementService(AppDbContext db, TimeProvider clock)
{
    public Task<List<AnnouncementRow>> GetAnnouncementsAsync(int teamSeasonId, CancellationToken cancellationToken = default) =>
        Rows(db.Announcements.Where(a => a.TeamSeasonId == teamSeasonId))
            .ToListAsync(cancellationToken);

    public Task<AnnouncementRow?> GetAnnouncementAsync(int teamSeasonId, int announcementId, CancellationToken cancellationToken = default) =>
        Rows(db.Announcements.Where(a => a.Id == announcementId && a.TeamSeasonId == teamSeasonId))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<int> CreateAsync(int teamSeasonId, string title, string body, bool includeSchedule, CancellationToken cancellationToken = default)
    {
        await db.EnsureTeamSeasonEditableAsync(teamSeasonId, cancellationToken);

        var announcement = new Announcement
        {
            TeamSeasonId = teamSeasonId,
            Title = title.Trim(),
            Body = body.Trim(),
            IncludeSchedule = includeSchedule,
        };

        db.Announcements.Add(announcement);
        await db.SaveChangesAsync(cancellationToken);
        return announcement.Id;
    }

    public async Task MarkEmailedAsync(int teamSeasonId, int announcementId, int recipientCount, CancellationToken cancellationToken = default)
    {
        var announcement = await LoadAsync(teamSeasonId, announcementId, cancellationToken);
        announcement.EmailedAt = clock.GetUtcNow().UtcDateTime;
        announcement.RecipientCount = recipientCount;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int teamSeasonId, int announcementId, CancellationToken cancellationToken = default)
    {
        await db.EnsureTeamSeasonEditableAsync(teamSeasonId, cancellationToken);

        db.Announcements.Remove(await LoadAsync(teamSeasonId, announcementId, cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AnnouncementAudience> GetAudienceAsync(int teamSeasonId, CancellationToken cancellationToken = default)
    {
        var guardianEmails = await db.Guardians
            .Where(g => g.Player!.RosterEntries.Any(r => r.TeamSeasonId == teamSeasonId && r.LeftOn == null))
            .Select(g => g.Email)
            .ToListAsync(cancellationToken);

        // Opting out is per address across the club, so a guardian added again later stays opted out.
        var optedOut = (await db.Guardians
                .Where(g => g.UnsubscribedAt != null)
                .Select(g => g.Email)
                .ToListAsync(cancellationToken))
            .Select(PlayerService.NormalizeEmail)
            .ToHashSet();

        var staffEmails = await db.TeamSeasonStaff
            .Where(s => s.TeamSeasonId == teamSeasonId
                && s.User!.DeactivatedAt == null
                && s.User.Email != null
                && db.ClubMemberships.Any(m => m.UserId == s.UserId && m.DeactivatedAt == null))
            .Select(s => s.User!.Email!)
            .ToListAsync(cancellationToken);

        var guardians = guardianEmails.Select(PlayerService.NormalizeEmail).Distinct().ToList();
        var subscribedGuardians = guardians.Where(e => !optedOut.Contains(e)).ToList();
        var staff = staffEmails.Select(PlayerService.NormalizeEmail).Distinct().ToList();
        var everyone = subscribedGuardians.Union(staff).Order(StringComparer.Ordinal).ToList();

        return new AnnouncementAudience(everyone, subscribedGuardians.Count, staff.Count, guardians.Count - subscribedGuardians.Count);
    }

    public Task<string?> FindUnsubscribeTeamNameAsync(string token, CancellationToken cancellationToken = default) =>
        db.Announcements
            .Where(a => a.UnsubscribeToken == token)
            .Select(a => a.TeamSeason!.DisplayName)
            .SingleOrDefaultAsync(cancellationToken);

    // Only addresses of guardians on the announcement's team can be opted out through its link.
    public async Task<bool> UnsubscribeAsync(string token, string email, CancellationToken cancellationToken = default)
    {
        var teamSeasonId = await db.Announcements
            .Where(a => a.UnsubscribeToken == token)
            .Select(a => (int?)a.TeamSeasonId)
            .SingleOrDefaultAsync(cancellationToken);

        if (teamSeasonId is null)
        {
            return false;
        }

        var normalized = PlayerService.NormalizeEmail(email);
        var onTeam = await db.Guardians.AnyAsync(
            g => g.Email == normalized && g.Player!.RosterEntries.Any(r => r.TeamSeasonId == teamSeasonId),
            cancellationToken);

        if (!onTeam)
        {
            return false;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await db.Guardians.Where(g => g.Email == normalized && g.UnsubscribedAt == null).ToListAsync(cancellationToken);
        foreach (var guardian in rows)
        {
            guardian.UnsubscribedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<AnnouncementRow> Rows(IQueryable<Announcement> query) =>
        query
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AnnouncementRow(
                a.Id,
                a.Title,
                a.Body,
                a.IncludeSchedule,
                a.CreatedAt,
                db.Users.Where(u => u.Id == a.CreatedById).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault(),
                a.EmailedAt,
                a.RecipientCount,
                a.UnsubscribeToken));

    private async Task<Announcement> LoadAsync(int teamSeasonId, int announcementId, CancellationToken cancellationToken) =>
        await db.Announcements.SingleOrDefaultAsync(a => a.Id == announcementId && a.TeamSeasonId == teamSeasonId, cancellationToken)
            ?? throw new BusinessRuleException("That announcement wasn't found.");
}
