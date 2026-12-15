using StarChat.Core.Entities;
using System.Collections.Concurrent;

namespace StarChat.Blazor.Services
{
    /// <summary>
    /// Endereços das fotos de perfil conhecidos por este circuito (uma instância por circuito, pois o endereço é adaptado ao
    /// esquema da página). As URLs pré-assinadas vencem: uma entrada perto do vencimento deixa de valer e é buscada de novo.
    /// "Sem foto" também fica guardado por pouco tempo, para não consultar a API a cada mensagem.
    /// </summary>
    public sealed class AvatarCache(TimeProvider? time = null)
    {
        /// <summary>Antecedência com que uma URL é considerada vencida, para não exibir um endereço que expira durante o carregamento.</summary>
        public static readonly TimeSpan RenewMargin = TimeSpan.FromMinutes(1);

        /// <summary>Por quanto tempo vale a informação de que o usuário não tem foto.</summary>
        public static readonly TimeSpan NoAvatarLifetime = TimeSpan.FromMinutes(5);

        private sealed record Entry(string? URL, DateTimeOffset ValidUntil);

        private readonly TimeProvider _time = time ?? TimeProvider.System;
        private readonly ConcurrentDictionary<string, Entry> _entries = new();
        private readonly ConcurrentDictionary<string, Task<string?>> _pending = new();

        /// <summary>A foto de um usuário mudou (outra imagem, foto removida ou adicionada). Recebe o id do usuário.</summary>
        public event Action<string>? Changed;

        /// <summary>Endereço ainda válido da foto (null quando se sabe que o usuário não tem foto). Falso se for preciso consultar a API.</summary>
        public bool TryGet(string userId, out string? url)
        {
            if (_entries.TryGetValue(userId, out Entry? entry) && entry.ValidUntil > _time.GetUtcNow())
            {
                url = entry.URL;
                return true;
            }

            url = null;
            return false;
        }

        /// <summary>
        /// Guarda a foto informada pela API (null = sem foto). Só avisa <see cref="Changed"/> quando a imagem é outra:
        /// uma nova assinatura da mesma foto apenas renova o endereço.
        /// </summary>
        public void Set(string userId, PressignedURL? avatar)
        {
            DateTimeOffset now = _time.GetUtcNow();
            Entry entry = avatar == null
                ? new(null, now + NoAvatarLifetime)
                : new(avatar.URL, new DateTimeOffset(DateTime.SpecifyKind(avatar.ExpirationDate, DateTimeKind.Utc)) - RenewMargin);

            Entry? previous = null;
            _entries.AddOrUpdate(userId, entry, (_, old) => { previous = old; return entry; });

            if (previous == null || !SameImage(previous.URL, entry.URL))
                Changed?.Invoke(userId);
        }

        /// <summary>
        /// Descarta o endereço guardado e avisa <see cref="Changed"/>, para que quem exibe a foto busque a versão atual na API.
        /// Usado quando outro circuito informa que a foto mudou.
        /// </summary>
        public void Refresh(string userId)
        {
            _entries.TryRemove(userId, out _);
            Changed?.Invoke(userId);
        }

        /// <summary>Descarta o endereço guardado (por exemplo, quando a imagem falhou ao carregar) sem avisar ninguém.</summary>
        public void Invalidate(string userId) => _entries.TryRemove(userId, out _);

        /// <summary>
        /// Endereço da foto, consultando a API com <paramref name="fetch"/> só quando não há entrada válida. Chamadas simultâneas
        /// para o mesmo usuário compartilham a mesma consulta. Em falha da consulta nada é guardado e o retorno é null.
        /// </summary>
        public async Task<string?> GetAsync(string userId, Func<Task<(bool Success, PressignedURL? Avatar)>> fetch)
        {
            if (TryGet(userId, out string? cached))
                return cached;

            Task<string?> pending = _pending.GetOrAdd(userId, _ => FetchAsync(userId, fetch));
            try
            {
                return await pending;
            }
            finally
            {
                _pending.TryRemove(new KeyValuePair<string, Task<string?>>(userId, pending));
            }
        }

        private async Task<string?> FetchAsync(string userId, Func<Task<(bool Success, PressignedURL? Avatar)>> fetch)
        {
            (bool success, PressignedURL? avatar) = await fetch();
            if (!success)
                return null;

            Set(userId, avatar);
            return avatar?.URL;
        }

        /// <summary>Mesma imagem: mesmo endereço sem a parte da assinatura (query string).</summary>
        private static bool SameImage(string? a, string? b) => string.Equals(StripQuery(a), StripQuery(b), StringComparison.Ordinal);

        private static string? StripQuery(string? url) => url?.Split('?', 2)[0];
    }
}
