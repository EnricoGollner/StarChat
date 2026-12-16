using Microsoft.Data.Sqlite;
using StarChat.API.Utils;

namespace StarChat.Tests
{
    /// <summary>Registra no SQLite as funções que o Postgres recebe por migração.</summary>
    public static class SqliteTestFunctions
    {
        /// <summary>Registra <c>starchat_unaccent</c>, usada pela busca de mensagens. Chame depois de abrir a conexão.</summary>
        public static SqliteConnection AddStarChatFunctions(this SqliteConnection connection)
        {
            connection.CreateFunction(SearchText.UnaccentFunction, (string? text) => text is null ? null : SearchText.RemoveAccents(text), isDeterministic: true);
            return connection;
        }
    }
}
