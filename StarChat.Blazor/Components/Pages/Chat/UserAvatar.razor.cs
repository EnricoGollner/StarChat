using Microsoft.AspNetCore.Components;
using MudBlazor;
using StarChat.Blazor.Services;
using System.Globalization;
using System.Text;

namespace StarChat.Blazor.Components.Pages.Chat
{
    /// <summary>
    /// Avatar de um usuário: a foto de perfil quando ele tem uma e as iniciais do nome enquanto ela não existe ou não carregou.
    /// Sem <see cref="UserId"/> (conta excluída) mostra um ícone genérico. A foto vem do <see cref="AvatarCache"/>, que renova o
    /// endereço vencido; uma imagem que falha ao carregar é buscada de novo uma única vez.
    /// </summary>
    public partial class UserAvatar
    {
        [Inject]
        ChatService ChatService { get; set; } = null!;

        /// <summary>Id do usuário; null para mensagens de contas excluídas.</summary>
        [Parameter]
        public string? UserId { get; set; }

        [Parameter]
        public string DisplayName { get; set; } = string.Empty;

        [Parameter]
        public Size Size { get; set; } = Size.Medium;

        [Parameter]
        public string? Class { get; set; }

        /// <summary>Quando informado, o avatar vira clicável (ex.: abrir o cartão de perfil).</summary>
        [Parameter]
        public EventCallback OnClick { get; set; }

        /// <summary>Classe de status (ex.: <c>status-away</c>); quando informada, mostra o ponto de presença sobre o avatar.</summary>
        [Parameter]
        public string? StatusClass { get; set; }

        /// <summary>Texto do ponto de presença (dica ao passar o mouse).</summary>
        [Parameter]
        public string? StatusTitle { get; set; }

        private string? CssClass => OnClick.HasDelegate ? $"{Class} user-avatar-clickable" : Class;

        private string? _url;
        private string? _loadedFor;
        private bool _retried;
        private bool _subscribed;

        protected override async Task OnParametersSetAsync()
        {
            if (!_subscribed)
            {
                ChatService.Avatars.Changed += HandleAvatarChanged;
                _subscribed = true;
            }

            if (UserId == _loadedFor)
                return;

            _loadedFor = UserId;
            _retried = false;
            await LoadAsync();
        }

        private async Task LoadAsync()
        {
            string? userId = UserId;
            if (string.IsNullOrEmpty(userId))
            {
                _url = null;
                return;
            }

            _url = ChatService.Avatars.TryGet(userId, out string? cached) ? cached : await ChatService.GetAvatarUrlAsync(userId);
        }

        /// <summary>A foto deste usuário mudou em outro ponto do circuito (envio, remoção ou outra resposta da API).</summary>
        private void HandleAvatarChanged(string userId)
        {
            if (userId != UserId)
                return;

            _ = InvokeAsync(async () =>
            {
                _retried = false;
                await LoadAsync();
                StateHasChanged();
            });
        }

        /// <summary>O endereço venceu ou a imagem sumiu: busca um endereço novo uma vez; se falhar de novo, ficam as iniciais.</summary>
        private async Task HandleImageError()
        {
            if (string.IsNullOrEmpty(UserId))
                return;

            string? failed = _url;
            ChatService.Avatars.Invalidate(UserId);
            if (_retried)
            {
                _url = null;
                return;
            }

            _retried = true;
            await LoadAsync();
            // A assinatura é gerada por segundo: um endereço renovado logo em seguida pode ser idêntico ao que falhou, e o
            // navegador não tentaria de novo (nem dispararia outro erro). Nesse caso ficam as iniciais.
            if (_url == failed)
                _url = null;
        }

        /// <summary>Até duas "letras" do nome, contando emojis e acentos compostos como um caractere só.</summary>
        public static string Initials(string name)
        {
            var enumerator = StringInfo.GetTextElementEnumerator(name.Trim());
            StringBuilder initials = new();
            for (int i = 0; i < 2 && enumerator.MoveNext(); i++)
                initials.Append(enumerator.GetTextElement());

            return initials.ToString().ToUpper();
        }

        public void Dispose()
        {
            if (_subscribed)
                ChatService.Avatars.Changed -= HandleAvatarChanged;
        }
    }
}
