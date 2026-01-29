using StarChat.Core.Data.DTOs.Authentication;
using System.Collections.Concurrent;

namespace StarChat.Blazor.Hubs
{
    public static class MyHubUsers
    {
        /// <summary>
        /// 
        /// string - ConnectionId
        /// UserDTO - User Information
        /// 
        /// </summary>
        private static readonly ConcurrentDictionary<string, UserDTO> _hubUsers = new();

        public static UserDTO? GetUser(string id)
        {
            _hubUsers.TryGetValue(id, out var user);
            return user;
        }

        public static bool AddUser(UserDTO newUser)
        {
            return _hubUsers.TryAdd(newUser.Id, newUser);
        }

        public static bool RemoveUser(string id)
        {
            return _hubUsers.TryRemove(id, out _);
        }

        public static ICollection<UserDTO> GetAllUsers()
        {
            return _hubUsers.Values;
        }
    }
}
