namespace VolleyballTeam.Infrastructure.Config;

public class StorageOptions
{
    public const string SectionName = "Storage";

    public string ConnectionString { get; set; } = "";
    public string ContainerName { get; set; } = "club-files";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ConnectionString);
}
