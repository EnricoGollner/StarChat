using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using StarChat.API.Data.DTOs;
using StarChat.API.Data.Entities;
using StarChat.API.Models;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
using System.Text.Json;

namespace StarChat.API.Services
{
    public class ChatService(AppDBContext context) : IChatService
    {
        public async Task<ChatMessageResponseDTO?> SaveMessage(string userId, string content)
        {
            ChatMessage message = new()
            {
                Content = content,
                UserId = userId
            };

            try
            {
                context.Add(message);
                await context.SaveChangesAsync();

                var userName = await context.Users
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => u.UserName)
                    .SingleAsync();

                return new ChatMessageResponseDTO
                {
                    Id = message.Id,
                    Content = message.Content,
                    SentAt = message.SentAt,
                    UserId = message.UserId,
                    UserName = userName!,
                };
            }
            catch (Exception)
            {
                return null;
            }
        }

        public async Task<IEnumerable<ChatMessageResponseDTO>> GetMessages()
        {
            var messagesFromDB = await context
                .ChatMessages
                .AsNoTracking()
                .Include(m => m.User)
                .OrderBy(m => m.SentAt)
                .Select(m => new ChatMessageResponseDTO
                {
                    Id = m.Id,
                    Content = m.Content,
                    SentAt = m.SentAt,
                    UserId = m.UserId,
                    UserName = m.User!.UserName ?? "Desconhecido",
                })
                .ToListAsync();
            return messagesFromDB;
        }

        public async Task<ChatMessage?> GetMessageById(long? id)
        {
            ChatMessage? message = await context.ChatMessages.FindAsync(id);
            return message;
        }

        public async Task DeleteMessage(ChatMessage message)
        {
            context.Remove(message);
            await context.SaveChangesAsync();
        }

        public async Task DeleteAllMessages()
        {
            await context.ChatMessages.ExecuteDeleteAsync();
        }
    }
}
    
