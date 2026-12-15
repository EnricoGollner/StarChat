using Microsoft.Extensions.Logging.Abstractions;
using StarChat.Blazor.Components.Pages.Chat;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Tests.Services
{
    public sealed class ChatTypingTests
    {
        private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Tracker_ListsTypingUsersOfTheConversationOnly()
        {
            var tracker = new TypingTracker();
            tracker.Update(1, "u2", "Bruno", true, Now);
            tracker.Update(1, "u1", "Ana", true, Now);
            tracker.Update(2, "u3", "Carla", true, Now);

            Assert.Equal(["Ana", "Bruno"], tracker.Names(1, Now));
            Assert.Equal(["Carla"], tracker.Names(2, Now));
        }

        [Fact]
        public void Tracker_ExpiresNoticesThatWereNotRenewed()
        {
            var tracker = new TypingTracker();
            tracker.Update(1, "u1", "Ana", true, Now);

            Assert.Empty(tracker.Names(1, Now + TypingTracker.Timeout));
            Assert.True(tracker.Prune(Now + TypingTracker.Timeout));
            Assert.False(tracker.HasEntries);
        }

        [Fact]
        public void Tracker_StopAndRetainRemoveNotices()
        {
            var tracker = new TypingTracker();
            tracker.Update(1, "u1", "Ana", true, Now);
            tracker.Update(2, "u2", "Bruno", true, Now);

            tracker.Update(1, "u1", "Ana", false, Now);
            tracker.Retain(new HashSet<long> { 1 });

            Assert.False(tracker.HasEntries);
        }

        [Theory]
        [InlineData(0, null)]
        [InlineData(1, "A está digitando…")]
        [InlineData(2, "A e B estão digitando…")]
        [InlineData(3, "A, B e C estão digitando…")]
        [InlineData(4, "Várias pessoas estão digitando…")]
        public void Tracker_DescribesTypingUsers(int count, string? expected) =>
            Assert.Equal(expected, TypingTracker.Describe(new[] { "A", "B", "C", "D" }[..count]));

        [Fact]
        public void Sender_ThrottlesNoticesPerConversation()
        {
            var sender = new TypingSender();

            Assert.True(sender.Start(1, Now));
            Assert.False(sender.Start(1, Now + TimeSpan.FromSeconds(1)));
            Assert.True(sender.Start(1, Now + TypingSender.Interval));
            Assert.True(sender.Start(2, Now + TypingSender.Interval));
            Assert.Equal(2, sender.Stop());
            Assert.Null(sender.Stop());
        }

        [Fact]
        public void Sender_RenewsBeforeTheReceiverExpiresTheNotice() =>
            Assert.True(TypingSender.Interval < TypingTracker.Timeout);

        [Fact]
        public void EventBus_PublishesTypingWithTheIdentityOfTheSession()
        {
            var bus = new ChatEventBus(NullLogger<ChatEventBus>.Instance);
            var session = Guid.NewGuid();
            bus.TryJoin(session, new UserDTO { Id = "u1", UserName = "ana", DisplayName = "Ana" }, 0);
            List<(long, string, string, bool)> received = [];
            bus.TypingChanged += (conversation, userId, name, typing) => received.Add((conversation, userId, name, typing));

            bus.PublishTyping(session, 5, true);
            bus.PublishTyping(Guid.NewGuid(), 5, true);

            Assert.Equal([(5L, "u1", "Ana", true)], received);
        }
    }
}
