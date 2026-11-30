using Microsoft.EntityFrameworkCore;
using VolleyballTeam.Domain.Entities;
using VolleyballTeam.Domain.Enums;
using VolleyballTeam.Infrastructure.Data;
using VolleyballTeam.Infrastructure.Services;
using VolleyballTeam.Tests.Infrastructure;

namespace VolleyballTeam.Tests.Announcements;

[Collection(SharedDatabaseDefinition.Name)]
public class AnnouncementTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task Audience_is_current_guardians_and_active_staff_without_duplicates_or_opt_outs()
    {
        var teamSeasonId = await NewTeamSeasonAsync(SeasonStatus.Active);
        var tag = Guid.NewGuid().ToString("N")[..8];
        await using var db = fixture.CreateContextFor(fixture.Alpha.Club);
        var roster = new RosterService(db, TimeProvider.System);
        var players = new PlayerService(db);

        var first = await PlayerOnRosterAsync(roster, teamSeasonId, "Maya");
        var second = await PlayerOnRosterAsync(roster, teamSeasonId, "Ava");
        var leaver = await PlayerOnRosterAsync(roster, teamSeasonId, "Zoe");
        await players.AddGuardianAsync(first, Guardian($"shared-{tag}@example.test"));
        await players.AddGuardianAsync(second, Guardian($"Shared-{tag}@Example.test"));
        await players.AddGuardianAsync(first, Guardian($"parent-{tag}@example.test"));
        await players.AddGuardianAsync(second, Guardian($"optout-{tag}@example.test"));
        await players.AddGuardianAsync(leaver, Guardian($"left-{tag}@example.test"));
        await roster.LeaveAsync(teamSeasonId, await EntryIdAsync(db, teamSeasonId, leaver));
        await db.Guardians.Where(g => g.Email == $"optout-{tag}@example.test")
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.UnsubscribedAt, DateTime.UtcNow));

        await fixture.AddMemberAsync(fixture.Alpha.Club, teamSeasonId);
        var deactivated = await fixture.AddMemberAsync(fixture.Alpha.Club, teamSeasonId);
        await db.ClubMemberships.Where(m => m.UserId == deactivated)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.DeactivatedAt, DateTime.UtcNow));

        var audience = await new AnnouncementService(db, TimeProvider.System).GetAudienceAsync(teamSeasonId);

        Assert.Equal(2, audience.GuardianCount);
        Assert.Equal(1, audience.StaffCount);
        Assert.Equal(1, audience.UnsubscribedCount);
        Assert.Equal(3, audience.Emails.Count);
        Assert.Contains($"shared-{tag}@example.test", audience.Emails);
        Assert.DoesNotContain(audience.Emails, e => e.StartsWith("left-", StringComparison.Ordinal) || e.StartsWith("optout-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unsubscribing_through_an_announcement_opts_the_address_out_club_wide()
    {
        var teamSeasonId = await NewTeamSeasonAsync(SeasonStatus.Active);
        var otherTeamSeasonId = await NewTeamSeasonAsync(SeasonStatus.Active);
        var email = $"parent-{Guid.NewGuid():N}@example.test";
        await using var db = fixture.CreateContextFor(fixture.Alpha.Club);
        var roster = new RosterService(db, TimeProvider.System);
        var players = new PlayerService(db);
        await players.AddGuardianAsync(await PlayerOnRosterAsync(roster, teamSeasonId, "Maya"), Guardian(email));
        await players.AddGuardianAsync(await PlayerOnRosterAsync(roster, otherTeamSeasonId, "Sam"), Guardian(email));
        var announcements = new AnnouncementService(db, TimeProvider.System);
        var announcementId = await announcements.CreateAsync(teamSeasonId, "Practice moved", "Now at 7.", includeSchedule: false);
        var token = (await announcements.GetAnnouncementAsync(teamSeasonId, announcementId))!.UnsubscribeToken;

        Assert.False(await announcements.UnsubscribeAsync(token, $"stranger-{Guid.NewGuid():N}@example.test"));
        Assert.False(await announcements.UnsubscribeAsync("not-a-token", email));
        Assert.True(await announcements.UnsubscribeAsync(token, email.ToUpperInvariant()));

        Assert.All(await db.Guardians.Where(g => g.Email == email).ToListAsync(), g => Assert.NotNull(g.UnsubscribedAt));
        Assert.Equal(0, (await announcements.GetAudienceAsync(otherTeamSeasonId)).GuardianCount);
    }

    [Fact]
    public async Task Archived_teams_cannot_post_announcements()
    {
        var teamSeasonId = await NewTeamSeasonAsync(SeasonStatus.Archived);
        await using var db = fixture.CreateContextFor(fixture.Alpha.Club);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            new AnnouncementService(db, TimeProvider.System).CreateAsync(teamSeasonId, "Late", "Too late.", includeSchedule: false));
    }

    private static GuardianInput Guardian(string email) => new("Pat", "Parent", email, "Parent");

    private static async Task<int> PlayerOnRosterAsync(RosterService roster, int teamSeasonId, string firstName)
    {
        var entryId = await roster.AddNewPlayerAsync(teamSeasonId, firstName, $"P{Guid.NewGuid():N}"[..20], null, new RosterPlacement(null, null, null));
        return (await roster.GetEntryAsync(teamSeasonId, entryId))!.PlayerId;
    }

    private static Task<int> EntryIdAsync(AppDbContext db, int teamSeasonId, int playerId) =>
        db.RosterEntries.Where(r => r.TeamSeasonId == teamSeasonId && r.PlayerId == playerId).Select(r => r.Id).SingleAsync();

    private async Task<int> NewTeamSeasonAsync(SeasonStatus status)
    {
        await using var db = fixture.CreateContextFor(fixture.Alpha.Club);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var teamSeason = new TeamSeason
        {
            Team = new Team { Name = $"News {suffix}" },
            Season = new Season { Name = $"N{suffix}", Status = status },
            DisplayName = $"News {suffix}",
        };
        db.TeamSeasons.Add(teamSeason);
        await db.SaveChangesAsync();
        return teamSeason.Id;
    }
}
