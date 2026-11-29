using HotChocolate;
using HotChocolate.Authorization;
using src.Application.Interfaces;
using src.Domain.Entities;
using src.Shared;

namespace src.GraphQL;

[Authorize]
public class NotificationMutation
{
    [Authorize(Roles = new[] { "internal-service" })]
    public NotificationDto CreateNotification(
        Guid recipientId,
        string title,
        string message,
        NotificationType type,
        [Service] INotificationService service)
    {
        var notification = service.Create(
            recipientId,
            title,
            message,
            type);

        return NotificationMapper.ToDto(notification);
    }

    public bool MarkAsRead(
        Guid id,
        [Service] INotificationService service)
    {
        return service.MarkAsRead(id);
    }

    public bool DeleteNotification(
        Guid id,
        [Service] INotificationService service)
    {
        return service.Delete(id);
    }
}