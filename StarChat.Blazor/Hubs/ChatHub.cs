using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Blazor.Data.Entity;
using System.Security.Claims;

namespace StarChat.Blazor.Hubs
{
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public class ChatHub : Hub
    {
        public async Task SendMessage(UserDTO user, ChatMessage message)
        {
            UserDTO sender = GetAuthenticatedUser();

            // A identidade vem do token validado, nunca do que o cliente informa.
            if (message.UserId != sender.Id)
                throw new HubException("Não é permitido enviar mensagens em nome de outro usuário.");

            message.UserName = sender.UserName;

            await Clients.All.SendAsync("ReceiveMessage", sender, message);
        }

        public async Task JoinChat(UserDTO user)
        {
            UserDTO authenticated = GetAuthenticatedUser();

            Context.Items["UserId"] = authenticated.Id;
            MyHubUsers.AddUser(authenticated);
            await Clients.All.SendAsync("UserConnection", authenticated.UserName, true);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (Context.Items.TryGetValue("UserId", out var userObj) && userObj is string userId)
            {
                UserDTO? user = MyHubUsers.GetUser(userId);
                MyHubUsers.RemoveUser(userId);

                if (user != null)
                    await Clients.All.SendAsync("UserConnection", user.UserName, false);
            }

            await base.OnDisconnectedAsync(exception);
        }

        private UserDTO GetAuthenticatedUser()
        {
            string? id = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            string? userName = Context.User?.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(userName))
                throw new HubException("Usuário não autenticado.");

            return new UserDTO { Id = id, UserName = userName };
        }
    }
}
