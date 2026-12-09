// ======================================================================================================
//  ARQUIVO: Services/UpdateService.cs
//  ATUALIZADOR: Verificar (consulta a ultima release no GitHub; compara tag e versao com Comparavel: 3.4.N e 4.N.0 sao iguais), BaixarAsync (confere SHA-256), IniciarTroca/AplicarTroca.
//  A troca abre o .exe novo com --aplicar-atualizacao <pid> <destino> <versao>: espera o app fechar, guarda backup em backup-atualizacao\, copia e reabre com --reaberto.
//  Teste sem versao nova: variavel GMH_VERSAO_TESTE. O Smart App Control pode bloquear o .exe novo (sem assinatura digital): o app avisa; nunca contornar.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>
    /// Atualização pelo GitHub (botão "Verificar agora" em Geral → Atualizações).
    ///
    /// COMO AS VERSÕES FUNCIONAM (importante para quem publica):
    /// • O app se chama 3.4.N (1.0 = .bat, 2.0 = Python, 3.x = este app).
    /// • A TAG da release é sempre v4.N.0 (4.N = 3.4.N). Isso é de propósito: as versões antigas do app
    ///   (4.3 … 4.8, que ainda usavam a numeração 4.x) comparam a tag com a versão delas; com "v4.N.0" elas
    ///   enxergam a release como mais nova e conseguem avisar. Exemplo: 3.4.14 → tag v4.14.0.
    /// • Cada release traz GameModeHub.exe (Padrão), GameModeHub-Lite.exe, GameModeHub.apk e SHA256SUMS.txt.
    ///
    /// Versões novas baixam o arquivo da própria edição, conferem o SHA-256 e trocam o .exe sozinhas
    /// (com backup). Versões antigas só abrem a página da release.
    /// </summary>
    public static class UpdateService
    {
        public class Resultado
        {
            public bool Ok { get; set; }
            public bool TemNova { get; set; }
            public string Versao { get; set; } = "";       // para mostrar (ex.: 3.4.14)
            public string Url { get; set; } = "";          // página da release
            public string Erro { get; set; } = "";
            public string ArquivoUrl { get; set; } = "";   // download do .exe da edição atual
            public string ArquivoNome { get; set; } = "";
            public string Sha256 { get; set; } = "";
            public long Tamanho { get; set; }
            public bool PodeInstalar => TemNova && ArquivoUrl.Length > 0 && Sha256.Length == 64;
        }

        /// <summary>Versão usada na comparação. GMH_VERSAO_TESTE existe só para testar a atualização sem esperar uma versão nova.</summary>
        public static string VersaoAtual => Environment.GetEnvironmentVariable("GMH_VERSAO_TESTE") is { Length: > 0 } t ? t : AppInfo.Versao;

        public static string NomeDoArquivo => AppInfo.Lite ? "GameModeHub-Lite.exe" : "GameModeHub.exe";

        public static async Task<Resultado> Verificar()
        {
            try
            {
                using var http = Cliente(TimeSpan.FromSeconds(10));
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                var json = await http.GetStringAsync($"https://api.github.com/repos/{AppInfo.RepoGitHub}/releases/latest");
                using var doc = JsonDocument.Parse(json);
                var raiz = doc.RootElement;
                var tag = raiz.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
                var url = raiz.TryGetProperty("html_url", out var h) ? h.GetString() : null;
                url ??= $"https://github.com/{AppInfo.RepoGitHub}/releases/latest";
                var nova = Comparavel(tag); var atual = Comparavel(VersaoAtual);
                var r = new Resultado { Ok = true, TemNova = nova != null && atual != null && nova > atual, Versao = Bonita(tag), Url = url };
                if (r.TemNova && raiz.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    string somas = "";
                    foreach (var a in assets.EnumerateArray())
                    {
                        var nome = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        var link = a.TryGetProperty("browser_download_url", out var l) ? l.GetString() ?? "" : "";
                        if (nome == "SHA256SUMS.txt") somas = link;
                        if (!nome.Equals(NomeDoArquivo, StringComparison.OrdinalIgnoreCase)) continue;
                        r.ArquivoNome = nome; r.ArquivoUrl = link;
                        r.Tamanho = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sz) ? sz : 0;
                        if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String && (d.GetString() ?? "").StartsWith("sha256:"))
                            r.Sha256 = d.GetString().Substring(7).ToLowerInvariant();
                    }
                    // sem "digest" na API? usa o SHA256SUMS.txt da própria release
                    if (r.ArquivoUrl.Length > 0 && r.Sha256.Length != 64 && somas.StartsWith("https://github.com/" + AppInfo.RepoGitHub + "/"))
                    {
                        var txt = await http.GetStringAsync(somas);
                        var m = Regex.Match(txt, @"(?im)^([0-9a-f]{64})\s+\*?" + Regex.Escape(r.ArquivoNome) + @"\s*$");
                        if (m.Success) r.Sha256 = m.Groups[1].Value.ToLowerInvariant();
                    }
                    if (!r.ArquivoUrl.StartsWith($"https://github.com/{AppInfo.RepoGitHub}/releases/download/", StringComparison.Ordinal)) { r.ArquivoUrl = ""; r.Sha256 = ""; }
                }
                return r;
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new Resultado { Ok = true, TemNova = false, Erro = "Ainda não há versões publicadas." };
            }
            catch (Exception ex)
            {
                Log.Warn("Verificar atualização: " + ex.Message);
                return new Resultado { Ok = false, Erro = "Sem conexão com o GitHub agora." };
            }
        }

        private static HttpClient Cliente(TimeSpan limite)
        {
            var http = new HttpClient { Timeout = limite };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("GameModeHub/" + AppInfo.Versao);
            return http;
        }

        /// <summary>Tag ou versão do app → número comparável. 3.4.N e 4.N.0 viram a mesma coisa (4.N.0); o resto fica como está.</summary>
        internal static Version Comparavel(string s)
        {
            var m = Regex.Match((s ?? "").Trim().TrimStart('v', 'V'), @"^(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            int P(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            int a = P(1), b = P(2), c = P(3);
            return a == 3 && b == 4 ? new Version(4, c, 0) : new Version(a, b, c);
        }

        /// <summary>v4.14.0 → 3.4.14 (o que aparece para o usuário).</summary>
        internal static string Bonita(string tag)
        {
            var v = Comparavel(tag);
            if (v == null) return (tag ?? "").TrimStart('v', 'V');
            return v.Major == 4 ? $"3.4.{v.Minor}" : $"{v.Major}.{v.Minor}.{v.Build}";
        }

        // ================= BAIXAR E TROCAR =================
        public static string PastaTemporaria => Path.Combine(Path.GetTempPath(), "GameModeHub-update");

        /// <summary>Baixa o .exe novo para a pasta temporária e confere o SHA-256. Devolve o caminho do arquivo conferido.</summary>
        public static async Task<string> BaixarAsync(Resultado r, IProgress<int> progresso, CancellationToken ct)
        {
            if (!r.PodeInstalar) throw new InvalidOperationException("esta versão não traz o arquivo da sua edição com hash conferível");
            Directory.CreateDirectory(PastaTemporaria);
            var destino = Path.Combine(PastaTemporaria, $"{Guid.NewGuid():N}-{r.ArquivoNome}");
            try
            {
                using var http = Cliente(TimeSpan.FromMinutes(15));
                using var resp = await http.GetAsync(r.ArquivoUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? r.Tamanho;
                if (total > 400L * 1024 * 1024) throw new InvalidDataException("o arquivo é maior do que o esperado");
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var entrada = await resp.Content.ReadAsStreamAsync(ct))
                await using (var saida = new FileStream(destino, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    var buf = new byte[81920]; long lido = 0; int n;
                    while ((n = await entrada.ReadAsync(buf, ct)) > 0)
                    {
                        lido += n;
                        if (lido > 400L * 1024 * 1024) throw new InvalidDataException("o arquivo é maior do que o esperado");
                        sha.AppendData(buf, 0, n);
                        await saida.WriteAsync(buf.AsMemory(0, n), ct);
                        if (total > 0) progresso?.Report((int)Math.Min(100, lido * 100 / total));
                    }
                }
                var hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (hash != r.Sha256) throw new InvalidDataException("o arquivo baixado não confere com o esperado (pode estar corrompido). Nada foi trocado.");
                return destino;
            }
            catch { try { File.Delete(destino); } catch { } throw; }
        }

        /// <summary>
        /// Abre o .exe novo (da pasta temporária) em modo "trocar": ele espera este app fechar, guarda o antigo
        /// em "backup-atualizacao", copia o novo no lugar e abre de novo. Depois o app que chamou deve fechar.
        /// </summary>
        public static void IniciarTroca(string novoExe)
        {
            var atual = Environment.ProcessPath;
            var psi = new ProcessStartInfo(novoExe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(novoExe) };
            psi.ArgumentList.Add("--aplicar-atualizacao");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            psi.ArgumentList.Add(atual);
            psi.ArgumentList.Add(AppInfo.Versao);
            Process.Start(psi)?.Dispose();
        }

        /// <summary>Roda DENTRO do .exe novo (argumento --aplicar-atualizacao). Devolve uma mensagem de erro, ou null se deu certo.</summary>
        public static string AplicarTroca(string[] args)
        {
            string destino = "", versaoAntiga = "";
            try
            {
                int i = Array.IndexOf(args, "--aplicar-atualizacao");
                int pid = int.Parse(args[i + 1]); destino = args[i + 2]; versaoAntiga = args.Length > i + 3 ? args[i + 3] : "antiga";
                var eu = Environment.ProcessPath;
                if (string.IsNullOrEmpty(destino) || !destino.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(destino))
                    return "não achei o programa que deveria ser trocado";
                if (string.Equals(Path.GetFullPath(eu), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) return "origem e destino iguais";

                try { using var p = Process.GetProcessById(pid); p.WaitForExit(60000); } catch { /* já fechou */ }

                var pasta = Path.Combine(Path.GetDirectoryName(destino), "backup-atualizacao");
                Directory.CreateDirectory(pasta);
                var backup = Path.Combine(pasta, $"{Path.GetFileNameWithoutExtension(destino)}-{versaoAntiga}.exe");
                File.Copy(destino, backup, true);

                Exception ultimo = null;
                for (int t = 0; t < 30; t++)   // o Windows pode demorar um pouco para soltar o arquivo
                {
                    try { File.Copy(eu, destino, true); ultimo = null; break; }
                    catch (Exception ex) { ultimo = ex; Thread.Sleep(500); }
                }
                if (ultimo != null)
                {
                    try { File.Copy(backup, destino, true); } catch { }
                    return "não consegui trocar o arquivo: " + ultimo.Message;
                }
                Log.Info($"Atualização aplicada: {versaoAntiga} → {AppInfo.Versao} em {destino}");
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally
            {
                // abre o app (novo, se deu certo; o antigo, se falhou) esperando a instância antiga liberar o mutex
                try { if (File.Exists(destino)) Process.Start(new ProcessStartInfo(destino, "--reaberto") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(destino) })?.Dispose(); } catch { }
            }
        }

        /// <summary>Apaga downloads antigos da pasta temporária (chamado ao abrir o app).</summary>
        public static void LimparTemporarios()
        {
            try { if (Directory.Exists(PastaTemporaria)) Directory.Delete(PastaTemporaria, true); } catch { }
        }
    }
}
