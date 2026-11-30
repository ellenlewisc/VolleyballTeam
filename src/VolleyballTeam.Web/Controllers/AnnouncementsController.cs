using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VolleyballTeam.Domain.Entities;
using VolleyballTeam.Infrastructure.Access;
using VolleyballTeam.Infrastructure.Services;
using VolleyballTeam.Infrastructure.Tenancy;
using VolleyballTeam.Web.Authorization;
using VolleyballTeam.Web.Email;
using VolleyballTeam.Web.ViewModels;

namespace VolleyballTeam.Web.Controllers;

[Authorize(Policy = Policies.ClubMember)]
[Route("{club:clubslug}/teams/{id:int}/announcements")]
public class AnnouncementsController(
    TenantContext tenant,
    TeamService teams,
    AnnouncementService announcements,
    ScheduleService schedule,
    TeamSeasonAccessService access,
    UserManager<AppUser> users,
    AppEmails emails,
    IAuthorizationService authorization) : ClubScopedController(tenant)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(int id, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(id, TeamSeasonRequirement.View))
        {
            return Forbid();
        }

        var team = await teams.GetTeamSeasonAsync(id, cancellationToken);
        if (team is null)
        {
            return NotFound();
        }

        var userAccess = await access.GetAsync(User.GetUserId(), id, cancellationToken);
        var rows = await announcements.GetAnnouncementsAsync(id, cancellationToken);
        return View(new AnnouncementsPageViewModel(team, userAccess, rows));
    }

    [HttpGet("new")]
    public async Task<IActionResult> Create(int id, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(id, TeamSeasonRequirement.Edit))
        {
            return Forbid();
        }

        return await FormAsync(id, new AnnouncementFormViewModel(), cancellationToken);
    }

    [HttpPost("new")]
    public async Task<IActionResult> Create(int id, AnnouncementFormViewModel model, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(id, TeamSeasonRequirement.Edit))
        {
            return Forbid();
        }

        if (ModelState.IsValid)
        {
            try
            {
                var announcementId = await announcements.CreateAsync(id, model.Title, model.Body, model.IncludeSchedule, cancellationToken);
                await EmailAsync(id, announcementId, cancellationToken);
                return RedirectToAction(nameof(Index), new { club = ClubSlug, id });
            }
            catch (BusinessRuleException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        return await FormAsync(id, model, cancellationToken);
    }

    [HttpPost("{announcementId:int}/send")]
    public async Task<IActionResult> Send(int id, int announcementId, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(id, TeamSeasonRequirement.Edit))
        {
            return Forbid();
        }

        var announcement = await announcements.GetAnnouncementAsync(id, announcementId, cancellationToken);
        if (announcement is null)
        {
            return NotFound();
        }

        if (announcement.EmailedAt is not null)
        {
            FlashFailure("That announcement was already emailed.");
        }
        else
        {
            await EmailAsync(id, announcementId, cancellationToken);
        }

        return RedirectToAction(nameof(Index), new { club = ClubSlug, id });
    }

    [HttpPost("{announcementId:int}/delete")]
    public async Task<IActionResult> Delete(int id, int announcementId, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(id, TeamSeasonRequirement.Edit))
        {
            return Forbid();
        }

        try
        {
            await announcements.DeleteAsync(id, announcementId, cancellationToken);
            Flash("Announcement removed from the list. Anyone already emailed still has their copy.");
        }
        catch (BusinessRuleException ex)
        {
            FlashFailure(ex.Message);
        }

        return RedirectToAction(nameof(Index), new { club = ClubSlug, id });
    }

    private async Task EmailAsync(int id, int announcementId, CancellationToken cancellationToken)
    {
        var team = await teams.GetTeamSeasonAsync(id, cancellationToken);
        var announcement = await announcements.GetAnnouncementAsync(id, announcementId, cancellationToken);
        var audience = await announcements.GetAudienceAsync(id, cancellationToken);
        if (team is null || announcement is null)
        {
            return;
        }

        if (audience.Emails.Count == 0)
        {
            FlashFailure("Posted, but there's no one to email yet. Add guardians to the players on the roster, then use Send email.");
            return;
        }

        var events = announcement.IncludeSchedule
            ? await schedule.GetEventsAsync(id, past: false, take: 3, cancellationToken)
            : [];
        var unsubscribeUrl = Url.Action(nameof(UnsubscribeController.Index), "Unsubscribe", new { club = ClubSlug, token = announcement.UnsubscribeToken }, Request.Scheme)!;
        var sender = await users.GetUserAsync(User);

        var sent = await emails.SendAnnouncementAsync(
            CurrentClub, announcement, team.DisplayName, events, audience.Emails, sender?.Email, unsubscribeUrl, cancellationToken);

        if (sent)
        {
            await announcements.MarkEmailedAsync(id, announcementId, audience.Emails.Count, cancellationToken);
            Flash(audience.Emails.Count == 1 ? "Posted and emailed to 1 person." : $"Posted and emailed to {audience.Emails.Count} people.");
        }
        else
        {
            FlashFailure("Posted, but the email couldn't be sent. Email may not be set up yet, or the hourly sending limit was reached. Use Send email to try again later.");
        }
    }

    private async Task<IActionResult> FormAsync(int id, AnnouncementFormViewModel model, CancellationToken cancellationToken)
    {
        model.Team = await teams.GetTeamSeasonAsync(id, cancellationToken);
        if (model.Team is null)
        {
            return NotFound();
        }

        model.Audience = await announcements.GetAudienceAsync(id, cancellationToken);
        return View("Create", model);
    }

    private async Task<bool> IsAllowedAsync(int id, TeamSeasonRequirement requirement) =>
        (await authorization.AuthorizeAsync(User, new TeamSeasonResource(id), requirement)).Succeeded;
}
