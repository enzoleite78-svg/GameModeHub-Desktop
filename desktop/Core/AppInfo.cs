namespace GameModeHub.Core
{
    /// <summary>Versão e dados do app num lugar só (antes estava espalhado como "4.0.0" em vários arquivos).</summary>
    public static class AppInfo
    {
        public const string Versao = "3.4.22";
#if LITE
        /// <summary>NOVO 3.4.12: edição Lite = sem addons, loja de temas, HDR por jogo e EmuSync (build com -p:Lite=true).</summary>
        public const bool Lite = true;
        public const string Edicao = "Lite";
#else
        public const bool Lite = false;
        public const string Edicao = "Modo Jogo";
#endif
        public const string Nome = "GameModeHub";
        /// <summary>Repositório onde saem as releases (usado em "Verificar atualizações").</summary>
        public const string RepoGitHub = "enzoleite78-svg/GameModeHub-Desktop";
        /// <summary>NOVO 4.3: repositório da loja de addons (catalogo.json + arquivos .gmhaddon).</summary>
        public const string RepoAddons = "enzoleite78-svg/GameModeHub-Addons";
        public const string Criador = "e_Almeida25";
    }
}
