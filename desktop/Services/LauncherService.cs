// ======================================================================================================
//  ARQUIVO: Services/LauncherService.cs
//  Tabela de launchers de jogos (Steam Big Picture, Playnite tela cheia, etc.): como achar, URL/argumentos para abrir e se fecha ao restaurar o desktop. Normalizar converte nomes antigos salvos no config.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameModeHub.Core;
using Microsoft.Win32;

namespace GameModeHub.Services
{
    /// <summary>
    /// Acha e abre os launchers sem caminhos fixos.
    /// NOVO 3.4.16: Playnite (tela cheia e janela), Xbox, Epic, GOG, EA, Ubisoft, Battle.net, Big Box, ES-DE, Heroic, Moonlight e Kodi.
    /// </summary>
    public static class LauncherService
    {
        private sealed record Launcher(string Nome, Func<string> Achar, string Abrir = null, string Argumentos = null, string FecharAoRestaurar = null);

        private static string Env(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        private static string PF => Env(Environment.SpecialFolder.ProgramFiles);
        private static string PF86 => Env(Environment.SpecialFolder.ProgramFilesX86);
        private static string Local => Env(Environment.SpecialFolder.LocalApplicationData);
        private static string Perfil => Env(Environment.SpecialFolder.UserProfile);

        private static string Primeiro(params string[] caminhos) => caminhos.FirstOrDefault(c => !string.IsNullOrEmpty(c) && File.Exists(c));

        private static string DoRegistro(string chave, string valor, string arquivo = "")
        {
            try
            {
                foreach (var raiz in new[] { Registry.LocalMachine, Registry.CurrentUser })
                {
                    using var k = raiz.OpenSubKey(chave);
                    if (k?.GetValue(valor) is string s && s.Length > 0)
                    {
                        var c = arquivo.Length > 0 ? Path.Combine(s, arquivo) : s;
                        if (File.Exists(c)) return c;
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Protocolo registrado no Windows (ex.: xbox:, com.epicgames.launcher:).</summary>
        private static string Protocolo(string nome)
        {
            try { using var k = Registry.ClassesRoot.OpenSubKey(nome); return k?.GetValue("URL Protocol") != null ? nome + ":" : null; }
            catch { return null; }
        }

        private static readonly Launcher[] Lista =
        {
            new("Steam Big Picture", () => AcharSteam(), "steam://open/bigpicture"),
            new("Steam", () => AcharSteam(), "steam://open/main"),
            new("Playnite Tela Cheia", () => AcharPlaynite(), FecharAoRestaurar: "Playnite.FullscreenApp"),
            new("Playnite (janela)", () => Primeiro(Path.Combine(Local, "Playnite", "Playnite.DesktopApp.exe"), Path.Combine(PF, "Playnite", "Playnite.DesktopApp.exe"))),
            new("Xbox", () => Protocolo("xbox"), "xbox:"),
            new("Epic Games", () => Protocolo("com.epicgames.launcher"), "com.epicgames.launcher:"),
            new("GOG Galaxy", () => DoRegistro(@"SOFTWARE\WOW6432Node\GOG.com\GalaxyClient\paths", "client", "GalaxyClient.exe") ?? Primeiro(Path.Combine(PF86, "GOG Galaxy", "GalaxyClient.exe"))),
            new("EA app", () => DoRegistro(@"SOFTWARE\WOW6432Node\Electronic Arts\EA Desktop", "LauncherAppPath") ?? Primeiro(Path.Combine(PF, "Electronic Arts", "EA Desktop", "EA Desktop", "EALauncher.exe"))),
            new("Ubisoft Connect", () => DoRegistro(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher", "InstallDir", "UbisoftConnect.exe") ?? Primeiro(Path.Combine(PF86, "Ubisoft", "Ubisoft Game Launcher", "UbisoftConnect.exe"))),
            new("Battle.net", () => Primeiro(Path.Combine(PF86, "Battle.net", "Battle.net Launcher.exe"), Path.Combine(PF, "Battle.net", "Battle.net Launcher.exe"))),
            new("LaunchBox Big Box", () => Primeiro(Path.Combine(Perfil, "LaunchBox", "BigBox.exe"), @"C:\LaunchBox\BigBox.exe", @"D:\LaunchBox\BigBox.exe", Path.Combine(PF, "LaunchBox", "BigBox.exe")), FecharAoRestaurar: "BigBox"),
            new("ES-DE (EmulationStation)", () => Primeiro(Path.Combine(PF, "ES-DE", "ES-DE.exe"), Path.Combine(Local, "Programs", "ES-DE", "ES-DE.exe"), Path.Combine(PF, "EmulationStation-DE", "EmulationStation.exe")), FecharAoRestaurar: "ES-DE"),
            new("RetroArch", () => AcharRetroArch()),
            new("Heroic", () => Primeiro(Path.Combine(Local, "Programs", "heroic", "Heroic.exe"), Path.Combine(PF, "Heroic", "Heroic.exe"))),
            new("Moonlight", () => Primeiro(Path.Combine(PF, "Moonlight Game Streaming", "Moonlight.exe"), Path.Combine(PF86, "Moonlight Game Streaming", "Moonlight.exe"))),
            new("Kodi (tela cheia)", () => Primeiro(Path.Combine(PF, "Kodi", "kodi.exe"), Path.Combine(PF86, "Kodi", "kodi.exe")), Argumentos: "-fs", FecharAoRestaurar: "kodi"),
        };

        public static readonly string[] Opcoes = new[] { "Nenhum" }.Concat(Lista.Select(l => l.Nome)).Append("Outro...").ToArray();

        /// <summary>Nomes antigos gravados no config ("Playnite" abria a tela cheia).</summary>
        public static string Normalizar(string launcher) => launcher == "Playnite" ? "Playnite Tela Cheia" : launcher ?? "Nenhum";

        private static Launcher Achado(string nome) => Lista.FirstOrDefault(l => l.Nome == Normalizar(nome));

        public static string AcharSteam()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                var p = k?.GetValue("SteamPath") as string;
                if (!string.IsNullOrEmpty(p)) { var exe = Path.Combine(p, "steam.exe"); if (File.Exists(exe)) return Path.GetFullPath(exe); }
            }
            catch { }
            return null;
        }

        private static string AcharPlaynite() =>
            Primeiro(Path.Combine(Local, "Playnite", "Playnite.FullscreenApp.exe"), Path.Combine(PF, "Playnite", "Playnite.FullscreenApp.exe"));

        private static string AcharRetroArch() =>
            Primeiro(Path.Combine(PF, "RetroArch", "retroarch.exe"), Path.Combine(PF, "RetroArch-Win64", "retroarch.exe"),
                     Path.Combine(Local, "RetroArch", "retroarch.exe"), @"C:\RetroArch-Win64\retroarch.exe", @"C:\RetroArch\retroarch.exe");

        /// <summary>Mostra o que foi detectado ("Detectado" no editor do modo).</summary>
        public static string Detectado(string launcher) => Achado(launcher)?.Achar();

        /// <summary>Nome do processo a fechar quando o desktop é restaurado (null = não fecha). Só interfaces de tela cheia.</summary>
        public static string ProcessoParaFechar(string launcher) => Achado(launcher)?.FecharAoRestaurar;

        public static bool Abrir(ModoModel m)
        {
            try
            {
                if (m.Launcher == "Outro...")
                {
                    if (string.IsNullOrWhiteSpace(m.LauncherCaminho) || !File.Exists(m.LauncherCaminho)) return false;
                    ProcessService.Abrir(m.LauncherCaminho); return true;
                }
                var l = Achado(m.Launcher);
                if (l == null) return true;
                var onde = l.Achar();
                if (onde == null) return false;
                if (l.Argumentos != null)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(onde, l.Argumentos) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(onde) })?.Dispose();
                else ProcessService.Abrir(l.Abrir ?? onde);
                return true;
            }
            catch (Exception ex) { Log.Error("Abrir launcher", ex); return false; }
        }

        /// <summary>Texto curto para o cartão do modo.</summary>
        public static string Descricao(ModoModel m)
        {
            if (m.Launcher == "Outro...")
                return string.IsNullOrWhiteSpace(m.LauncherCaminho) ? "programa não escolhido" : Path.GetFileNameWithoutExtension(m.LauncherCaminho);
            return Normalizar(m.Launcher);
        }
    }
}