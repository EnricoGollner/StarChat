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

        /// <summary>Atualiza o nome em todas as conexões do usuário (todas as abas).</summary>
        public static void Rename(string userId, string newUserName)
        {
            foreach (var (connectionId, user) in _hubUsers)
            {
                if (user.Id == userId)
                    _hubUsers[connectionId] = new UserDTO { Id = user.Id, UserName = newUserName };
            }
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
