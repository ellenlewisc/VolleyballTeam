using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using VolleyballTeam.Tests.Infrastructure;

namespace VolleyballTeam.Tests.Web;

[Collection(SharedDatabaseDefinition.Name)]
public partial class AnnouncementEndpointTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task Head_coach_posts_an_announcement()
    {
        using var client = fixture.Web.CreateClientFor(fixture.Alpha.CoachUserId);
        var path = $"/alpha/teams/{fixture.Alpha.TeamSeasonId}/announcements";
        var title = $"Tournament {Guid.NewGuid():N}"[..24];

        var form = await (await client.GetAsync($"{path}/new")).Content.ReadAsStringAsync();
        var posted = await client.PostAsync($"{path}/new", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Title"] = title,
            ["Body"] = "Bring both jerseys.",
            ["IncludeSchedule"] = "true",
            ["__RequestVerificationToken"] = Token(form),
        }));
        var list = await (await client.GetAsync(path)).Content.ReadAsStringAsync();

        Assert.Contains("BCC", form, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);
        Assert.Contains(title, list, StringComparison.Ordinal);
        Assert.Contains("Not emailed", list, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Club_member_without_the_team_is_denied_announcements()
    {
        var outsider = await fixture.AddMemberAsync(fixture.Alpha.Club);
        using var client = fixture.Web.CreateClientFor(outsider);

        var page = await client.GetAsync($"/alpha/teams/{fixture.Alpha.TeamSeasonId}/announcements");

        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Contains("/account/access-denied", page.Headers.Location?.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unsubscribe_page_works_without_signing_in()
    {
        string token;
        await using (var db = fixture.CreateContextFor(fixture.Alpha.Club))
        {
            var announcement = new VolleyballTeam.Domain.Entities.Announcement
            {
                TeamSeasonId = fixture.Alpha.TeamSeasonId,
                Title = "Hello",
                Body = "Welcome.",
            };
            db.Announcements.Add(announcement);
            await db.SaveChangesAsync();
            token = await db.Announcements.Where(a => a.Id == announcement.Id).Select(a => a.UnsubscribeToken).SingleAsync();
        }

        using var client = fixture.Web.CreateClientFor(userId: null);
        var page = await (await client.GetAsync($"/alpha/unsubscribe/{token}")).Content.ReadAsStringAsync();
        var done = await client.PostAsync($"/alpha/unsubscribe/{token}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "nobody@example.test",
            ["__RequestVerificationToken"] = Token(page),
        }));
        var bogus = await (await client.GetAsync("/alpha/unsubscribe/not-a-token")).Content.ReadAsStringAsync();

        Assert.Contains(fixture.Alpha.TeamName, page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Contains("won't get any more", await done.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("isn't valid", bogus, StringComparison.Ordinal);
    }

    private static string Token(string html) => TokenPattern().Match(html).Groups[1].Value;

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();
}
