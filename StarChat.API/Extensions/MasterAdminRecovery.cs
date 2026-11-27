using StarChat.API.Services.Interfaces;
using System.Text;

namespace StarChat.API.Extensions
{
    /// <summary>
    /// Comando CLI de emergência para redefinir a senha do administrador principal diretamente no servidor:
    /// <c>dotnet StarChat.API.dll --reset-master-password</c>.
    /// Aceita a senha via stdin (recomendado), variável <c>STARCHAT_NEW_MASTER_PASSWORD</c>, argumento ou prompt interativo.
    /// </summary>
    public static class MasterAdminRecovery
    {
        public const string CommandFlag = "--reset-master-password";

        public static bool IsRequested(string[] args) =>
            args.Any(arg => string.Equals(arg, CommandFlag, StringComparison.OrdinalIgnoreCase));

        public static async Task<int> ExecuteAsync(string[] args, IServiceProvider services, CancellationToken cancellationToken = default)
        {
            string? newPassword = ResolvePassword(args);
            if (string.IsNullOrEmpty(newPassword))
            {
                Console.Error.WriteLine("Operação cancelada: nenhuma senha informada.");
                return 1;
            }

            var resetService = services.GetRequiredService<IPasswordResetService>();
            var result = await resetService.ResetMasterPasswordAsync(newPassword, cancellationToken);

            if (!result.Success)
            {
                Console.Error.WriteLine("Não foi possível redefinir a senha do administrador principal:");
                foreach (string error in result.Errors)
                    Console.Error.WriteLine($"- {error}");
                return 1;
            }

            Console.WriteLine($"Senha do administrador principal '{result.Data}' redefinida com sucesso. Todas as sessões anteriores foram encerradas.");
            return 0;
        }

        private static string? ResolvePassword(string[] args)
        {
            int flagIndex = Array.FindIndex(args, arg => string.Equals(arg, CommandFlag, StringComparison.OrdinalIgnoreCase));
            if (flagIndex >= 0 && flagIndex + 1 < args.Length && !args[flagIndex + 1].StartsWith("--", StringComparison.Ordinal))
                return args[flagIndex + 1];

            string? envPassword = Environment.GetEnvironmentVariable("STARCHAT_NEW_MASTER_PASSWORD");
            if (!string.IsNullOrEmpty(envPassword))
                return envPassword;

            if (Console.IsInputRedirected)
                return Console.In.ReadLine();

            Console.Write("Nova senha do administrador principal: ");
            string first = ReadMaskedLine();
            Console.Write("Confirme a nova senha: ");
            string second = ReadMaskedLine();

            if (first != second)
            {
                Console.Error.WriteLine("As senhas não conferem.");
                return null;
            }

            return first;
        }

        private static string ReadMaskedLine()
        {
            var buffer = new StringBuilder();
            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    return buffer.ToString();
                }

                if (key.Key == ConsoleKey.Backspace)
                {
                    if (buffer.Length > 0)
                        buffer.Length--;
                    continue;
                }

                if (!char.IsControl(key.KeyChar))
                    buffer.Append(key.KeyChar);
            }
        }
    }
}
