using System.ComponentModel.DataAnnotations;
using VolleyballTeam.Infrastructure.Access;
using VolleyballTeam.Infrastructure.Services;

namespace VolleyballTeam.Web.ViewModels;

public record AnnouncementsPageViewModel(TeamSeasonDetails Team, TeamSeasonAccess Access, IReadOnlyList<AnnouncementRow> Announcements);

public class AnnouncementFormViewModel
{
    public TeamSeasonDetails? Team { get; set; }
    public AnnouncementAudience? Audience { get; set; }

    [Required, StringLength(150)]
    [Display(Name = "Subject", Prompt = "Saturday tournament details")]
    public string Title { get; set; } = "";

    [Required, StringLength(5000)]
    [DataType(DataType.MultilineText)]
    [Display(Name = "Message")]
    public string Body { get; set; } = "";

    [Display(Name = "Include the next 3 events from the schedule")]
    public bool IncludeSchedule { get; set; } = true;
}

public class UnsubscribeViewModel
{
    public string? TeamName { get; set; }
    public bool Done { get; set; }

    [Required, EmailAddress, StringLength(256)]
    [Display(Name = "Your email address")]
    public string Email { get; set; } = "";
}
