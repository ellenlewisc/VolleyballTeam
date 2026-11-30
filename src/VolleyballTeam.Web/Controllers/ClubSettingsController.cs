using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VolleyballTeam.Infrastructure.Services;
using VolleyballTeam.Infrastructure.Tenancy;
using VolleyballTeam.Web.Authorization;
using VolleyballTeam.Web.ViewModels;

namespace VolleyballTeam.Web.Controllers;

[Authorize(Policy = Policies.ClubAdmin)]
[Route("{club:clubslug}/admin/settings")]
public class ClubSettingsController(TenantContext tenant, ClubService clubs) : ClubScopedController(tenant)
{
    [HttpGet("")]
    public IActionResult Index() => View(WithChoices(new ClubSettingsViewModel
    {
        Name = CurrentClub.Name,
        TimeZoneId = CurrentClub.TimeZoneId,
        PrimaryColor = ClubService.IsHexColor(CurrentClub.PrimaryColor) ? CurrentClub.PrimaryColor : "#1d4ed8",
        SecondaryColor = ClubService.IsHexColor(CurrentClub.SecondaryColor) ? CurrentClub.SecondaryColor : "#f59e0b",
    }));

    [HttpPost("")]
    public async Task<IActionResult> Index(ClubSettingsViewModel model, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await clubs.UpdateSettingsAsync(model.Name, model.TimeZoneId, model.PrimaryColor, model.SecondaryColor, cancellationToken);
                Flash("Club settings saved.");
                return RedirectToAction(nameof(Index), new { club = ClubSlug });
            }
            catch (BusinessRuleException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        return View(WithChoices(model));
    }

    [HttpPost("logo")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> Logo(IFormFile? logo, CancellationToken cancellationToken)
    {
        if (logo is null)
        {
            FlashFailure("Choose an image to upload.");
            return RedirectToAction(nameof(Index), new { club = ClubSlug });
        }

        try
        {
            await using var content = logo.OpenReadStream();
            await clubs.SetLogoAsync(content, logo.FileName, logo.Length, cancellationToken);
            Flash("Logo updated.");
        }
        catch (BusinessRuleException ex)
        {
            FlashFailure(ex.Message);
        }

        return RedirectToAction(nameof(Index), new { club = ClubSlug });
    }

    [HttpPost("logo/remove")]
    public async Task<IActionResult> RemoveLogo(CancellationToken cancellationToken)
    {
        await clubs.RemoveLogoAsync(cancellationToken);
        Flash("Logo removed.");
        return RedirectToAction(nameof(Index), new { club = ClubSlug });
    }

    // A zone set at bootstrap that isn't in the list still shows, so saving the name doesn't change it.
    private ClubSettingsViewModel WithChoices(ClubSettingsViewModel model)
    {
        model.TimeZones = ClubTime.Choices.Any(c => c.Id == CurrentClub.TimeZoneId)
            ? ClubTime.Choices
            : [.. ClubTime.Choices, new TimeZoneChoice(CurrentClub.TimeZoneId, CurrentClub.TimeZoneId)];
        model.HasLogo = CurrentClub.LogoBlobPath is not null;
        model.LogoVersion = CurrentClub.LogoBlobPath is { } path ? Path.GetFileNameWithoutExtension(path) : null;
        model.StorageConfigured = clubs.CanStoreLogos;
        return model;
    }
}
