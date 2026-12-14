namespace HireGameDev.Domain.Rules;

/// <summary>
/// Notification types and audience only. Delivery, recipient authorization, privacy,
/// transactional persistence and retention must be enforced by the caller.
/// </summary>
public static class NotificationRules
{
    public static NotificationAudience AudienceFor(NotificationKind kind) => kind switch
    {
        NotificationKind.InvitationReceived or NotificationKind.ApplicationStatusChanged => NotificationAudience.Candidate,
        NotificationKind.InvitationResponded or NotificationKind.ApplicationReceived => NotificationAudience.Studio,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };
}

public enum NotificationAudience
{
    Candidate = 0,
    Studio = 1
}

public enum NotificationKind
{
    InvitationReceived = 0,
    InvitationResponded = 1,
    ApplicationReceived = 2,
    ApplicationStatusChanged = 3
}
