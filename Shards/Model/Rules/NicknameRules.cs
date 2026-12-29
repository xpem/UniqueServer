using System.Globalization;
using System.Text;
using Shards.Model.DTO;
using Shards.Model.Errors;

namespace Shards.Model.Rules
{
    /// <summary>Validação do apelido, que é visto por outros jogadores (diferente do nome da mina).</summary>
    public static class NicknameRules
    {
        /// <summary>A partir deste tamanho o termo é proibido em qualquer parte; menor, só como palavra inteira (senão "cu" barraria "Cubo").</summary>
        private const int AnywhereLength = 5;

        /// <summary>Devolve o apelido normalizado, ou nulo se vazio (volta ao nome automático). Inválido lança InvalidNickname.</summary>
        public static string? Parse(string? value, IEnumerable<string> blockedTerms)
        {
            if (value is null) return null;
            if (value.Any(char.IsControl)) throw Invalid();

            // forma composta: "é" digitado como letra + acento vira um caractere só, para contar e comparar igual
            string name;
            try { name = string.Join(' ', value.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); }
            catch (ArgumentException) { throw Invalid(); }

            if (name.Length == 0) return null;
            if (name.Length is < PlayerDTO.NicknameMinLength or > PlayerDTO.NicknameMaxLength) throw Invalid();
            if (!name.All(IsAllowed) || !name.Any(char.IsLetterOrDigit)) throw Invalid();
            if (ImitatesAutomaticName(name) || IsBlocked(name, blockedTerms)) throw Invalid();

            return name;
        }

        public static string KeyOf(string nickname) => nickname.ToUpperInvariant();

        // só o alfabeto latino: letras parecidas de outros alfabetos serviriam para imitar o apelido de alguém
        private static bool IsAllowed(char c) => c is ' ' or '-' or '\'' || char.IsAsciiDigit(c) || (char.IsLetter(c) && c <= '\u024F');

        /// <summary>Começa com a palavra "Mineiro"; "Mineirinho" pode.</summary>
        private static bool ImitatesAutomaticName(string name)
        {
            string plain = Plain(name);
            string prefix = Plain(PlayerDTO.AutomaticNamePrefix);
            plain = plain.TrimStart(' ');
            return plain.StartsWith(prefix, StringComparison.Ordinal) && (plain.Length == prefix.Length || !char.IsLetter(plain[prefix.Length]));
        }

        private static bool IsBlocked(string name, IEnumerable<string> blockedTerms)
        {
            string[] words = Plain(name).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string joined = string.Concat(words);

            return blockedTerms
                .Select(t => Plain(t).Replace(" ", ""))
                .Where(t => t.Length > 0)
                .Any(t => joined == t || words.Contains(t) || (t.Length >= AnywhereLength && joined.Contains(t, StringComparison.Ordinal)));
        }

        /// <summary>Minúsculas, sem acento, com hífen e apóstrofo virando espaço.</summary>
        private static string Plain(string text) => string.Concat(text
            .Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' '));

        private static ShardsException Invalid() => new(ShardsErrorCode.InvalidNickname);
    }
}
