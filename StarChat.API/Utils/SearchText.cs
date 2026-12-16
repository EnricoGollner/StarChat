using System.Globalization;
using System.Text;

namespace StarChat.API.Utils
{
    /// <summary>Normaliza termos de busca para comparar sem acentos e sem maiúsculas.</summary>
    public static class SearchText
    {
        /// <summary>Nome da função SQL que remove acentos; o Postgres a cria por migração e os testes a registram no SQLite.</summary>
        public const string UnaccentFunction = "starchat_unaccent";

        /// <summary>Remove acentos (marcas diacríticas) mantendo as letras base: "Ação" vira "Acao".</summary>
        public static string RemoveAccents(string text)
        {
            string decomposed = text.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    builder.Append(c);
            return builder.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>Termo pronto para comparar com <c>lower(starchat_unaccent(coluna))</c>.</summary>
        public static string Normalize(string term) => RemoveAccents(term.Trim()).ToLowerInvariant();
    }
}
