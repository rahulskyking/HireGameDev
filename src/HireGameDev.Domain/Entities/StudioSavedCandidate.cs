namespace HireGameDev.Domain.Entities;

/// <summary>A studio-private reference. Candidate visibility must be rechecked on every read.</summary>
public sealed class StudioSavedCandidate
{
    public Guid StudioId { get; set; }
    public Guid CandidateId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
