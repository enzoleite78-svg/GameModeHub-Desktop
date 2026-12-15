// ======================================================================================================
//  ARQUIVO: Core/Paths.cs
//  Onde ficam os dados. Normal: %APPDATA%\GameModeHub. Modo portatil: se existir a pasta "data" (ou portable.flag) ao lado do .exe, tudo fica la.
//  Pastas: wallpaper, addons, web (dados dos addons com pagina), temas. (3.4.45: saves-3ds e componentes eram da sincronizacao, que foi para o GameModeSync; as pastas antigas ficam onde estao.)
// ======================================================================================================
using System;
using System.IO;

namespace GameModeHub.Core
{
    /// <summary>
    /// Onde ficam os dados. Se existir "portable.flag" ao lado do .exe (ou a pasta "data"),
    /// tudo fica ali (pendrive). Senão usa %APPDATA%\GameModeHub (compatível com a versão 3).
    /// </summary>
    public static class Paths
    {
        public static readonly string AppDir = AppContext.BaseDirectory;
        public static readonly bool Portable =
            File.Exists(Path.Combine(AppDir, "portable.flag")) ||
            Directory.Exists(Path.Combine(AppDir, "data"));

        public static readonly string DataDir = Portable
            ? Path.Combine(AppDir, "data")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameModeHub");

        public static string ConfigFile => Path.Combine(DataDir, "config.json");
        public static string LayoutsFile => Path.Combine(DataDir, "layouts.json");
        public static string LogFile => Path.Combine(DataDir, "gamemodehub.log");
        public static string WallpaperDir => Path.Combine(DataDir, "wallpaper");
        public static string AddonsDir => Path.Combine(DataDir, "addons");      // NOVO 4.3
        public static string WebDir => Path.Combine(DataDir, "web");            // NOVO 4.3: dados das páginas web dos addons
        public static string TemasDir => Path.Combine(DataDir, "temas");        // NOVO 4.4: pacotes de temas baixados da loja de temas

        public static void Ensure()
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(WallpaperDir);
        }
    }
}
