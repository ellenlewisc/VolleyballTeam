using System.Text.RegularExpressions;
using Azure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using VolleyballTeam.Infrastructure.Data;
using VolleyballTeam.Infrastructure.Storage;
using VolleyballTeam.Infrastructure.Tenancy;

namespace VolleyballTeam.Infrastructure.Services;

public partial class ClubService(AppDbContext db, TenantContext tenant, BlobStorageService storage, ILogger<ClubService> logger)
{
    public const long MaxLogoBytes = 1024 * 1024;

    public bool CanStoreLogos => storage.IsConfigured;

    public static bool IsHexColor(string? value) => value is not null && HexColor().IsMatch(value);

    public async Task UpdateSettingsAsync(
        string name, string timeZoneId, string primaryColor, string secondaryColor, CancellationToken cancellationToken = default)
    {
        var club = await CurrentClubAsync(cancellationToken);

        // A club bootstrapped with a zone outside the list can keep it.
        if (timeZoneId != club.TimeZoneId && ClubTime.Choices.All(c => c.Id != timeZoneId))
        {
            throw new BusinessRuleException("Choose a time zone from the list.");
        }

        if (!IsHexColor(primaryColor) || !IsHexColor(secondaryColor))
        {
            throw new BusinessRuleException("Colors must be hex values such as #1d4ed8.");
        }

        club.Name = name.Trim();
        club.TimeZoneId = timeZoneId;
        club.PrimaryColor = primaryColor.ToLowerInvariant();
        club.SecondaryColor = secondaryColor.ToLowerInvariant();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SetLogoAsync(Stream content, string fileName, long length, CancellationToken cancellationToken = default)
    {
        if (!storage.IsConfigured)
        {
            throw new BusinessRuleException("Logo uploads need file storage, which isn't set up yet.");
        }

        if (!MimeTypes.TryGetMimeType(fileName, out var contentType) || !IsLogoType(contentType))
        {
            throw new BusinessRuleException("Upload a PNG, JPEG or WebP image.");
        }

        if (length is <= 0 or > MaxLogoBytes)
        {
            throw new BusinessRuleException("The logo has to be 1 MB or smaller.");
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length is <= 0 or > MaxLogoBytes || !HasImageSignature(contentType, buffer.GetBuffer().AsSpan(0, (int)buffer.Length)))
        {
            throw new BusinessRuleException("That file isn't a PNG, JPEG or WebP image.");
        }

        var club = await CurrentClubAsync(cancellationToken);
        var path = $"clubs/{club.Id}/logo-{Guid.NewGuid():N}{Path.GetExtension(fileName).ToLowerInvariant()}";
        buffer.Position = 0;
        try
        {
            await storage.UploadAsync(path, buffer, contentType, cancellationToken);
        }
        catch (Exception ex) when (ex is RequestFailedException or AggregateException)
        {
            LogUploadFailed(logger, ex, club.Id);
            throw new BusinessRuleException("The logo couldn't be uploaded. Try again in a minute.");
        }

        var previous = club.LogoBlobPath;
        club.LogoBlobPath = path;
        await db.SaveChangesAsync(cancellationToken);
        await DeleteQuietlyAsync(previous, cancellationToken);
    }

    public async Task RemoveLogoAsync(CancellationToken cancellationToken = default)
    {
        var club = await CurrentClubAsync(cancellationToken);
        var previous = club.LogoBlobPath;
        club.LogoBlobPath = null;
        await db.SaveChangesAsync(cancellationToken);
        await DeleteQuietlyAsync(previous, cancellationToken);
    }

    public Uri? GetLogoUri()
    {
        if (tenant.Club is not { LogoBlobPath: { } path } club || !storage.IsConfigured)
        {
            return null;
        }

        return storage.GetReadUri(path, $"{club.Slug}-logo{Path.GetExtension(path)}", MimeTypes.GetMimeType(path));
    }

    // The file's first bytes decide, so a renamed text or HTML file is rejected.
    public static bool HasImageSignature(string contentType, ReadOnlySpan<byte> bytes) => contentType switch
    {
        "image/png" => bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        "image/jpeg" => bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        "image/webp" => bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8),
        _ => false,
    };

    private static bool IsLogoType(string contentType) => contentType is "image/png" or "image/jpeg" or "image/webp";

    private async Task<Domain.Entities.Club> CurrentClubAsync(CancellationToken cancellationToken)
    {
        var clubId = tenant.ClubId ?? throw new TenantViolationException("Club settings need a current club.");
        return await db.Clubs.SingleAsync(c => c.Id == clubId, cancellationToken);
    }

    // The club already points at the new logo, so a leftover old file only costs storage.
    private async Task DeleteQuietlyAsync(string? path, CancellationToken cancellationToken)
    {
        if (path is null || !storage.IsConfigured)
        {
            return;
        }

        try
        {
            await storage.DeleteAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is RequestFailedException or AggregateException)
        {
            LogDeleteFailed(logger, ex, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Uploading the logo for club {ClubId} failed.")]
    private static partial void LogUploadFailed(ILogger logger, Exception exception, int clubId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deleting the old logo {Path} failed.")]
    private static partial void LogDeleteFailed(ILogger logger, Exception exception, string path);

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();
}
