using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using VolleyballTeam.Infrastructure.Config;

namespace VolleyballTeam.Infrastructure.Storage;

public class BlobStorageService(Lazy<BlobServiceClient> client, IOptions<StorageOptions> options, IMemoryCache cache, TimeProvider clock)
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);

    // Reusing a link for most of its life lets browsers cache the file instead of fetching a new URL on every page.
    private static readonly TimeSpan LinkReuse = TimeSpan.FromMinutes(10);

    public bool IsConfigured => options.Value.IsConfigured;

    public async Task UploadAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var container = Container();
        await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        await container.GetBlobClient(path).UploadAsync(content, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType, CacheControl = "private, max-age=600" },
            Conditions = new BlobRequestConditions { IfNoneMatch = Azure.ETag.All },
        }, cancellationToken);
    }

    public async Task DeleteAsync(string path, CancellationToken cancellationToken = default) =>
        await Container().GetBlobClient(path).DeleteIfExistsAsync(cancellationToken: cancellationToken);

    public Uri GetReadUri(string path, string downloadName, string contentType) =>
        cache.GetOrCreate($"blob-sas:{path}:{downloadName}", entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = LinkReuse;
            var blob = Container().GetBlobClient(path);
            var sas = new BlobSasBuilder
            {
                BlobContainerName = blob.BlobContainerName,
                BlobName = blob.Name,
                Resource = "b",
                ExpiresOn = clock.GetUtcNow().Add(LinkLifetime),
                // The local storage emulator only speaks http.
                Protocol = blob.Uri.Scheme == Uri.UriSchemeHttps ? SasProtocol.Https : SasProtocol.HttpsAndHttp,
                ContentDisposition = $"inline; filename=\"{downloadName}\"",
                ContentType = contentType,
            };
            sas.SetPermissions(BlobSasPermissions.Read);
            return blob.GenerateSasUri(sas);
        })!;

    private BlobContainerClient Container() => client.Value.GetBlobContainerClient(options.Value.ContainerName);
}
