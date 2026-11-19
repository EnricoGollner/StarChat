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

            message.DisplayName = sender.DisplayName;

            await Clients.All.SendAsync("ReceiveMessage", sender, message);
        }

        /// <summary>
        /// Avisa os demais clientes que uma mensagem foi excluída. Antes de propagar, confirma na API que ela
        /// realmente não existe mais, para que um cliente não consiga esconder mensagens alheias.
        /// </summary>
        public async Task DeleteMessage(long messageId, string accessToken)
        {
            GetAuthenticatedUser();

            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RequireToken(accessToken));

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
        public async Task ClearChat(string accessToken)
        {
            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RequireToken(accessToken));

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
        public async Task NotifyRolesChanged(string userId, string accessToken)
        {
            await Clients.User(userId).SendAsync("RolesChanged");

            // Confirma na API (com o token do administrador que chamou) o perfil atual e atualiza a estrela para todos.
            bool? isAdmin = await FetchIsAdminAsync(userId, accessToken);
            if (isAdmin.HasValue)
            {
                MyHubUsers.SetAdmin(userId, isAdmin.Value);
                await Clients.All.SendAsync("AdminsChanged");
            }
        }

        /// <summary>
        /// Aplica ao vivo uma alteração feita por um administrador em outro usuário: se ele foi banido ou excluído, é desconectado
        /// (e avisado); se foi renomeado, todos veem o nome novo. O estado real é lido da API, nunca do cliente.
        /// </summary>
        [Authorize(Roles = StarChat.Core.AppRoles.Admin, AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
        public async Task NotifyUserChanged(string userId, string accessToken)
        {
            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RequireToken(accessToken));

            var response = await client.GetAsync("users");
            if (!response.IsSuccessStatusCode)
                throw new HubException("Não foi possível confirmar a alteração do usuário.");

            var body = await response.Content.ReadFromJsonAsync<StarChat.Core.Data.DTOs.APIResponse<List<UserSummaryDTO>>>();
            UserSummaryDTO? target = body?.Data?.FirstOrDefault(u => u.Id == userId);
            string? previousName = MyHubUsers.GetDisplayName(userId);

            if (target == null || target.IsBanned)
            {
                await Clients.User(userId).SendAsync("AccountRemoved", target == null
                    ? "Sua conta foi excluída pelo administrador."
                    : "Sua conta foi banida pelo administrador.", target != null);

                if (MyHubUsers.RemoveByUserId(userId) && previousName != null)
                    await Clients.All.SendAsync("UserConnection", previousName, false);

                return;
            }

            if (previousName != null && previousName != target.DisplayName)
            {
                MyHubUsers.Rename(userId, target.DisplayName);
                await Clients.All.SendAsync("UserRenamed", userId, previousName, target.DisplayName);
            }
        }

        /// <summary>Consulta na API se o usuário é administrador. Só funciona com o token de um administrador.</summary>
        private async Task<bool?> FetchIsAdminAsync(string userId, string accessToken)
        {
            try
            {
                HttpClient client = httpClientFactory.CreateClient("BaseClient");
                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RequireToken(accessToken));

                var response = await client.GetAsync("users");
                if (!response.IsSuccessStatusCode)
                    return null;

                var body = await response.Content.ReadFromJsonAsync<StarChat.Core.Data.DTOs.APIResponse<List<UserSummaryDTO>>>();
                return body?.Data?.FirstOrDefault(u => u.Id == userId)?.IsAdmin;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Nome atual do usuário conectado, lido da API (o token pode ter o nome antigo). Recusa a conexão quando a API
        /// rejeita o token, o que acontece com conta excluída ou banida. Se a API estiver fora do ar, segue com o nome do token.
        /// </summary>
        private async Task<string?> FetchCurrentDisplayNameAsync()
        {
            HttpResponseMessage response;
            try
            {
                HttpClient client = httpClientFactory.CreateClient("BaseClient");
                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GetAccessToken());
                response = await client.GetAsync("auth/me");
            }
            catch (HttpRequestException)
            {
                return null;
            }

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                throw new HubException("Sua conta foi excluída ou banida.");

            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadFromJsonAsync<StarChat.Core.Data.DTOs.APIResponse<UserDTO>>();
            return body?.Data?.DisplayName;
        }

        /// <summary>Consulta na API o perfil do próprio usuário conectado (o token do hub pode estar desatualizado).</summary>
        private async Task<bool> FetchOwnIsAdminAsync()
        {
            try
            {
                HttpClient client = httpClientFactory.CreateClient("BaseClient");
                client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", GetAccessToken());

                var response = await client.GetAsync("auth/roles");
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadFromJsonAsync<StarChat.Core.Data.DTOs.APIResponse<List<string>>>();
                    return body?.Data?.Contains(StarChat.Core.AppRoles.Admin) == true;
                }
            }
            catch
            {
                // Cai para o papel presente no token.
            }

            return Context.User?.IsInRole(StarChat.Core.AppRoles.Admin) == true;
        }

        /// <summary>
        /// Avisa todos que o usuário trocou de nome. O novo nome é lido da API (nunca do cliente), e passa a valer
        /// nesta conexão mesmo que o token usado para conectar ainda tenha o nome antigo.
        /// </summary>
        public async Task UserRenamed(string accessToken)
        {
            UserDTO authenticated = GetAuthenticatedUser();

            HttpClient client = httpClientFactory.CreateClient("BaseClient");
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", RequireToken(accessToken));

            var response = await client.GetAsync("auth/me");
            if (!response.IsSuccessStatusCode)
                throw new HubException("Não foi possível confirmar o novo nome.");

            var body = await response.Content.ReadFromJsonAsync<StarChat.Core.Data.DTOs.APIResponse<UserDTO>>();
            if (body?.Data == null || body.Data.Id != authenticated.Id)
                throw new HubException("Não foi possível confirmar o novo nome.");

            if (body.Data.DisplayName == authenticated.DisplayName)
                return;

            MyHubUsers.Rename(authenticated.Id, body.Data.DisplayName);
            await Clients.All.SendAsync("UserRenamed", authenticated.Id, authenticated.DisplayName, body.Data.DisplayName);
        }

        /// <summary>
        /// Token de acesso enviado pelo cliente a cada chamada que precisa da API. O token usado para conectar vale poucos minutos e a conexão
        /// dura horas, então ele não serve para chamadas posteriores. A API valida o token; aqui só se garante que veio um.
        /// </summary>
        private static string RequireToken(string accessToken)
            => string.IsNullOrWhiteSpace(accessToken) ? throw new HubException("Usuário não autenticado.") : accessToken;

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
            authenticated.DisplayName = await FetchCurrentDisplayNameAsync() ?? authenticated.DisplayName;

            bool alreadyOnline = MyHubUsers.IsOnline(authenticated.Id);
            authenticated.IsAdmin = await FetchOwnIsAdminAsync();
            MyHubUsers.AddUser(Context.ConnectionId, authenticated);

            if (!alreadyOnline)
                await Clients.All.SendAsync("UserConnection", authenticated.DisplayName, true);
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            UserDTO? user = MyHubUsers.GetUser(Context.ConnectionId);
            MyHubUsers.RemoveUser(Context.ConnectionId);

            if (user != null && !MyHubUsers.IsOnline(user.Id))
                await Clients.All.SendAsync("UserConnection", user.DisplayName, false);

            await base.OnDisconnectedAsync(exception);
        }

        private UserDTO GetAuthenticatedUser()
        {
            string? id = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            string? userName = Context.User?.FindFirstValue(ClaimTypes.Name);
            string? displayName = Context.User?.FindFirstValue(StarChat.Core.AppClaims.DisplayName) ?? userName;

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(displayName))
                throw new HubException("Usuário não autenticado.");

            // Depois de uma troca de nome a conexão continua com o token antigo; o nome confirmado fica em MyHubUsers.
            UserDTO? connected = MyHubUsers.GetUser(Context.ConnectionId);
            if (connected != null && connected.Id == id)
                displayName = connected.DisplayName;

            return new UserDTO { Id = id, UserName = userName, DisplayName = displayName };
        }
    }
}
