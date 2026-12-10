// ======================================================================================================
//  ARQUIVO: Core/AppInfo.cs
//  Versao e dados do app num lugar so.
//  Versao (Versao = "3.4.N"; precisa bater com <Version> do GameModeHub.csproj), Lite/Edicao (Padrao ou Lite), repositorios do GitHub (app e loja de addons).
//  Usado por: UpdateService (comparar versao), telas (rodape), servidor (/ping envia edicao e versao).
// ======================================================================================================
namespace GameModeHub.Core
{
    /// <summary>VersÃ£o e dados do app num lugar sÃ³ (antes estava espalhado como "4.0.0" em vÃ¡rios arquivos).</summary>
    public static class AppInfo
    {
        public const string Versao = "3.4.30";
#if LITE
        /// <summary>NOVO 3.4.12: ediÃ§Ã£o Lite = sem addons, loja de temas, HDR por jogo e EmuSync (build com -p:Lite=true).</summary>
        public const bool Lite = true;
        public const string Edicao = "Lite";
        /// <summary>3.4.28/3.4.29: a Lite se chama "GameModeOn" na tela (o Hub junta tudo; o On é só o de videogame). Por dentro (pasta de dados, .exe, registro, mutex) continua "GameModeHub", para atualizar por cima sem perder nada.</summary>
        public const string Nome = "GameModeOn";
#else
        public const bool Lite = false;
        public const string Edicao = "Modo Jogo";
        public const string Nome = "GameModeHub";
#endif
        /// <summary>RepositÃ³rio onde saem as releases (usado em "Verificar atualizaÃ§Ãµes").</summary>
        public const string RepoGitHub = "enzoleite78-svg/GameModeHub-Desktop";
        /// <summary>NOVO 4.3: repositÃ³rio da loja de addons (catalogo.json + arquivos .gmhaddon).</summary>
        public const string RepoAddons = "enzoleite78-svg/GameModeHub-Addons";
        public const string Criador = "e_Almeida25";
    }
}
