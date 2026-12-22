using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Recipe_book.ViewModels;

/// <summary>
/// Sent by the recipe picker after saving: the home page refreshes today's cards and replies when finished,
/// so the wait happens on the picker page and the home page is already up to date on return.
/// </summary>
public sealed class ScheduleRefreshRequest : AsyncRequestMessage<bool>
{
}
