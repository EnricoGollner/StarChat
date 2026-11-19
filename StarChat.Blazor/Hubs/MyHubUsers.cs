using StarChat.Core.Data.DTOs.Authentication;
using System.Collections.Concurrent;

namespace StarChat.Blazor.Hubs
{
    public static class MyHubUsers
    {
        /// <summary>
        /// string - ConnectionId
        /// UserDTO - User Information
        ///
        /// Indexado por conexão para que várias abas do mesmo usuário não se sobreponham.
        /// </summary>
        private static readonly ConcurrentDictionary<string, UserDTO> _hubUsers = new();

        public static UserDTO? GetUser(string connectionId)
        {
            _hubUsers.TryGetValue(connectionId, out var user);
            return user;
        }

        public static bool AddUser(string connectionId, UserDTO newUser)
        {
            return _hubUsers.TryAdd(connectionId, newUser);
        }

        public static bool RemoveUser(string connectionId)
        {
            return _hubUsers.TryRemove(connectionId, out _);
        }

        /// <summary>Atualiza o nome de exibição em todas as conexões do usuário (todas as abas).</summary>
        public static void Rename(string userId, string newDisplayName)
        {
            foreach (var (connectionId, user) in _hubUsers)
            {
                if (user.Id == userId)
                    _hubUsers[connectionId] = new UserDTO { Id = user.Id, UserName = user.UserName, DisplayName = newDisplayName, IsAdmin = user.IsAdmin };
            }
        }

        /// <summary>Atualiza o perfil de administrador em todas as conexões do usuário (todas as abas).</summary>
        public static void SetAdmin(string userId, bool isAdmin)
        {
            foreach (var (connectionId, user) in _hubUsers)
            {
                if (user.Id == userId)
                    _hubUsers[connectionId] = new UserDTO { Id = user.Id, UserName = user.UserName, DisplayName = user.DisplayName, IsAdmin = isAdmin };
            }
        }

        /// <summary>Nome de exibição atual do usuário nas conexões ativas, ou null se ele não estiver online.</summary>
        public static string? GetDisplayName(string userId) => _hubUsers.Values.FirstOrDefault(u => u.Id == userId)?.DisplayName;

        /// <summary>Remove todas as conexões do usuário (todas as abas). Devolve false se ele não estava online.</summary>
        public static bool RemoveByUserId(string userId)
        {
            bool removed = false;
            foreach (var (connectionId, user) in _hubUsers)
            {
                if (user.Id == userId)
                    removed |= _hubUsers.TryRemove(connectionId, out _);
            }

            return removed;
        }

        /// <summary>Indica se o usuário ainda tem alguma conexão ativa.</summary>
        public static bool IsOnline(string userId)
        {
            return _hubUsers.Values.Any(u => u.Id == userId);
        }

        /// <summary>Usuários online, sem repetir quem está com mais de uma aba aberta.</summary>
        public static ICollection<UserDTO> GetAllUsers()
        {
            return _hubUsers.Values.DistinctBy(u => u.Id).ToList();
        }
    }
}
