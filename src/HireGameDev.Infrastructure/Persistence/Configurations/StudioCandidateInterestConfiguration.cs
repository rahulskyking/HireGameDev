using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Rules;
using HireGameDev.Infrastructure.Identity;
using HireGameDev.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HireGameDev.Infrastructure.Persistence.Configurations;

internal sealed class StudioSavedCandidateConfiguration : IEntityTypeConfiguration<StudioSavedCandidate>
{
    public void Configure(EntityTypeBuilder<StudioSavedCandidate> b)
    {
        b.ToTable("studio_saved_candidates");
        b.HasKey(x => new { x.StudioId, x.CandidateId });
        b.Property(x => x.CreatedAt).HasColumnType("timestamptz").IsRequired();
        b.HasOne<StudioProfile>().WithMany().HasForeignKey(x => x.StudioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<CandidateProfile>().WithMany().HasForeignKey(x => x.CandidateId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.CandidateId).HasDatabaseName("ix_studio_saved_candidates_candidate");
        b.HasIndex(x => new { x.StudioId, x.CreatedAt, x.CandidateId }).IsDescending(false, true, false).HasDatabaseName("ix_studio_saved_candidates_studio_created");
    }
}

internal sealed class CandidateJobInvitationConfiguration : IEntityTypeConfiguration<CandidateJobInvitation>
{
    public void Configure(EntityTypeBuilder<CandidateJobInvitation> b)
    {
        b.ToTable("candidate_job_invitations", t =>
            t.HasCheckConstraint("ck_candidate_job_invitations_status", "status IN ('pending','interested','declined','withdrawn')"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasConversion(new SnakeCaseEnumValueConverter<CandidateInvitationStatus>()).HasColumnType("text").IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamptz").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamptz").IsRequired();
        b.Property(x => x.Version).IsRowVersion();
        b.HasOne<StudioProfile>().WithMany().HasForeignKey(x => x.StudioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<CandidateProfile>().WithMany().HasForeignKey(x => x.CandidateId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SentByUserId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.CandidateId, x.JobId }).IsUnique().HasDatabaseName("ux_candidate_job_invitations_candidate_job");
        b.HasIndex(x => new { x.CandidateId, x.CreatedAt, x.Id }).IsDescending(false, true, false).HasDatabaseName("ix_candidate_job_invitations_inbox");
        b.HasIndex(x => new { x.StudioId, x.CreatedAt }).HasDatabaseName("ix_candidate_job_invitations_studio_created");
    }
}
