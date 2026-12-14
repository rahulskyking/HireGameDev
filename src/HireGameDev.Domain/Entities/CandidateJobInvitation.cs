using HireGameDev.Domain.Rules;

namespace HireGameDev.Domain.Entities;

/// <summary>An invitation is neither an application nor permission to access contact details.</summary>
public sealed class CandidateJobInvitation
{
    public Guid Id { get; set; }
    public Guid StudioId { get; set; }
    public Guid CandidateId { get; set; }
    public Guid JobId { get; set; }
    public Guid? SentByUserId { get; set; }
    public CandidateInvitationStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}
