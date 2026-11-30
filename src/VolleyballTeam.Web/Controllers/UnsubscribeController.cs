using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using VolleyballTeam.Infrastructure.Services;
using VolleyballTeam.Infrastructure.Tenancy;
using VolleyballTeam.Web.Security;
using VolleyballTeam.Web.ViewModels;

namespace VolleyballTeam.Web.Controllers;

[Route("{club:clubslug}/unsubscribe/{token}")]
public class UnsubscribeController(TenantContext tenant, AnnouncementService announcements) : ClubScopedController(tenant)
{
    [AllowAnonymous]
    [HttpGet("")]
    public async Task<IActionResult> Index(string token, CancellationToken cancellationToken) =>
        View(new UnsubscribeViewModel { TeamName = await announcements.FindUnsubscribeTeamNameAsync(token, cancellationToken) });

    // The page always gives the same answer so it can't be used to check whether an address is on a team.
    [AllowAnonymous]
    [HttpPost("")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> Index(string token, UnsubscribeViewModel model, CancellationToken cancellationToken)
    {
        model.TeamName = await announcements.FindUnsubscribeTeamNameAsync(token, cancellationToken);

        if (model.TeamName is not null && ModelState.IsValid)
        {
            await announcements.UnsubscribeAsync(token, model.Email, cancellationToken);
            model.Done = true;
        }

        return View(model);
    }
}
