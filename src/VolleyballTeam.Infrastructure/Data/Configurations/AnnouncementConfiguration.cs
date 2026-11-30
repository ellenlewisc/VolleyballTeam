using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using VolleyballTeam.Domain.Entities;

namespace VolleyballTeam.Infrastructure.Data.Configurations;

public class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public const int TitleMaxLength = 150;
    public const int BodyMaxLength = 5000;

    public void Configure(EntityTypeBuilder<Announcement> builder)
    {
        builder.Property(a => a.Title).HasMaxLength(TitleMaxLength);
        builder.Property(a => a.Body).HasMaxLength(BodyMaxLength);
        builder.Property(a => a.UnsubscribeToken).HasMaxLength(32);

        builder.HasOne<Club>()
            .WithMany()
            .HasForeignKey(a => a.ClubId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.TeamSeason)
            .WithMany(t => t.Announcements)
            .HasForeignKey(a => new { a.ClubId, a.TeamSeasonId })
            .HasPrincipalKey(t => new { t.ClubId, t.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.UnsubscribeToken).IsUnique();
        builder.HasIndex(a => new { a.ClubId, a.TeamSeasonId, a.CreatedAt });
    }
}
