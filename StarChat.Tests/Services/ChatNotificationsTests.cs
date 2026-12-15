using StarChat.Blazor.Components.Pages.Chat;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Tests.Services
{
    public sealed class ChatNotificationsTests
    {
        private const string Me = "me";

        private static ConversationDTO Conversation(long id, ConversationKind kind, int unread, int mentions = 0, string? name = null) =>
            new(id, name ?? $"Sala {id}", kind, false, false, 0, unread, mentions, null, null);

        private static ChatNotification? General(ChatNotifications notifications, string? authorId = "u1", params string[] mentioned) =>
            notifications.ForGeneralMessage(10, authorId, "Ana", mentioned, "Olá", Me, "Geral");

        [Fact]
        public void GeneralMessage_FollowsTheMode()
        {
            var notifications = new ChatNotifications();
            Assert.Null(General(notifications));

            notifications.Mode = NotificationMode.Important;
            Assert.Null(General(notifications));
            Assert.Equal("Ana mencionou você em Geral", General(notifications, "u1", Me)?.Title);

            notifications.Mode = NotificationMode.All;
            var notification = General(notifications);
            Assert.Equal(new ChatNotification("Ana em Geral", "Olá", "message-10", ConversationDTO.GeneralId), notification);
        }

        [Fact]
        public void GeneralMessage_IgnoresOwnMessages()
        {
            var notifications = new ChatNotifications { Mode = NotificationMode.All };
            Assert.Null(General(notifications, Me));
        }

        [Fact]
        public void GeneralMessage_TruncatesLongText()
        {
            var notifications = new ChatNotifications { Mode = NotificationMode.All };
            var notification = notifications.ForGeneralMessage(1, "u1", "Ana", [], new string('a', 500), Me, "Geral");

            Assert.Equal(ChatNotifications.MaxBodyLength, notification!.Body.Length);
            Assert.EndsWith("…", notification.Body);
        }

        [Fact]
        public void Conversations_FirstListIsOnlyTheBaseline()
        {
            var notifications = new ChatNotifications { Mode = NotificationMode.All };
            Assert.Empty(notifications.ForConversations([Conversation(2, ConversationKind.Direct, 3)]));
        }

        [Fact]
        public void Conversations_ImportantModeNotifiesDirectsAndMentionsOnly()
        {
            var notifications = new ChatNotifications { Mode = NotificationMode.Important };
            notifications.ForConversations([Conversation(2, ConversationKind.Direct, 0), Conversation(3, ConversationKind.Public, 0),
                Conversation(4, ConversationKind.Restricted, 0)]);

            var result = notifications.ForConversations([Conversation(2, ConversationKind.Direct, 1, name: "Bruno"),
                Conversation(3, ConversationKind.Public, 2), Conversation(4, ConversationKind.Restricted, 1, 1)]);

            Assert.Equal([
                new ChatNotification("Bruno", "Nova mensagem direta", "conversation-2-1", 2),
                new ChatNotification("Sala 4", "Você foi mencionado", "conversation-4-1", 4)], result);
        }

        [Fact]
        public void Conversations_NotifiesOnlyWhenUnreadGrows()
        {
            var notifications = new ChatNotifications { Mode = NotificationMode.All };
            notifications.ForConversations([Conversation(3, ConversationKind.Public, 1)]);

            Assert.Empty(notifications.ForConversations([Conversation(3, ConversationKind.Public, 1)]));
            Assert.Empty(notifications.ForConversations([Conversation(3, ConversationKind.Public, 0)]));
            Assert.Equal("Nova mensagem", Assert.Single(notifications.ForConversations([Conversation(3, ConversationKind.Public, 1)])).Body);
            Assert.Equal("2 mensagens não lidas",
                Assert.Single(notifications.ForConversations([Conversation(3, ConversationKind.Public, 2)])).Body);
        }

        [Fact]
        public void Conversations_NotifiesNewConversationsButNeverTheGeneral()
        {
            var notifications = new ChatNotifications { Mode = NotificationMode.All };
            notifications.ForConversations([Conversation(ConversationDTO.GeneralId, ConversationKind.Public, 0)]);

            var result = notifications.ForConversations([Conversation(ConversationDTO.GeneralId, ConversationKind.Public, 5),
                Conversation(7, ConversationKind.Direct, 1)]);

            Assert.Equal(7, Assert.Single(result).ConversationId);
        }

        [Fact]
        public void Conversations_OffModeKeepsTheBaselineUpdated()
        {
            var notifications = new ChatNotifications();
            notifications.ForConversations([Conversation(2, ConversationKind.Direct, 0)]);
            Assert.Empty(notifications.ForConversations([Conversation(2, ConversationKind.Direct, 1)]));

            notifications.Mode = NotificationMode.All;
            Assert.Empty(notifications.ForConversations([Conversation(2, ConversationKind.Direct, 1)]));
        }

        [Theory]
        [InlineData("all", NotificationMode.All)]
        [InlineData("important", NotificationMode.Important)]
        [InlineData("off", NotificationMode.Off)]
        [InlineData(null, NotificationMode.Off)]
        [InlineData("x", NotificationMode.Off)]
        public void StorageValue_RoundTrips(string? value, NotificationMode mode)
        {
            Assert.Equal(mode, ChatNotifications.FromStorageValue(value));
            if (value is "all" or "important" or "off")
                Assert.Equal(value, ChatNotifications.ToStorageValue(mode));
        }
    }
}
