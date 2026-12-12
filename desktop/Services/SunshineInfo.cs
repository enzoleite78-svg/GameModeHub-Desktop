// ======================================================================================================
//  ARQUIVO: Services/SunshineInfo.cs
//  O que da para saber do Sunshine (programa que transmite a tela para o Moonlight) sem senha: se esta aberto, qual monitor transmite e se alguem esta conectado. SO LEITURA do conf e do log dele.
//  Quem usa: SegundaTelaService (texto "esperando o Switch") e Views/SegundaTelaView.cs (situacao).
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>O que dá para saber do Sunshine sem senha: se está aberto, qual tela transmite e se alguém está conectado (pelo log dele). Só leitura.</summary>
    public sealed class SunshineInfo
    {
        public bool Instalado { get; private set; }
        public bool Aberto { get; private set; }
        public string Monitor { get; private set; } = "";
        public bool Conectado { get; private set; }

        public static SunshineInfo Ler()
        {
            var i = new SunshineInfo();
            try
            {
                var ps = Process.GetProcessesByName("sunshine"); i.Aberto = ps.Length > 0; foreach (var p in ps) p.Dispose();
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sunshine", "config");
                i.Instalado = i.Aberto || Directory.Exists(dir);
                var conf = Path.Combine(dir, "sunshine.conf"); var log = Path.Combine(dir, "sunshine.log");
                if (!File.Exists(log)) return i;
                string texto;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs)) texto = r.ReadToEnd();
                var id = File.Exists(conf) ? Regex.Match(File.ReadAllText(conf), @"^\s*output_name\s*=\s*(\S+)", RegexOptions.Multiline).Groups[1].Value : "";
                if (id != "")
                {
                    int p = texto.LastIndexOf("\"device_id\": \"" + id, StringComparison.OrdinalIgnoreCase);
                    if (p >= 0) i.Monitor = Regex.Match(texto.Substring(p, Math.Min(600, texto.Length - p)), "\"friendly_name\": \"(.*?)\"").Groups[1].Value;
                }
                i.Conectado = i.Aberto && texto.LastIndexOf("CLIENT CONNECTED", StringComparison.Ordinal) > texto.LastIndexOf("CLIENT DISCONNECTED", StringComparison.Ordinal);
            }
            catch (Exception ex) { Log.Warn("Sunshine: " + ex.Message); }
            return i;
        }
    }
}
