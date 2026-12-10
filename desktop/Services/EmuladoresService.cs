// ======================================================================================================
//  ARQUIVO: Services/EmuladoresService.cs
//  ABA EMULADORES (3.4.26): acha as pastas de save dos emuladores famosos neste PC e liga cada uma a um jogo do EmuSync.
//  - Catalogo: Recursos/emuladores.json (dentro do .exe). Pode vir uma versao mais nova da loja (emuladores/emuladores.json,
//    so vale com assinatura oficial) e qualquer pessoa pode acrescentar emuladores em <dados>\emuladores-extra.json (a "ponte").
//  - Fala com o motor do EmuSync SO pela API local (localhost:5353): POST /Game cria, PUT /Game/{id} junta. O PUT substitui o
//    objeto inteiro, entao sempre le o jogo antes (GET /Game/{id}) e mantem as pastas dos outros aparelhos. Formato na nuvem
//    nao muda: Steam Deck, Linux e celular continuam funcionando sem versao nova.
//  - Antes de ligar: confere o conteudo (arquivos em branco = recusa juntar com nuvem cheia) e faz copia em <dados>\backups-emuladores.
//  Tela: Views/EmuladoresView.cs. Testes: GMH_EMUSYNC_TESTE=http://localhost:<porta> (API falsa). So na edicao Padrao.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class EmuladoresService
    {
        // ================= CATÁLOGO =================
        public sealed class Catalogo
        {
            public int Formato { get; set; }
            public int Versao { get; set; }
            public List<Emulador> Emuladores { get; set; } = new();
        }

        public sealed class Emulador
        {
            public string Id { get; set; }
            public string Nome { get; set; }
            public string Console { get; set; }
            public string Icone { get; set; }
            public string Site { get; set; }
            /// <summary>Arquivo de configuração dentro da base que diz onde ficam os saves (só RetroArch hoje).</summary>
            public string Config { get; set; }
            public List<string> Bases { get; set; } = new();
            public List<Item> Itens { get; set; } = new();
            public List<string> Tutorial { get; set; } = new();
            /// <summary>"app", "loja" ou "extra" (arquivo da pessoa). Não vem do JSON.</summary>
            [JsonIgnore] public string Origem { get; set; } = "app";
        }

        public sealed class Item
        {
            public string Id { get; set; }
            public string Nome { get; set; }
            public List<string> Sub { get; set; } = new();
            public string ChaveConfig { get; set; }
            public string Parecido { get; set; }
            [JsonIgnore] public Regex Rx { get; set; }
        }

        public static string ArquivoExtra => Path.Combine(Paths.DataDir, "emuladores-extra.json");
        static string ArquivoLoja => Path.Combine(Paths.DataDir, "emuladores-loja.json");
        static string ArquivoEscolhas => Path.Combine(Paths.DataDir, "emuladores-pastas.json");
        public static string PastaBackups => Path.Combine(Paths.DataDir, "backups-emuladores");

        static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        static readonly Regex RxId = new("^[a-z0-9][a-z0-9-]{0,39}$");

        /// <summary>Catálogo do app (ou o da loja, se mais novo e assinado) + os emuladores do arquivo extra.</summary>
        public static List<Emulador> Carregar()
        {
            var app = LerEmbutido();
            var baseCat = app;
            try
            {
                // versão da loja guardada da última vez: só vale se a assinatura conferir e for mais nova
                if (File.Exists(ArquivoLoja) && File.Exists(ArquivoLoja + ".sig"))
                {
                    var bytes = File.ReadAllBytes(ArquivoLoja);
                    if (AddonService.VerificarAssinatura(bytes, File.ReadAllText(ArquivoLoja + ".sig")))
                    {
                        var loja = Ler(Encoding.UTF8.GetString(bytes));
                        if (loja != null && loja.Versao > app.Versao) { baseCat = loja; foreach (var e in loja.Emuladores) e.Origem = "loja"; }
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Emuladores: catálogo da loja ignorado (" + ex.Message + ")"); }

            var lista = Limpar(baseCat.Emuladores);
            try
            {
                if (File.Exists(ArquivoExtra))
                {
                    var extra = Ler(File.ReadAllText(ArquivoExtra));
                    foreach (var e in Limpar(extra?.Emuladores))
                    {
                        if (lista.Any(x => x.Id == e.Id)) continue;   // não substitui os oficiais
                        e.Origem = "extra";
                        lista.Add(e);
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Emuladores: emuladores-extra.json com erro (" + ex.Message + ")"); ErroExtra = ex.Message; }
            return lista;
        }

        /// <summary>Mensagem do último erro ao ler o emuladores-extra.json (para mostrar na tela).</summary>
        public static string ErroExtra { get; private set; }

        /// <summary>Baixa a lista mais nova da loja (precisa de assinatura oficial). Falhar não é problema: usa a do app.</summary>
        public static async Task<bool> AtualizarDaLojaAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("GameModeHub/" + AppInfo.Versao);
                var bytes = await http.GetByteArrayAsync(AddonService.BaseLoja + "emuladores/emuladores.json");
                var sig = await http.GetStringAsync(AddonService.BaseLoja + "emuladores/emuladores.json.sig");
                if (!AddonService.VerificarAssinatura(bytes, sig)) { Log.Warn("Emuladores: lista da loja com assinatura inválida, ignorada"); return false; }
                var cat = Ler(Encoding.UTF8.GetString(bytes));
                if (cat == null || cat.Versao <= LerEmbutido().Versao) return false;
                Directory.CreateDirectory(Paths.DataDir);
                File.WriteAllBytes(ArquivoLoja, bytes);
                File.WriteAllText(ArquivoLoja + ".sig", sig);
                return true;
            }
            catch (Exception ex) { Log.Info("Emuladores: sem lista nova na loja (" + ex.Message + ")"); return false; }
        }

        static Catalogo _embutido;
        static Catalogo LerEmbutido()
        {
            if (_embutido != null) return _embutido;
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("emuladores.json");
            using var r = new StreamReader(s, Encoding.UTF8);
            return _embutido = Ler(r.ReadToEnd()) ?? new Catalogo();
        }

        static Catalogo Ler(string json) => JsonSerializer.Deserialize<Catalogo>(json.TrimStart('\uFEFF'), Json);

        /// <summary>Confere e corta tudo o que vem de fora (loja ou arquivo extra) antes de usar.</summary>
        static List<Emulador> Limpar(List<Emulador> origem)
        {
            var lista = new List<Emulador>();
            foreach (var e in origem ?? new())
            {
                if (e == null || !RxId.IsMatch(e.Id ?? "") || lista.Any(x => x.Id == e.Id)) continue;
                e.Nome = Cortar(e.Nome, 40); if (e.Nome.Length == 0) continue;
                e.Console = Cortar(e.Console, 60);
                e.Icone = Cortar(e.Icone, 4); if (e.Icone.Length == 0) e.Icone = "🎮";
                e.Site = (e.Site ?? "").StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? Cortar(e.Site, 200) : "";
                e.Config = CaminhoSeguro(e.Config) && !string.IsNullOrWhiteSpace(e.Config) && !Path.IsPathRooted(e.Config) ? Cortar(e.Config, 80) : null;
                e.Bases = (e.Bases ?? new()).Where(CaminhoSeguro).Take(12).ToList();
                e.Tutorial = (e.Tutorial ?? new()).Select(t => Cortar(t, 400)).Where(t => t.Length > 0).Take(10).ToList();
                var itens = new List<Item>();
                foreach (var i in e.Itens ?? new())
                {
                    if (i == null || !RxId.IsMatch(i.Id ?? "") || itens.Any(x => x.Id == i.Id)) continue;
                    i.Nome = Cortar(i.Nome, 40); if (i.Nome.Length == 0) i.Nome = "Saves";
                    i.Sub = (i.Sub ?? new()).Where(x => CaminhoSeguro(x) && !Path.IsPathRooted(x)).Take(6).ToList();
                    i.ChaveConfig = Regex.IsMatch(i.ChaveConfig ?? "", "^[a-z0-9_]{1,60}$") ? i.ChaveConfig : null;
                    try { i.Rx = string.IsNullOrWhiteSpace(i.Parecido) ? null : new Regex(i.Parecido, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(50)); }
                    catch (ArgumentException) { i.Rx = null; }
                    itens.Add(i);
                    if (itens.Count >= 6) break;
                }
                if (itens.Count == 0) continue;
                e.Itens = itens;
                lista.Add(e);
            }
            return lista;
        }

        /// <summary>Sem pasta de rede (\\servidor) e sem "..": a lista só aponta para pastas locais.</summary>
        static bool CaminhoSeguro(string c)
        {
            if (string.IsNullOrWhiteSpace(c)) return c == null;
            if (c.Length > 260 || c.StartsWith(@"\\") || c.StartsWith("//")) return false;
            return !c.Split('\\', '/').Any(s => s == "..");
        }

        static string Cortar(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max) : s; }

        // ================= ACHAR AS PASTAS =================
        public sealed record Candidato(string Pasta, string DeOnde);

        /// <summary>Pastas escolhidas à mão: "base:&lt;emu&gt;" = pasta do emulador; "save:&lt;emu&gt;/&lt;item&gt;" = pasta do save direto.</summary>
        static Dictionary<string, List<string>> LerEscolhas()
        {
            try { if (File.Exists(ArquivoEscolhas)) return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(ArquivoEscolhas)) ?? new(); }
            catch (Exception ex) { Log.Warn("Emuladores: emuladores-pastas.json com erro (" + ex.Message + ")"); }
            return new();
        }

        public static void GuardarEscolha(string chave, string pasta)
        {
            var d = LerEscolhas();
            if (!d.TryGetValue(chave, out var l)) d[chave] = l = new();
            l.RemoveAll(x => Igual(x, pasta));
            l.Insert(0, pasta);
            if (l.Count > 5) l.RemoveRange(5, l.Count - 5);
            Directory.CreateDirectory(Paths.DataDir);
            File.WriteAllText(ArquivoEscolhas, JsonSerializer.Serialize(d, new JsonSerializerOptions { WriteIndented = true }));
        }

        /// <summary>A pasta escolhida como "pasta do emulador" tem algum save conhecido dentro?</summary>
        public static bool BaseServe(Emulador e, string pasta) => e.Itens.Any(i => DentroDaBase(e, i, pasta).Any());

        public static List<Candidato> Achar(Emulador e, Item it)
        {
            var achados = new List<Candidato>();
            void Somar(string p, string deOnde)
            {
                if (achados.Count < 8 && !achados.Any(a => Igual(a.Pasta, p))) achados.Add(new Candidato(p, deOnde));
            }
            var esc = LerEscolhas();
            if (esc.TryGetValue($"save:{e.Id}/{it.Id}", out var diretas))
                foreach (var p in diretas) if (Directory.Exists(p)) Somar(p, "escolhida por você");
            var bases = new List<(string pasta, string deOnde)>();
            if (esc.TryGetValue("base:" + e.Id, out var basesMao))
                foreach (var b in basesMao) bases.Add((b, "escolhida por você"));
            foreach (var modelo in e.Bases)
                foreach (var b in Expandir(modelo)) bases.Add((b, "achada sozinha"));
            foreach (var (b, deOnde) in bases)
            {
                if (!Directory.Exists(b)) continue;
                foreach (var p in DentroDaBase(e, it, b)) Somar(p, deOnde);
            }
            return achados;
        }

        static IEnumerable<string> DentroDaBase(Emulador e, Item it, string baseDir)
        {
            // 1) o arquivo de configuração do emulador diz onde ficam os saves (RetroArch: retroarch.cfg)
            if (e.Config != null && it.ChaveConfig != null)
            {
                var doCfg = LerChaveCfg(Path.Combine(baseDir, e.Config), it.ChaveConfig, baseDir);
                if (doCfg != null && Directory.Exists(doCfg)) yield return doCfg;
            }
            // 2) as subpastas padrão
            foreach (var sub in it.Sub)
                foreach (var p in ExpandirCuringas(Path.Combine(baseDir, sub)))
                    yield return p;
        }

        /// <summary>Lê "chave = \"valor\"" de um .cfg. ":\" no começo = relativo à pasta do emulador. "default" = não definido.</summary>
        static string LerChaveCfg(string cfg, string chave, string baseDir)
        {
            try
            {
                if (!File.Exists(cfg)) return null;
                foreach (var linha in File.ReadLines(cfg))
                {
                    var m = Regex.Match(linha, "^\\s*" + Regex.Escape(chave) + "\\s*=\\s*\"(.*)\"\\s*$");
                    if (!m.Success) continue;
                    var v = m.Groups[1].Value.Trim();
                    if (v.Length == 0 || v.Equals("default", StringComparison.OrdinalIgnoreCase)) return null;
                    if (v.StartsWith(":\\") || v.StartsWith(":/")) v = Path.Combine(baseDir, v.Substring(2));
                    else if (!Path.IsPathRooted(v)) v = Path.Combine(baseDir, v);
                    if (!CaminhoSeguro(v)) return null;
                    return Path.GetFullPath(v);
                }
            }
            catch (Exception ex) { Log.Warn("Emuladores: não li " + cfg + " (" + ex.Message + ")"); }
            return null;
        }

        /// <summary>Troca os %TOKENS% (um modelo pode virar várias pastas: %STEAM% = cada biblioteca da Steam) e os "*".</summary>
        public static IEnumerable<string> Expandir(string modelo)
        {
            if (string.IsNullOrWhiteSpace(modelo)) yield break;
            string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
            var trocas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["%APPDATA%"] = F(Environment.SpecialFolder.ApplicationData),
                ["%LOCALAPPDATA%"] = F(Environment.SpecialFolder.LocalApplicationData),
                ["%USERPROFILE%"] = F(Environment.SpecialFolder.UserProfile),
                ["%DOCUMENTOS%"] = F(Environment.SpecialFolder.MyDocuments),
                ["%PROGRAMFILES%"] = F(Environment.SpecialFolder.ProgramFiles),
                ["%PROGRAMFILES86%"] = F(Environment.SpecialFolder.ProgramFilesX86),
            };
            var bases = new List<string>();
            if (modelo.Contains("%STEAM%", StringComparison.OrdinalIgnoreCase))
                foreach (var c in BibliotecasSteam()) bases.Add(Regex.Replace(modelo, "%STEAM%", c.Replace("$", "$$"), RegexOptions.IgnoreCase));
            else bases.Add(modelo);
            foreach (var b0 in bases)
            {
                var b = b0;
                foreach (var t in trocas) b = Regex.Replace(b, Regex.Escape(t.Key), (t.Value ?? "").Replace("$", "$$"), RegexOptions.IgnoreCase);
                if (b.Contains('%') || !Path.IsPathRooted(b)) continue;   // token desconhecido ou pasta especial vazia
                foreach (var p in ExpandirCuringas(b)) yield return p;
            }
        }

        static List<string> _steam;
        static IEnumerable<string> BibliotecasSteam()
        {
            if (_steam != null) return _steam;
            var l = new List<string>();
            try
            {
                var exe = LauncherService.AcharSteam();
                if (exe != null)
                {
                    var raiz = Path.GetDirectoryName(exe);
                    l.Add(Path.Combine(raiz, "steamapps", "common"));
                    var vdf = Path.Combine(raiz, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdf))
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                            l.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "steamapps", "common"));
                }
            }
            catch (Exception ex) { Log.Warn("Emuladores: bibliotecas da Steam (" + ex.Message + ")"); }
            return _steam = l.Select(CaixaReal).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>A Steam grava o caminho em minúsculas no registro; mostra com as letras de verdade do disco.</summary>
        static string CaixaReal(string p)
        {
            try
            {
                var di = new DirectoryInfo(p);
                if (!di.Exists) return p;
                var partes = new List<string>();
                while (di.Parent != null)
                {
                    partes.Insert(0, di.Parent.EnumerateDirectories(di.Name).FirstOrDefault()?.Name ?? di.Name);
                    di = di.Parent;
                }
                partes.Insert(0, di.FullName.ToUpperInvariant());
                return Path.Combine(partes.ToArray());
            }
            catch { return p; }
        }

        /// <summary>"C:\a\*\*\b" vira todas as pastas que existem nesse formato (no máximo 20).</summary>
        static IEnumerable<string> ExpandirCuringas(string caminho)
        {
            var partes = caminho.Split('\\', '/');
            if (!partes.Contains("*")) { if (Directory.Exists(caminho)) yield return caminho; yield break; }
            var atuais = new List<string> { partes[0] + "\\" };
            foreach (var parte in partes.Skip(1))
            {
                if (parte.Length == 0) continue;
                var proximas = new List<string>();
                foreach (var a in atuais)
                {
                    if (parte == "*")
                    {
                        try { proximas.AddRange(Directory.EnumerateDirectories(a).Take(20)); } catch { }
                    }
                    else { var p = Path.Combine(a, parte); if (Directory.Exists(p)) proximas.Add(p); }
                }
                atuais = proximas.Take(20).ToList();
                if (atuais.Count == 0) yield break;
            }
            foreach (var a in atuais) yield return a;
        }

        public static bool Igual(string a, string b)
        {
            static string N(string p)
            {
                p = (p ?? "").Trim().Replace('/', '\\').TrimEnd('\\');
                try { if (Path.IsPathRooted(p)) p = Path.GetFullPath(p).TrimEnd('\\'); } catch { }
                return p;
            }
            return string.Equals(N(a), N(b), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Caminho de qualquer aparelho (Windows, Linux, Android) no formato usado pelo "parecido".</summary>
        public static string ParaComparar(string p) => (p ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();

        public static bool Parece(Item it, string caminho)
        {
            if (it.Rx == null || string.IsNullOrWhiteSpace(caminho)) return false;
            try { return it.Rx.IsMatch(ParaComparar(caminho)); } catch (RegexMatchTimeoutException) { return false; }
        }

        // ================= O QUE TEM NA PASTA =================
        public sealed record Conteudo(int Arquivos, long Bytes, DateTime? MaisNovo, bool TemDados, bool ConferidoTudo, string Erro)
        {
            public bool Vazia => Erro == null && Arquivos == 0;
            /// <summary>Tem arquivos, mas todos sem nenhum dado (ex.: memory card nunca usado).</summary>
            public bool EmBranco => Erro == null && Arquivos > 0 && !TemDados && ConferidoTudo;
        }

        const int MaxArquivos = 20000;
        const int MaxLidos = 400;   // quantos arquivos abrir, no máximo, procurando um com dados

        public static Conteudo Olhar(string pasta)
        {
            try
            {
                if (!Directory.Exists(pasta)) return new Conteudo(0, 0, null, false, true, "A pasta não existe.");
                int n = 0, lidos = 0; long bytes = 0; DateTime? novo = null; bool dados = false;
                var opcoes = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 16, AttributesToSkip = 0 };
                foreach (var arq in Directory.EnumerateFiles(pasta, "*", opcoes))
                {
                    if (++n > MaxArquivos) break;
                    try
                    {
                        var fi = new FileInfo(arq);
                        bytes += fi.Length;
                        if (novo == null || fi.LastWriteTime > novo) novo = fi.LastWriteTime;
                        if (!dados && lidos < MaxLidos) { lidos++; dados = !SaudeSavesService.EmBranco(arq); }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { dados = true; /* em uso: não dá para dizer que está em branco */ }
                }
                return new Conteudo(Math.Min(n, MaxArquivos), bytes, novo, dados, dados || lidos >= n, null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new Conteudo(0, 0, null, false, false, "Não consegui ler a pasta (" + ex.Message + ").");
            }
        }

        public static string Resumo(Conteudo c)
        {
            if (c.Erro != null) return c.Erro;
            if (c.Arquivos == 0) return "Pasta vazia (nenhum arquivo).";
            var t = (c.Arquivos >= MaxArquivos ? "mais de " + MaxArquivos : c.Arquivos.ToString()) + (c.Arquivos == 1 ? " arquivo" : " arquivos") + ", " + Tamanho(c.Bytes);
            if (c.MaisNovo is { } d) t += $", o mais novo de {d:dd/MM/yyyy HH:mm}";
            if (c.EmBranco) t += ". ⚠ Todos em branco (sem nenhum dado).";
            return t;
        }

        public static string Tamanho(long b) => b >= 1L << 30 ? $"{b / (double)(1L << 30):0.#} GB" : b >= 1 << 20 ? $"{b / (double)(1 << 20):0.#} MB" : b >= 1024 ? $"{b / 1024.0:0.#} KB" : $"{b} bytes";

        // ================= CÓPIA DE SEGURANÇA =================
        public const long LimiteBackup = 4L << 30;

        /// <summary>Copia a pasta inteira para backups-emuladores\&lt;nome&gt;\&lt;data&gt;. Devolve a pasta criada.</summary>
        public static string Backup(string pasta, string nome)
        {
            var seguro = Regex.Replace(nome ?? "save", "[^A-Za-z0-9 ._-]", "_").Trim();
            if (seguro.Length == 0) seguro = "save";
            var destino = Path.Combine(PastaBackups, seguro, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            var raiz = Path.GetFullPath(pasta).TrimEnd('\\') + "\\";
            var opcoes = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, MaxRecursionDepth = 16, AttributesToSkip = 0 };
            Directory.CreateDirectory(destino);
            foreach (var arq in Directory.EnumerateFiles(raiz, "*", opcoes))
            {
                var rel = Path.GetFullPath(arq).Substring(raiz.Length);
                var alvo = Path.Combine(destino, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                using var de = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var para = new FileStream(alvo, FileMode.CreateNew, FileAccess.Write);
                de.CopyTo(para);
                para.Flush();
                File.SetLastWriteTime(alvo, File.GetLastWriteTime(arq));
            }
            Log.Info("Emuladores: cópia de segurança de " + pasta + " em " + destino);
            return destino;
        }

        // ================= EMUSYNC (API local) =================
        public sealed record JogoEmuSync(string Id, string Nome, bool Automatico, long BytesNuvem, Dictionary<string, string> Locais);
        public sealed record EstadoEmuSync(string EsteAparelho, string NomeAparelho, List<JogoEmuSync> Jogos);

        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

        /// <summary>GMH_EMUSYNC_TESTE aponta para uma API falsa (só endereços deste PC).</summary>
        static string Api
        {
            get
            {
                var t = Environment.GetEnvironmentVariable("GMH_EMUSYNC_TESTE")?.Trim().TrimEnd('/');
                if (!string.IsNullOrEmpty(t) && Regex.IsMatch(t, @"^http://(localhost|127\.0\.0\.1):\d{2,5}$")) return t;
                return "http://localhost:5353";
            }
        }

        /// <summary>null = o EmuSync não respondeu (desligado ou não instalado).</summary>
        public static async Task<EstadoEmuSync> LerAsync()
        {
            try
            {
                using var local = JsonDocument.Parse(await Http.GetStringAsync(Api + "/SyncSource/Local"));
                var id = Texto(local.RootElement, "id");
                if (string.IsNullOrWhiteSpace(id)) return null;
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(Api + "/Game"));
                var jogos = new List<JogoEmuSync>();
                foreach (var g in doc.RootElement.EnumerateArray())
                {
                    var gid = Texto(g, "id"); if (string.IsNullOrWhiteSpace(gid)) continue;
                    jogos.Add(new JogoEmuSync(gid, Texto(g, "name") ?? "(sem nome)",
                        g.TryGetProperty("autoSync", out var a) && a.ValueKind == JsonValueKind.True,
                        g.TryGetProperty("storageBytes", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : 0,
                        Locais(g)));
                }
                jogos.Sort((x, y) => string.Compare(x.Nome, y.Nome, StringComparison.CurrentCultureIgnoreCase));
                return new EstadoEmuSync(id, Texto(local.RootElement, "name") ?? "este PC", jogos);
            }
            catch (Exception ex)
            {
                Log.Warn("Emuladores: não consegui falar com o EmuSync (" + ex.Message + ")");
                return null;
            }
        }

        /// <summary>Cria um jogo novo no EmuSync só com a pasta deste PC. Devolve null se deu certo, ou o erro.</summary>
        public static async Task<string> CriarAsync(string nome, string pasta, bool automatico, string esteAparelho)
        {
            try
            {
                var corpo = new Dictionary<string, object>
                {
                    ["name"] = nome,
                    ["autoSync"] = automatico,
                    ["syncSourceIdLocations"] = new Dictionary<string, string> { [esteAparelho] = pasta },
                    ["maximumLocalGameBackups"] = null
                };
                using var resp = await Http.PostAsync(Api + "/Game", Conteudo_(corpo));
                if (!resp.IsSuccessStatusCode) return "O EmuSync recusou: " + await Erro(resp);
                Log.Info($"Emuladores: jogo \"{nome}\" criado no EmuSync com a pasta {pasta}");
                return null;
            }
            catch (Exception ex) { return "Não consegui falar com o EmuSync: " + ex.Message; }
        }

        /// <summary>
        /// Põe a pasta deste PC num jogo que já existe. Lê o jogo inteiro antes (o PUT substitui tudo), mantém as pastas dos
        /// outros aparelhos, o nome, o automático e o limite de backups; depois confere se nada se perdeu.
        /// </summary>
        public static async Task<string> JuntarAsync(string idJogo, string pasta, string esteAparelho)
        {
            try
            {
                using var atual = JsonDocument.Parse(await Http.GetStringAsync(Api + "/Game/" + Uri.EscapeDataString(idJogo)));
                var g = atual.RootElement;
                var locais = Locais(g);
                var antes = new Dictionary<string, string>(locais);
                locais[esteAparelho] = pasta;
                int? maxBackups = g.TryGetProperty("maximumLocalGameBackups", out var mb) && mb.ValueKind == JsonValueKind.Number ? mb.GetInt32() : null;
                var corpo = new Dictionary<string, object>
                {
                    ["id"] = Texto(g, "id") ?? idJogo,
                    ["name"] = Texto(g, "name"),
                    ["autoSync"] = g.TryGetProperty("autoSync", out var a) && a.ValueKind == JsonValueKind.True,
                    ["syncSourceIdLocations"] = locais,
                    ["maximumLocalGameBackups"] = maxBackups
                };
                using var resp = await Http.PutAsync(Api + "/Game/" + Uri.EscapeDataString(idJogo), Conteudo_(corpo));
                if (!resp.IsSuccessStatusCode) return "O EmuSync recusou: " + await Erro(resp);

                // conferência: as pastas dos outros aparelhos continuam lá?
                using var depois = JsonDocument.Parse(await Http.GetStringAsync(Api + "/Game/" + Uri.EscapeDataString(idJogo)));
                var novos = Locais(depois.RootElement);
                var perdidos = antes.Where(kv => kv.Key != esteAparelho && (!novos.TryGetValue(kv.Key, out var v) || v != kv.Value)).ToList();
                if (perdidos.Count > 0 || !novos.TryGetValue(esteAparelho, out var minha) || !Igual(minha, pasta))
                {
                    Log.Warn($"Emuladores: conferência falhou ao juntar {idJogo} ({perdidos.Count} pasta(s) de outros aparelhos diferentes)");
                    return "O EmuSync gravou, mas a conferência não bateu. Abra a aba do EmuSync e confira as pastas deste jogo.";
                }
                Log.Info($"Emuladores: pasta {pasta} ligada ao jogo {idJogo} ({antes.Count} aparelho(s) mantido(s))");
                return null;
            }
            catch (Exception ex) { return "Não consegui falar com o EmuSync: " + ex.Message; }
        }

        static Dictionary<string, string> Locais(JsonElement g)
        {
            var d = new Dictionary<string, string>();
            if (g.TryGetProperty("syncSourceIdLocations", out var l) && l.ValueKind == JsonValueKind.Object)
                foreach (var p in l.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String) d[p.Name] = p.Value.GetString();
            return d;
        }

        static StringContent Conteudo_(object corpo) => new(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");

        static async Task<string> Erro(HttpResponseMessage resp)
        {
            var corpo = "";
            try { corpo = await resp.Content.ReadAsStringAsync(); } catch { }
            try
            {
                using var d = JsonDocument.Parse(corpo);
                if (d.RootElement.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Array)
                    corpo = string.Join(" ", e.EnumerateArray().Select(x => x.ToString()));
            }
            catch (JsonException) { }
            corpo = corpo.Trim();
            if (corpo.Length > 300) corpo = corpo.Substring(0, 300) + "…";
            return $"{(int)resp.StatusCode} {corpo}".Trim();
        }

        static string Texto(JsonElement e, string nome) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        // ================= ARQUIVO EXTRA (a "ponte" para outros programas) =================
        /// <summary>Cria o emuladores-extra.json com um exemplo comentado, se ainda não existir. Devolve o caminho.</summary>
        public static string PrepararArquivoExtra()
        {
            if (File.Exists(ArquivoExtra)) return ArquivoExtra;
            Directory.CreateDirectory(Paths.DataDir);
            File.WriteAllText(ArquivoExtra,
@"// Emuladores (ou qualquer programa) que você quer na aba Emuladores do GameModeHub.
// Copie o exemplo de dentro do /* ... */ para dentro dos colchetes de ""emuladores"", troque os dados e salve.
// Depois clique em ""Procurar de novo"" na aba. Vários emuladores: separe com vírgula.
// Tokens nas pastas: %APPDATA% %LOCALAPPDATA% %USERPROFILE% %DOCUMENTOS% %PROGRAMFILES% %PROGRAMFILES86% %STEAM%
// Um pedaço ""*"" no caminho vale qualquer pasta. ""parecido"" (opcional) acha o mesmo jogo nos seus outros aparelhos.
/*
    {
      ""id"": ""meu-emulador"",
      ""nome"": ""Meu emulador"",
      ""console"": ""Console"",
      ""icone"": ""🎮"",
      ""bases"": [""%APPDATA%\\MeuEmulador""],
      ""itens"": [
        { ""id"": ""saves"", ""nome"": ""Saves"", ""sub"": [""saves""], ""parecido"": ""meuemulador/saves$"" }
      ],
      ""tutorial"": [""Abra o emulador e veja onde ficam os saves nas configurações.""]
    }
*/
{
  ""formato"": 1,
  ""emuladores"": [
  ]
}
", new UTF8Encoding(false));
            return ArquivoExtra;
        }
    }
}
