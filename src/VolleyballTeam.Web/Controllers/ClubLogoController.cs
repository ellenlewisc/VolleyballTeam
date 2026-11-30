using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolleyballTeam.Infrastructure.Services;

namespace VolleyballTeam.Web.Controllers;

// The logo is public branding and also shows on the anonymous unsubscribe page.
[AllowAnonymous]
[Route("{club:clubslug}/logo")]
public class ClubLogoController(ClubService clubs) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => clubs.GetLogoUri() is { } uri ? Redirect(uri.ToString()) : NotFound();
}
