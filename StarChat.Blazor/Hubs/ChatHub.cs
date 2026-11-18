using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Blazor.Data.Entity;
using System.Security.Claims;

namespace StarChat.Blazor.Hubs
{
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public class ChatHub(IHttpClientFactory httpClientFactory) : Hub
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

        /// <summary>
        /// Avisa os demais clientes que uma mensagem foi excluída. Antes de propagar, confirma na API que ela
        /// realmente não existe mais, para que um cliente não consiga esconder mensagens alheias.
        /// </summary>
        public async Task DeleteMessage(long messageId)
        {
            GetAuthenticatedUser();

            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GetAccessToken());

            var response = await client.GetAsync($"chat/{messageId}");
            if (response.StatusCode != System.Net.HttpStatusCode.NotFound)
                throw new HubException("A mensagem ainda existe.");

            await Clients.All.SendAsync("MessageDeleted", messageId);
        }

        /// <summary>
        /// Avisa os clientes que o histórico foi apagado. Só administradores, e somente depois de a API
        /// confirmar que não restou nenhuma mensagem.
        /// </summary>
        [Authorize(Roles = StarChat.Core.AppRoles.Admin, AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
        public async Task ClearChat()
        {
            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GetAccessToken());

            var response = await client.GetAsync("chat?limit=1");
            if (!response.IsSuccessStatusCode || (await response.Content.ReadAsStringAsync()).Trim() != "[]")
                throw new HubException("O histórico não foi apagado.");

            await Clients.All.SendAsync("ChatCleared");
        }

        /// <summary>
        /// Avisa o usuário (em todas as abas) que o perfil dele mudou, para a interface reler os papéis. O aviso
        /// não carrega dado nenhum: o cliente confirma os papéis na API, então não dá para forçar permissões por aqui.
        /// </summary>
        [Authorize(Roles = StarChat.Core.AppRoles.Admin, AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
        public async Task NotifyRolesChanged(string userId)
        {
            await Clients.User(userId).SendAsync("RolesChanged");
        }

        /// <summary>
        /// Avisa todos que o usuário trocou de nome. O novo nome é lido da API (nunca do cliente), e passa a valer
        /// nesta conexão mesmo que o token usado para conectar ainda tenha o nome antigo.
        /// </summary>
        public async Task UserRenamed()
        {
            UserDTO authenticated = GetAuthenticatedUser();

            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GetAccessToken());

            var response = await client.GetAsync("auth/me");
            if (!response.IsSuccessStatusCode)
                throw new HubException("Não foi possível confirmar o novo nome.");

            var body = await response.Content.ReadFromJsonAsync<StarChat.Core.Data.DTOs.APIResponse<UserDTO>>();
            if (body?.Data == null || body.Data.Id != authenticated.Id)
                throw new HubException("Não foi possível confirmar o novo nome.");

            MyHubUsers.Rename(authenticated.Id, body.Data.UserName);
            await Clients.All.SendAsync("UserRenamed", authenticated.Id, authenticated.UserName, body.Data.UserName);
        }

        private string GetAccessToken()
        {
            HttpContext? http = Context.GetHttpContext();
            string? header = http?.Request.Headers.Authorization.FirstOrDefault();

            if (header != null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return header["Bearer ".Length..];

            return http?.Request.Query["access_token"].FirstOrDefault() ?? throw new HubException("Usuário não autenticado.");
        }

        public async Task JoinChat(UserDTO user)
        {
            UserDTO authenticated = GetAuthenticatedUser();

            bool alreadyOnline = MyHubUsers.IsOnline(authenticated.Id);
            MyHubUsers.AddUser(Context.ConnectionId, authenticated);

            if (!alreadyOnline)
                await Clients.All.SendAsync("UserConnection", authenticated.UserName, true);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            UserDTO? user = MyHubUsers.GetUser(Context.ConnectionId);
            MyHubUsers.RemoveUser(Context.ConnectionId);

            if (user != null && !MyHubUsers.IsOnline(user.Id))
                await Clients.All.SendAsync("UserConnection", user.UserName, false);

            await base.OnDisconnectedAsync(exception);
        }

        private UserDTO GetAuthenticatedUser()
        {
            string? id = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            string? userName = Context.User?.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(userName))
                throw new HubException("Usuário não autenticado.");

            // Depois de uma troca de nome a conexão continua com o token antigo; o nome confirmado fica em MyHubUsers.
            UserDTO? connected = MyHubUsers.GetUser(Context.ConnectionId);
            if (connected != null && connected.Id == id)
                userName = connected.UserName;

            return new UserDTO { Id = id, UserName = userName };
        }
    }
}
