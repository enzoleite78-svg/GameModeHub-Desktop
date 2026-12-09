// ======================================================================================================
//  ARQUIVO: Services/LimpezaService.cs
//  Addon Limpeza: baixa o BleachBit portatil (hash SHA-256 fixo no codigo), executa so uma lista FECHADA de opcoes e mede o que seria liberado. Antes de cada execucao protege %TEMP%\.net (arquivos do proprio app) com whitelist.
//  Teste sem mexer no PC: GMH_LIMPEZA_TESTE=<zip>; nos testes use so "Analisar". Tela: Views/LimpezaPainel.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public sealed record OpcaoLimpeza(string Id, string Grupo, string Nome, bool Padrao, string Aviso = "");

    /// <summary>
    /// NOVO 4.8: addon "Limpeza" — usa o BleachBit (código aberto, GPL-3.0) por dentro do GameModeHub.
    /// Baixa o pacote portátil OFICIAL (hash fixo conferido) e roda só o programa de console dele,
    /// apenas com as opções da lista abaixo (nada de senhas, apagar espaço livre ou reiniciar o Explorer).
    /// </summary>
    public static class LimpezaService
    {
        public const string IdAddon = "gmh.limpeza";
        public const string Versao = "6.0.6";
        private const string Url = "https://github.com/bleachbit/bleachbit/releases/download/v6.0.6/BleachBit-6.0.6-portable.zip";
        private const string Sha256 = "285a53c01f95cf859250c1b612f27c2ff1247c5af53eb8e8c6744b374f1ed19e";
        public const int TamanhoMB = 20;

        public static readonly OpcaoLimpeza[] Opcoes =
        {
            new("system.tmp", "Windows", "Arquivos temporários", true),
            new("system.dns_cache", "Windows", "Cache de endereços da internet (DNS)", true),
            new("system.logs", "Windows", "Registros antigos (logs)", false),
            new("system.memory_dump", "Windows", "Arquivos de tela azul (despejo de memória)", false),
            new("system.clipboard", "Windows", "Área de transferência (o que você copiou)", false),
            new("system.recycle_bin", "Windows", "Lixeira (todos os discos)", false, "Apaga DE VEZ tudo que está na Lixeira."),
            new("windows_media_player.cache", "Windows", "Cache do Windows Media Player", false),

            new("google_chrome.cache", "Navegadores", "Google Chrome — cache", true),
            new("microsoft_edge.cache", "Navegadores", "Microsoft Edge — cache", true),
            new("firefox.cache", "Navegadores", "Firefox — cache", true),
            new("brave.cache", "Navegadores", "Brave — cache", true),
            new("opera.cache", "Navegadores", "Opera — cache", true),
            new("vivaldi.cache", "Navegadores", "Vivaldi — cache", true),
            new("google_chrome.history", "Navegadores", "Google Chrome — histórico", false, "Apaga o histórico de navegação."),
            new("microsoft_edge.history", "Navegadores", "Microsoft Edge — histórico", false, "Apaga o histórico de navegação."),
            new("google_chrome.cookies", "Navegadores", "Google Chrome — cookies", false, "Você vai precisar entrar nos sites de novo."),
            new("microsoft_edge.cookies", "Navegadores", "Microsoft Edge — cookies", false, "Você vai precisar entrar nos sites de novo."),

            new("discord.cache", "Programas", "Discord — cache", true),
            new("slack.cache", "Programas", "Slack — cache", false),
            new("zoom.cache", "Programas", "Zoom — cache", false),
            new("vscode.cache", "Programas", "VS Code — cache", false),
            new("java.cache", "Programas", "Java — cache", false),
            new("winrar.temp", "Programas", "WinRAR — temporários", false),
        };

        private static string Raiz => Path.Combine(Paths.DataDir, "componentes", IdAddon);
        private static string Pasta => Path.Combine(Raiz, Sha256.Substring(0, 12));
        private static string Programa => Path.Combine(Pasta, "BleachBit-Portable", "bleachbit_console.exe");
        public static bool Pronto => File.Exists(Path.Combine(Pasta, ".pronto")) && File.Exists(Programa);

        public static async Task BaixarAsync(IProgress<int> progresso, CancellationToken ct)
        {
            Directory.CreateDirectory(Raiz);
            var zip = Path.Combine(Raiz, ".baixando-" + Guid.NewGuid().ToString("N") + ".zip");
            var tmp = Path.Combine(Raiz, ".tmp-" + Guid.NewGuid().ToString("N"));
            try
            {
                // GMH_LIMPEZA_TESTE=<caminho do zip>: só para testes locais; o hash continua sendo conferido.
                var teste = Environment.GetEnvironmentVariable("GMH_LIMPEZA_TESTE");
                if (!string.IsNullOrWhiteSpace(teste) && File.Exists(teste)) File.Copy(teste, zip, true);
                else
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("GameModeHub/" + AppInfo.Versao);
                    using var resp = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct);
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? TamanhoMB * 1048576L, lido = 0;
                    await using var entrada = await resp.Content.ReadAsStreamAsync(ct);
                    await using var saida = new FileStream(zip, FileMode.Create, FileAccess.Write);
                    var buf = new byte[81920]; int n;
                    while ((n = await entrada.ReadAsync(buf, ct)) > 0)
                    {
                        lido += n;
                        if (lido > 80L * 1048576) throw new InvalidDataException("o pacote é maior do que o esperado");
                        await saida.WriteAsync(buf.AsMemory(0, n), ct);
                        progresso?.Report((int)Math.Min(100, lido * 100 / Math.Max(1, total)));
                    }
                }
                await Task.Run(() =>
                {
                    string hash;
                    using (var f = File.OpenRead(zip)) hash = Convert.ToHexString(SHA256.HashData(f));
                    if (!hash.Equals(Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("o arquivo baixado não confere com o esperado. Nada foi instalado.");
                    ZipFile.ExtractToDirectory(zip, tmp);   // o .NET recusa caminhos que saem da pasta
                    var ini = Path.Combine(tmp, "BleachBit-Portable", "BleachBit.ini");
                    // desliga a checagem de atualização do BleachBit (a versão é controlada pelo GameModeHub)
                    if (File.Exists(ini))
                        File.WriteAllText(ini, File.ReadAllText(ini).Replace("check_online_updates = True", "check_online_updates = False"));
                    else File.WriteAllText(ini, "[bleachbit]\r\ncheck_online_updates = False\r\n[Portable]\r\n");
                    File.WriteAllText(Path.Combine(tmp, ".pronto"), Versao);
                    if (Directory.Exists(Pasta)) Directory.Delete(Pasta, true);
                    Directory.Move(tmp, Pasta);
                }, ct);
                Log.Info("BleachBit instalado em " + Pasta);
            }
            finally
            {
                try { File.Delete(zip); } catch { }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }

        /// <summary>
        /// Analisa (limpar = false, não apaga nada) ou limpa UMA opção. Devolve os bytes encontrados/liberados.
        /// </summary>
        public static async Task<long> ExecutarAsync(string opcao, bool limpar, CancellationToken ct)
        {
            if (!Opcoes.Any(o => o.Id == opcao)) throw new ArgumentException("opção de limpeza desconhecida: " + opcao);
            if (!Pronto) throw new InvalidOperationException("o BleachBit ainda não foi baixado");
            ProtegerArquivosDoApp();
            var psi = new ProcessStartInfo(Programa)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(Programa)
            };
            psi.ArgumentList.Add(limpar ? "--clean" : "--preview");
            psi.ArgumentList.Add("--no-uac");
            psi.ArgumentList.Add(opcao);
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("não consegui abrir o BleachBit");

            // a saída pode ter dezenas de milhares de linhas: guarda só o fim (onde está o resumo)
            var fim = new Queue<string>();
            var erros = p.StandardError.ReadToEndAsync(ct);
            try
            {
                string linha;
                while ((linha = await p.StandardOutput.ReadLineAsync(ct)) != null)
                {
                    fim.Enqueue(linha);
                    if (fim.Count > 8) fim.Dequeue();
                }
                await p.WaitForExitAsync(ct);
                await erros;
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                throw;
            }
            return LerTamanho(fim);
        }

        /// <summary>
        /// CORREÇÃO 3.4.18: "Arquivos temporários" apagava também as bibliotecas que o próprio GameModeHub (e outros
        /// programas .NET de um .exe só) extraem em %TEMP%\.net e usam enquanto estão abertos ("Dll was not found").
        /// Antes de cada execução, grava no BleachBit.ini a lista de pastas que ele nunca pode tocar.
        /// </summary>
        private static void ProtegerArquivosDoApp()
        {
            var ini = Path.Combine(Path.GetDirectoryName(Programa), "BleachBit.ini");
            var temp = Path.GetFullPath(Path.GetTempPath());
            var proteger = new[] { Path.Combine(temp, ".net"), UpdateService.PastaTemporaria };

            var linhas = new List<string>();
            bool dentro = false;   // tira a seção antiga, se houver
            foreach (var l in File.Exists(ini) ? File.ReadAllLines(ini) : new[] { "[bleachbit]", "check_online_updates = False", "", "[Portable]" })
            {
                if (l.StartsWith("[")) dentro = l.Trim().Equals("[whitelist/paths]", StringComparison.OrdinalIgnoreCase);
                if (!dentro) linhas.Add(l);
            }
            while (linhas.Count > 0 && linhas[^1].Trim().Length == 0) linhas.RemoveAt(linhas.Count - 1);
            linhas.Add("");
            linhas.Add("[whitelist/paths]");
            for (int i = 0; i < proteger.Length; i++)
            {
                linhas.Add($"{i}_type = folder");
                linhas.Add($"{i}_path = {proteger[i]}");
            }
            // se não der para gravar, a limpeza NÃO roda (melhor falhar do que apagar o que está em uso)
            File.WriteAllLines(ini, linhas, new UTF8Encoding(false));
        }

        /// <summary>Lê o "Espaço em disco …: 1.49GB" do resumo (o texto muda com o idioma; o número e a unidade, não).</summary>
        internal static long LerTamanho(IEnumerable<string> linhas)
        {
            foreach (var l in linhas.Reverse())
            {
                if (l.Contains('\\')) continue;
                var m = Regex.Match(l, @":\s*([\d.,]+)\s*([kKMGT]?)i?B\s*$");
                if (!m.Success) continue;
                if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
                double fator = m.Groups[2].Value.ToUpperInvariant() switch { "K" => 1e3, "M" => 1e6, "G" => 1e9, "T" => 1e12, _ => 1 };
                return (long)(v * fator);
            }
            return 0;
        }

        public static string Tamanho(long b) =>
            b >= 1_000_000_000 ? $"{b / 1e9:0.00} GB" : b >= 1_000_000 ? $"{b / 1e6:0.0} MB" : b >= 1000 ? $"{b / 1e3:0} kB" : b + " B";

        public static void Remover()
        {
            try { if (Directory.Exists(Raiz)) Directory.Delete(Raiz, true); }
            catch (Exception ex) { Log.Warn("Remover BleachBit: " + ex.Message); }
        }
    }
}
