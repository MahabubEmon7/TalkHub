namespace TalkHub.Application.Common;

public sealed record GuestSessionContext(Guid GuestUserId, string GuestId, string Nickname);
