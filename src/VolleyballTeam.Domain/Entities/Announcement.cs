namespace VolleyballTeam.Domain.Entities;

public class Announcement : TenantModel
{
    public int TeamSeasonId { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    public bool IncludeSchedule { get; set; } = true;

    // One email goes to every recipient in BCC, so the unsubscribe link identifies the announcement, not the person.
    public string UnsubscribeToken { get; set; } = Guid.NewGuid().ToString("N");

    public DateTime? EmailedAt { get; set; }
    public int RecipientCount { get; set; }

    public TeamSeason? TeamSeason { get; set; }
}
