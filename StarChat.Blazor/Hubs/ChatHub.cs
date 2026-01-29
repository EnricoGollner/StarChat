using Microsoft.AspNetCore.SignalR;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Blazor.Data.Entity;

namespace StarChat.Blazor.Hubs
{
    public class ChatHub : Hub
    {
        public async Task SendMessage(UserDTO user, ChatMessage message)
        {
            await Clients.All.SendAsync("ReceiveMessage", user, message);
        }

        public async Task JoinChat(UserDTO user)
        {
            Context.Items["UserId"] = user.Id;
            MyHubUsers.AddUser(user);
            await Clients.All.SendAsync("UserConnection", user.UserName, true);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (Context.Items.TryGetValue("UserId", out var userObj) && userObj is string userId)
            {
                UserDTO? user = MyHubUsers.GetUser(userId);
                MyHubUsers.RemoveUser(userId);
                await Clients.All.SendAsync("UserConnection", user!.UserName, false);
            }

            await base.OnDisconnectedAsync(exception);
        }
    }
}
