using System.Net;
using System.Text.RegularExpressions;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VolleyballTeam.Domain.Enums;
using VolleyballTeam.Infrastructure.Config;
using VolleyballTeam.Infrastructure.Services;
using VolleyballTeam.Infrastructure.Storage;
using VolleyballTeam.Infrastructure.Tenancy;
using VolleyballTeam.Tests.Infrastructure;
using VolleyballTeam.Web.Tenancy;

namespace VolleyballTeam.Tests.Branding;

[Collection(SharedDatabaseDefinition.Name)]
public partial class ClubBrandingTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task Colors_are_saved_and_must_be_hex()
    {
        var club = fixture.Bravo.Club;
        var (db, clubs) = Open();
        await using (db)
        {
            await clubs.UpdateSettingsAsync(club.Name, club.TimeZoneId, "#AABBCC", "#112233");

            await Assert.ThrowsAsync<BusinessRuleException>(() =>
                clubs.UpdateSettingsAsync(club.Name, club.TimeZoneId, "red;background:url(x)", "#112233"));
        }

        await using var check = fixture.CreateContextFor(club);
        var saved = await check.Clubs.SingleAsync(c => c.Id == club.Id);
        Assert.Equal("#aabbcc", saved.PrimaryColor);
        Assert.Equal("#112233", saved.SecondaryColor);
    }

    [Fact]
    public async Task Logo_upload_needs_file_storage()
    {
        var (db, clubs) = Open();
        await using (db)
        {
            using var png = new MemoryStream(PngHeader);

            var error = await Assert.ThrowsAsync<BusinessRuleException>(() => clubs.SetLogoAsync(png, "logo.png", png.Length));

            Assert.Contains("file storage", error.Message, StringComparison.Ordinal);
            Assert.Null(clubs.GetLogoUri());
        }
    }

    [Theory]
    [InlineData("image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0 }, true)]
    [InlineData("image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, true)]
    [InlineData("image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50 }, true)]
    [InlineData("image/png", new byte[] { 0x3C, 0x68, 0x74, 0x6D, 0x6C, 0x3E }, false)]
    [InlineData("image/jpeg", new byte[] { 0x89, 0x50, 0x4E, 0x47 }, false)]
    [InlineData("image/svg+xml", new byte[] { 0x3C, 0x73, 0x76, 0x67 }, false)]
    public void Logo_is_checked_by_its_first_bytes(string contentType, byte[] bytes, bool expected) =>
        Assert.Equal(expected, ClubService.HasImageSignature(contentType, bytes));

    [Theory]
    [InlineData("#1d4ed8", ClubTheme.LightText)]
    [InlineData("#000000", ClubTheme.LightText)]
    [InlineData("#facc15", ClubTheme.DarkText)]
    [InlineData("#ffffff", ClubTheme.DarkText)]
    public void Header_text_contrasts_with_the_club_color(string background, string expected) =>
        Assert.Equal(expected, ClubTheme.TextOn(background));

    [Fact]
    public async Task Admin_saves_colors_and_the_site_uses_them()
    {
        var admin = await fixture.AddMemberAsync(fixture.Bravo.Club, clubRole: ClubRole.Admin);
        using var client = fixture.Web.CreateClientFor(admin);

        var form = await (await client.GetAsync("/bravo/admin/settings")).Content.ReadAsStringAsync();
        var saved = await client.PostAsync("/bravo/admin/settings", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Name"] = fixture.Bravo.Club.Name,
            ["TimeZoneId"] = fixture.Bravo.Club.TimeZoneId,
            ["PrimaryColor"] = "#facc15",
            ["SecondaryColor"] = "#0f766e",
            ["__RequestVerificationToken"] = Token(form),
        }));
        var page = await (await client.GetAsync("/bravo/admin/settings")).Content.ReadAsStringAsync();
        var logo = await client.GetAsync("/bravo/logo");

        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("--club-primary:#facc15;--club-on-primary:#0f172a;", page, StringComparison.Ordinal);
        Assert.Contains("isn't set up", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, logo.StatusCode);
    }

    private (VolleyballTeam.Infrastructure.Data.AppDbContext Db, ClubService Clubs) Open()
    {
        var tenant = new TenantContext();
        tenant.SetClub(fixture.Bravo.Club);
        var db = fixture.CreateContext(tenant);
        var storage = new BlobStorageService(
            new Lazy<BlobServiceClient>(() => throw new InvalidOperationException("No storage in tests.")),
            Options.Create(new StorageOptions()),
            new MemoryCache(new MemoryCacheOptions()),
            TimeProvider.System);
        return (db, new ClubService(db, tenant, storage, NullLogger<ClubService>.Instance));
    }

    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    private static string Token(string html) => TokenPattern().Match(html).Groups[1].Value;

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();
}
