using HotChocolate;
using HotChocolate.Authorization;
using src.Application.Interfaces;
using src.Shared;

namespace src.GraphQL;

[Authorize]
public class NotificationQuery
{
    public IEnumerable<NotificationDto> GetNotifications(
        [Service] INotificationService service)
    {
        return service.GetAll()
            .Select(NotificationMapper.ToDto);
    }

    public NotificationDto? GetNotification(
        Guid id,
        [Service] INotificationService service)
    {
        var notification = service.GetById(id);

        return notification is null
            ? null
            : NotificationMapper.ToDto(notification);
    }
}