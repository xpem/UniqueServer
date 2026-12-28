namespace Shards.Model.Config
{
    /// <summary>Regras do apelido que mudam sem publicar código. Fica fora de Balance porque não é balanceamento.</summary>
    public class NicknameOptions
    {
        public const string SectionName = "Shards:Nickname";

        /// <summary>Termos proibidos, sem diferenciar acento nem maiúsculas (ver NicknameRules.IsBlocked).</summary>
        public List<string> BlockedTerms { get; set; } = [];
    }
}
