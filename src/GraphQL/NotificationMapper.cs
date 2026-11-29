using src.Domain.Entities;
using src.Shared;

namespace src.GraphQL;

public static class NotificationMapper
{
    public static NotificationDto ToDto(Notification notification)
    {
        return new NotificationDto(
            notification.Id,
            notification.RecipientId,
            notification.Content.Title,
            notification.Content.Message,
            notification.Type.ToString(),
            notification.Status.ToString(),
            notification.CreatedAt,
            notification.ReadAt);
    }
}