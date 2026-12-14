using HireGameDev.Application.Common;

namespace HireGameDev.Application.Abstractions;

public sealed record NotificationItem(long Id, string Kind, Guid SubjectId, Guid? StudioId, Guid? CandidateId, DateTimeOffset CreatedAt, bool IsRead);
public sealed record NotificationPage(IReadOnlyList<NotificationItem> Items, int UnreadCount);
public interface INotificationCenter
{
    Task<Result<NotificationPage>> ListAsync(Guid actor, CancellationToken cancellationToken = default);
    Task<Result> MarkReadAsync(Guid actor, long id, CancellationToken cancellationToken = default);
    Task<Result> MarkAllReadAsync(Guid actor, CancellationToken cancellationToken = default);
}
