// ======================================================================================================
//  ARQUIVO: Services/AddonService.cs
//  ADDONS: pacotes que acrescentam abas, temas e acoes ao app sem recompilar (.gmhaddon = zip com manifest.json).
//  Manifesto (AddonManifest): id, nome, versao, paginas (itens declarativos), temas, acoes, componente (programa externo baixado, so para oficiais).
//  Instalar/Remover (InstalarArquivo, Remover), Loja (LerLoja baixa catalogo.json do GitHub, BaixarDaLoja confere SHA-256 e, para oficiais, a assinatura), VerificarAssinatura (ChaveOficial),
//  Executar (executor de acoes: sempre pede confirmacao ao usuario; lista AddonsPermitidos guarda o que ele liberou), temas de addon (TemasExtras/AcharTema/UsarTema).
//  SO addons assinados (selo Oficial) podem ter "componente". Importar .gmhaddon de terceiros com componente e recusado. Telas: MainWindow.Addons.cs e Views/AddonPageView.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    // ================= FORMATO DO ADDON (manifest.json) =================
    //
    // Um addon é um arquivo .gmhaddon (um .zip renomeado) com um manifest.json na raiz e,
    // se quiser, arquivos de uma página web (index.html, imagens…). Addons são DECLARATIVOS:
    // não trazem código do PC. Só podem mostrar páginas, botões, links e temas.
    //
    // ---- EXEMPLO COMPLETO DE manifest.json ----
    //   {
    //     "formato": 1,
    //     "id": "meu.addon",                    // minúsculas, números, ponto, traço (3 a 64 caracteres) — vira a pasta do addon
    //     "nome": "Meu addon", "versao": "1.0", "autor": "Fulano", "descricao": "…", "icone": "🧩",
    //     "destino": "",                        // "" = aba própria na lateral; "aparencia" = dentro da tela Aparência
    //     "pagina": {                           // sem "pagina" o addon não tem aba (pode ser só de temas)
    //       "titulo": "…", "subtitulo": "…",
    //       "web": "index.html",                // OU "https://…": página web mostrada num WebView2 isolado só deste addon
    //       "secoes": [ { "titulo": "Atalhos", "itens": [
    //           { "tipo": "botao", "texto": "Abrir bloco de notas", "acao": { "tipo": "abrir", "alvo": "notepad.exe" } },
    //           { "tipo": "link",  "texto": "Site", "url": "https://exemplo.com" },
    //           { "tipo": "texto", "texto": "Um parágrafo." } ] } ]
    //     },
    //     "temas": [ { "id": "escuro2", "nome": "Escuro 2", "fundo": "#101010", "superficie": "#181818", "texto": "#EEEEEE", "destaque": "#3DDC84" } ]
    //   }
    //
    // ---- ITENS (ItemAddon.Tipo) ----
    //   texto | botao | link | temas (lista de temas do addon) | editorCores (editor do tema personalizado)
    //   temasPacotes (gerenciador + loja de temas .gmhtema) | limpeza (addon Limpeza — SÓ oficiais) | cemupad (addon GamePad do Cemu — SÓ oficiais)
    // ---- AÇÕES (AcaoAddon.Tipo): o usuário SEMPRE confirma antes de rodar ----
    //   abrir (programa/arquivo/link) | modo (ativa um modo do GameModeHub) | restaurar (volta ao desktop) | tecla (envia atalho)
    //   texto (digita) | midia (play/pausa/…) | volume | http (chamada à própria máquina/rede local, ver HttpLocal)
    // ---- SEGURANÇA ----
    //   * Validar(m) recusa manifestos malformados (id, destino, páginas web só https:// ou arquivo do próprio addon, sem sair da pasta).
    //   * Selo ✔ Oficial = o catálogo da loja e o .gmhaddon têm assinatura digital válida (ChaveOficial). Só oficiais podem ter "componente"
    //     (programa externo) e o item "limpeza".
    //   * A loja confere o SHA-256 de cada arquivo baixado contra o catalogo.json antes de instalar.
    // Para publicar um addon na loja: veja GameModeHub-Addons/README.md e a ferramenta tools/AssinarAddon (empacotar, assinar, sha256).

    public sealed class AddonManifest
    {
        public int Formato { get; set; } = 1;
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public string Versao { get; set; } = "1.0";
        public string Autor { get; set; } = "";
        public string AutorLink { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string Icone { get; set; } = "🧩";
        /// <summary>Quando o addon traz o app de outra pessoa: nome, autor e link do GitHub (aparece no topo da aba).</summary>
        public AppOriginal AppOriginal { get; set; }
        public PaginaAddon Pagina { get; set; }
        public List<TemaAddon> Temas { get; set; } = new();
        /// <summary>NOVO 4.4: programa que roda escondido dentro do GameModeHub. SÓ vale para addons OFICIAIS.</summary>
        public ComponenteAddon Componente { get; set; }
        /// <summary>NOVO 4.4: onde a página do addon aparece. "" = aba própria na barra lateral; "aparencia" = dentro da tela Aparência.</summary>
        public string Destino { get; set; } = "";

        [JsonIgnore] public bool NaAparencia => string.Equals(Destino, "aparencia", StringComparison.OrdinalIgnoreCase);
        [JsonIgnore] public bool AbaPropria => TemAba && !NaAparencia;
        [JsonIgnore] public string Pasta { get; set; } = "";
        [JsonIgnore] public bool Oficial { get; set; }
        [JsonIgnore] public bool TemAba => Pagina != null;
    }

    public sealed class AppOriginal
    {
        public string Nome { get; set; } = "";
        public string Autor { get; set; } = "";
        public string Link { get; set; } = "";
    }

    public sealed class PaginaAddon
    {
        public string Titulo { get; set; } = "";
        public string Subtitulo { get; set; } = "";
        /// <summary>Página web que ocupa a aba: "https://…" ou um arquivo do próprio addon ("index.html").</summary>
        public string Web { get; set; } = "";
        public List<SecaoAddon> Secoes { get; set; } = new();
    }

    /// <summary>
    /// NOVO 4.4 — "componente integrado": o addon traz um programa de código aberto (um motor + uma interface web)
    /// que o GameModeHub baixa (com SHA-256 conferido), liga escondido e mostra numa aba. Assim o app de outra
    /// pessoa fica TUDO dentro do GameModeHub, sem instalar um segundo programa.
    /// Segurança: só é aceito em addons com selo ✔ Oficial (o dono do catálogo decide), com hash fixo.
    /// </summary>
    public sealed class ComponenteAddon
    {
        /// <summary>Zip do pacote (https://github.com/…).</summary>
        public string Url { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public int TamanhoMB { get; set; }
        /// <summary>Programa do motor, dentro do zip (ex.: "agent/EmuSync.Agent.exe").</summary>
        public string Exe { get; set; } = "";
        public int Porta { get; set; }
        /// <summary>Pasta da interface web e página inicial, dentro do zip.</summary>
        public string Pasta { get; set; } = "ui";
        public string Pagina { get; set; } = "index.html";
        /// <summary>"electron" = a interface foi feita para Electron; o GameModeHub fornece escolher pasta e abrir links.</summary>
        public string Ponte { get; set; } = "";
        public bool IniciarComApp { get; set; }
        /// <summary>Pasta onde o programa original guarda os dados (para o backup), ex.: "%ProgramData%\.emusync-data".</summary>
        public string Dados { get; set; } = "";
        public string Licenca { get; set; } = "";
        public string CodigoFonte { get; set; } = "";
    }

    public sealed class SecaoAddon
    {
        public string Titulo { get; set; } = "";
        public List<ItemAddon> Itens { get; set; } = new();
    }

    /// <summary>tipo: texto | botao | link | temas | editorCores | temasPacotes (NOVO 4.4: gerenciador + loja de temas) | limpeza (NOVO 4.8, só oficiais)</summary>
    public sealed class ItemAddon
    {
        public string Tipo { get; set; } = "texto";
        public string Texto { get; set; } = "";
        public string Icone { get; set; } = "";
        public string Estilo { get; set; } = "";
        public string Url { get; set; } = "";
        public AcaoAddon Acao { get; set; }
    }

    /// <summary>tipo: abrir | modo | restaurar | tecla | texto | midia | volume | http</summary>
    public sealed class AcaoAddon
    {
        public string Tipo { get; set; } = "";
        public string Alvo { get; set; } = "";
        public string Args { get; set; } = "";
        public string Metodo { get; set; } = "GET";
        public string Corpo { get; set; } = "";
    }

    public sealed class TemaAddon
    {
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public string Fundo { get; set; } = "";
        public string Superficie { get; set; } = "";
        public string Superficie2 { get; set; } = "";
        public string Texto { get; set; } = "";
        public string Apagado { get; set; } = "";
        public string Linha { get; set; } = "";
        public string Perigo { get; set; } = "";
        /// <summary>Cor de destaque (accent) que o tema sugere. Opcional.</summary>
        public string Destaque { get; set; } = "";
    }

    // ================= LOJA (catalogo.json no GitHub) =================

    public sealed class CatalogoLoja
    {
        public int Formato { get; set; } = 1;
        public List<ItemLoja> Addons { get; set; } = new();
    }

    public sealed class ItemLoja
    {
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public string Versao { get; set; } = "1.0";
        public string Autor { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string Icone { get; set; } = "🧩";
        public bool Oficial { get; set; }
        /// <summary>Caminho do .gmhaddon dentro do repositório da loja (ex.: "addons/meu.gmhaddon").</summary>
        public string Arquivo { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public string AppOriginal { get; set; } = "";
        /// <summary>3.4.34: versão mínima do app ("3.4.33"). Vazio = qualquer uma. A loja avisa em vez de instalar um addon que não funcionaria.</summary>
        public string AppMinimo { get; set; } = "";
    }

    public static class AddonService
    {
        public const string IdCustomizacao = "gmh.customizacao";
        public const string Extensao = ".gmhaddon";
        const long TamanhoMaximo = 60L * 1024 * 1024;
        static readonly Regex RxId = new(@"^[a-z0-9][a-z0-9._-]{2,63}$", RegexOptions.Compiled);

        public static readonly JsonSerializerOptions Json = new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        static readonly HttpClient Http = CriarHttp();
        static HttpClient CriarHttp()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("GameModeHub/" + AppInfo.Versao);
            return h;
        }

        public static event Action Mudou;
        public static List<AddonManifest> Instalados { get; private set; } = new();

        public static string BaseLoja => $"https://raw.githubusercontent.com/{AppInfo.RepoAddons}/main/";

        // ---------- carregar ----------
        public static void Carregar()
        {
            var lista = new List<AddonManifest>();
            try
            {
                Directory.CreateDirectory(Paths.AddonsDir);
                foreach (var dir in Directory.GetDirectories(Paths.AddonsDir))
                {
                    var nome = Path.GetFileName(dir);
                    if (nome.StartsWith(".")) { try { Directory.Delete(dir, true); } catch { } continue; }   // sobras de instalação
                    try
                    {
                        var m = JsonSerializer.Deserialize<AddonManifest>(File.ReadAllText(Path.Combine(dir, "manifest.json")), Json);
                        Validar(m);
                        if (!string.Equals(m.Id, nome, StringComparison.OrdinalIgnoreCase)) continue;
                        m.Pasta = dir;
                        var origem = Path.Combine(dir, ".origem");
                        m.Oficial = File.Exists(origem) && File.ReadAllText(origem).Trim() == "oficial";
                        lista.Add(m);
                    }
                    catch (Exception ex) { Log.Warn($"Addon '{nome}' ignorado: {ex.Message}"); }
                }
            }
            catch (Exception ex) { Log.Warn("Addons: " + ex.Message); }
            Instalados = lista.OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static AddonManifest Achar(string id) => Instalados.FirstOrDefault(a => a.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase));
        public static bool CustomizacaoInstalada => Achar(IdCustomizacao) != null;

        // ---------- validar ----------
        static void Validar(AddonManifest m)
        {
            if (m == null) throw new InvalidDataException("manifest.json vazio");
            m.Id = (m.Id ?? "").Trim().ToLowerInvariant();
            if (!RxId.IsMatch(m.Id)) throw new InvalidDataException("id inválido (use letras minúsculas, números, ponto ou traço)");
            m.Nome = Cortar(m.Nome, 40);
            if (m.Nome.Length == 0) throw new InvalidDataException("o addon precisa de um nome");
            m.Versao = Cortar(m.Versao, 16); m.Autor = Cortar(m.Autor, 40); m.Descricao = Cortar(m.Descricao, 400);
            m.Icone = Cortar(m.Icone, 4); if (m.Icone.Length == 0) m.Icone = "🧩";
            m.AutorLink = SoHttps(m.AutorLink);
            m.Temas ??= new();
            if (m.Temas.Count > 30) m.Temas = m.Temas.Take(30).ToList();
            foreach (var t in m.Temas) { t.Id = Cortar(t.Id, 32); t.Nome = Cortar(t.Nome, 24); }
            m.Temas.RemoveAll(t => t.Id.Length == 0 || t.Nome.Length == 0);
            if (m.AppOriginal != null)
            {
                m.AppOriginal.Nome = Cortar(m.AppOriginal.Nome, 60); m.AppOriginal.Autor = Cortar(m.AppOriginal.Autor, 60);
                m.AppOriginal.Link = SoHttps(m.AppOriginal.Link);
                if (m.AppOriginal.Nome.Length == 0) m.AppOriginal = null;
            }
            m.Destino = (m.Destino ?? "").Trim().ToLowerInvariant();
            if (m.Destino != "" && m.Destino != "aparencia") throw new InvalidDataException("destino desconhecido (use \"aparencia\" ou deixe vazio)");
            if (m.Componente != null) ValidarComponente(m.Componente);
            if (m.Pagina != null)
            {
                var p = m.Pagina;
                p.Titulo = Cortar(p.Titulo, 60); p.Subtitulo = Cortar(p.Subtitulo, 300);
                p.Web = (p.Web ?? "").Trim();
                if (p.Web.Length > 0 && !p.Web.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !ArquivoLocalValido(p.Web))
                    throw new InvalidDataException("página web inválida (use https:// ou um arquivo do próprio addon)");
                p.Secoes ??= new();
                foreach (var s in p.Secoes)
                {
                    s.Titulo = Cortar(s.Titulo, 60);
                    s.Itens ??= new();
                    foreach (var i in s.Itens)
                    {
                        i.Tipo = (i.Tipo ?? "texto").Trim().ToLowerInvariant();
                        i.Texto = Cortar(i.Texto, 500); i.Icone = Cortar(i.Icone, 4);
                        i.Url = SoHttps(i.Url);
                    }
                }
            }
        }

        static void ValidarComponente(ComponenteAddon c)
        {
            c.Url = (c.Url ?? "").Trim(); c.Sha256 = (c.Sha256 ?? "").Trim();
            if (!c.Url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(c.Url, UriKind.Absolute, out _))
                throw new InvalidDataException("componente: o pacote precisa estar em https://github.com/");
            if (!Regex.IsMatch(c.Sha256, "^[0-9a-fA-F]{64}$")) throw new InvalidDataException("componente: falta o SHA-256 do pacote");
            c.Exe = (c.Exe ?? "").Trim().Replace('\\', '/'); c.Pasta = (c.Pasta ?? "").Trim().Replace('\\', '/'); c.Pagina = (c.Pagina ?? "").Trim().Replace('\\', '/');
            if (!ArquivoLocalValido(c.Exe) || !c.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("componente: programa inválido");
            if (!ArquivoLocalValido(c.Pasta) || c.Pasta.Length == 0 || !ArquivoLocalValido(c.Pagina) || c.Pagina.Length == 0) throw new InvalidDataException("componente: interface inválida");
            if (c.Porta < 1024 || c.Porta > 65535) throw new InvalidDataException("componente: porta inválida");
            if (c.TamanhoMB < 1 || c.TamanhoMB > 500) throw new InvalidDataException("componente: tamanho inválido");
            c.Ponte = (c.Ponte ?? "").Trim().ToLowerInvariant();
            if (c.Ponte != "" && c.Ponte != "electron") throw new InvalidDataException("componente: ponte desconhecida");
            c.Dados = (c.Dados ?? "").Trim();
            if (c.Dados.Length > 0 && !(c.Dados.StartsWith("%ProgramData%\\", StringComparison.OrdinalIgnoreCase) || c.Dados.StartsWith("%AppData%\\", StringComparison.OrdinalIgnoreCase) || c.Dados.StartsWith("%LocalAppData%\\", StringComparison.OrdinalIgnoreCase)) || c.Dados.Contains(".."))
                throw new InvalidDataException("componente: pasta de dados inválida");
            c.Licenca = Cortar(c.Licenca, 60); c.CodigoFonte = SoHttps(c.CodigoFonte);
        }

        static string Cortar(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max) : s; }
        static string SoHttps(string s) { s = (s ?? "").Trim(); return s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(s, UriKind.Absolute, out _) ? s : ""; }
        static bool ArquivoLocalValido(string rel) =>
            !rel.Contains("..") && !rel.Contains(':') && !rel.StartsWith("/") && !rel.StartsWith("\\") && rel.Length < 200;

        // ---------- instalar ----------

        /// <summary>Lê o manifest de um .gmhaddon sem instalar (para mostrar o que é antes de confirmar).</summary>
        public static AddonManifest Ler(string arquivo)
        {
            using var z = ZipFile.OpenRead(arquivo);
            var e = z.GetEntry("manifest.json") ?? throw new InvalidDataException("não é um addon do GameModeHub (falta o manifest.json)");
            if (e.Length > 512 * 1024) throw new InvalidDataException("manifest.json grande demais");
            using var r = new StreamReader(e.Open(), Encoding.UTF8);
            var m = JsonSerializer.Deserialize<AddonManifest>(r.ReadToEnd(), Json);
            Validar(m);
            return m;
        }

        public static AddonManifest InstalarArquivo(string arquivo, bool oficial)
        {
            if (new FileInfo(arquivo).Length > TamanhoMaximo) throw new InvalidDataException("arquivo grande demais (máx. 60 MB)");
            var m = Ler(arquivo);
            if (m.Componente != null && !oficial)
                throw new InvalidDataException("este addon quer rodar um programa dentro do GameModeHub, e isso só é permitido para addons com selo ✔ Oficial");
            var tmp = Path.Combine(Paths.AddonsDir, ".tmp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                var raiz = Path.GetFullPath(tmp) + Path.DirectorySeparatorChar;
                long total = 0; int qtd = 0;
                using (var z = ZipFile.OpenRead(arquivo))
                    foreach (var e in z.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;                       // pasta
                        var rel = e.FullName.Replace('\\', '/');
                        if (rel.Split('/').Any(p => p.StartsWith("."))) continue;          // ".origem" e ocultos não entram
                        if (++qtd > 3000) throw new InvalidDataException("arquivos demais no addon");
                        total += e.Length;
                        if (total > 200L * 1024 * 1024) throw new InvalidDataException("addon grande demais depois de extraído");
                        var destino = Path.GetFullPath(Path.Combine(tmp, rel));
                        if (!destino.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("caminho inválido dentro do addon");
                        Directory.CreateDirectory(Path.GetDirectoryName(destino));
                        e.ExtractToFile(destino, true);
                    }
                if (m.Pagina != null && m.Pagina.Web.Length > 0 && !m.Pagina.Web.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    && !File.Exists(Path.Combine(tmp, m.Pagina.Web)))
                    throw new InvalidDataException($"a página '{m.Pagina.Web}' não está dentro do addon");
                Finalizar(tmp, m, oficial);
            }
            catch { try { Directory.Delete(tmp, true); } catch { } throw; }
            return m;
        }

        static void Finalizar(string tmp, AddonManifest m, bool oficial)
        {
            File.WriteAllText(Path.Combine(tmp, ".origem"), oficial ? "oficial" : "importado");
            var destino = Path.Combine(Paths.AddonsDir, m.Id);
            if (Directory.Exists(destino))
            {
                var velho = Path.Combine(Paths.AddonsDir, ".old-" + Guid.NewGuid().ToString("N"));
                Directory.Move(destino, velho);
                try { Directory.Delete(velho, true); } catch { }   // se travar, some no próximo início
            }
            Directory.Move(tmp, destino);
            Log.Info($"Addon instalado: {m.Id} {m.Versao} ({(oficial ? "oficial" : "importado")})");
            Carregar();
            Mudou?.Invoke();
        }

        public static void Remover(string id)
        {
            var a = Achar(id);
            if (a == null) return;
            var c = ConfigService.Atual;
            bool temaDele = c.Tema.StartsWith("addon:" + a.Id + "/", StringComparison.Ordinal) || (a.Id == IdCustomizacao && c.Tema == "custom");
            // cor de destaque que veio do tema do addon também volta ao padrão
            var destaqueDele = temaDele ? (c.Tema == "custom" ? TemaPersonalizado()?.Destaque : AcharTema(c.Tema)?.Destaque) : null;
            // 3.4.45: addon com programa (era só o EmuSync): o app não roda mais esses programas; apaga o que foi baixado
            if (a.Componente != null) try { var p = Path.Combine(Paths.DataDir, "componentes", a.Id); if (Directory.Exists(p)) Directory.Delete(p, true); } catch (Exception ex) { Log.Warn("Remover componente: " + ex.Message); }
            if (a.Id == LimpezaService.IdAddon) LimpezaService.Remover();   // NOVO 4.8: apaga o BleachBit baixado
            var velho = Path.Combine(Paths.AddonsDir, ".old-" + Guid.NewGuid().ToString("N"));
            Directory.Move(a.Pasta, velho);
            try { Directory.Delete(velho, true); } catch { }
            c.AddonsPermitidos.RemoveAll(p => p.StartsWith(a.Id + "|", StringComparison.Ordinal));
            if (temaDele)
            {
                c.Tema = "Dark"; ThemeService.AplicarTema("Dark");
                if (!string.IsNullOrWhiteSpace(destaqueDele) && string.Equals(c.Accent, destaqueDele, StringComparison.OrdinalIgnoreCase)) { c.Accent = "#3DDC84"; ThemeService.AplicarAccent(c.Accent); }
            }
            ConfigService.Salvar(true);
            Log.Info("Addon removido: " + a.Id);
            Carregar();
            Mudou?.Invoke();
        }

        // ---------- loja ----------
        public static async Task<List<ItemLoja>> LerLoja()
        {
            var bytesCat = await Http.GetByteArrayAsync(BaseLoja + "catalogo.json");
            // NOVO 3.4.15: só vale o selo ✔ Oficial se o catálogo estiver assinado pelo criador
            LojaAssinada = false;
            try { LojaAssinada = VerificarAssinatura(bytesCat, await Http.GetStringAsync(BaseLoja + "catalogo.json.sig")); }
            catch (HttpRequestException) { /* sem arquivo de assinatura: nada é oficial */ }
            var json = Encoding.UTF8.GetString(bytesCat).TrimStart('\uFEFF');
            var cat = JsonSerializer.Deserialize<CatalogoLoja>(json, Json) ?? new CatalogoLoja();
            var lista = new List<ItemLoja>();
            foreach (var i in cat.Addons ?? new())
            {
                if (i == null || !RxId.IsMatch((i.Id ?? "").ToLowerInvariant())) continue;
                if (string.IsNullOrWhiteSpace(i.Arquivo) || !ArquivoLocalValido(i.Arquivo.Replace('\\', '/'))) continue;
                if (!Regex.IsMatch(i.Sha256 ?? "", "^[0-9a-fA-F]{64}$")) continue;   // sem hash não entra
                i.Id = i.Id.ToLowerInvariant();
                i.Oficial = i.Oficial && LojaAssinada;
                i.Nome = Cortar(i.Nome, 40); i.Autor = Cortar(i.Autor, 40); i.Descricao = Cortar(i.Descricao, 400);
                i.Icone = Cortar(i.Icone, 4); if (i.Icone.Length == 0) i.Icone = "🧩";
                lista.Add(i);
            }
            return lista;
        }

        /// <summary>true se o catalogo.json da loja veio com assinatura válida do criador (só então o selo ✔ Oficial vale).</summary>
        public static bool LojaAssinada { get; private set; }

        /// <summary>Confere uma assinatura ECDSA P-256/SHA-256 (base64) feita com a chave privada do criador.</summary>
        public static bool VerificarAssinatura(byte[] dados, string assinaturaBase64)
        {
            try
            {
                using var k = ECDsa.Create();
                k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(ChaveOficial.PublicaBase64), out _);
                return k.VerifyData(dados, Convert.FromBase64String((assinaturaBase64 ?? "").Trim()), HashAlgorithmName.SHA256);
            }
            catch { return false; }
        }

        public static async Task<AddonManifest> BaixarDaLoja(ItemLoja item)
        {
            var url = BaseLoja + item.Arquivo.Replace('\\', '/').TrimStart('/');
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();
            if (resp.Content.Headers.ContentLength > TamanhoMaximo) throw new InvalidDataException("arquivo grande demais");
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.LongLength > TamanhoMaximo) throw new InvalidDataException("arquivo grande demais");
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            if (!hash.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("o arquivo baixado não confere com a loja (pode estar corrompido). Tente de novo mais tarde.");
            // NOVO 3.4.15: addon oficial precisa da assinatura do criador (além do hash)
            if (item.Oficial)
            {
                string sig;
                try { sig = await Http.GetStringAsync(url + ".sig"); } catch (HttpRequestException) { sig = ""; }
                if (!VerificarAssinatura(bytes, sig))
                    throw new InvalidDataException("este addon oficial não tem a assinatura do criador (ou ela não confere). Por segurança, não foi instalado.");
            }
            var tmp = Path.Combine(Path.GetTempPath(), "gmh-" + Guid.NewGuid().ToString("N") + Extensao);
            await File.WriteAllBytesAsync(tmp, bytes);
            try
            {
                var m = Ler(tmp);
                if (m.Id != item.Id) throw new InvalidDataException("o arquivo não é o addon anunciado na loja");
                return await Task.Run(() => InstalarArquivo(tmp, item.Oficial));
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static int CompararVersao(string a, string b)
        {
            static Version V(string s)
            {
                var partes = Regex.Matches(s ?? "", @"\d+").Select(x => int.TryParse(x.Value, out int n) ? Math.Min(n, 99999) : 0).Take(4).ToList();
                while (partes.Count < 2) partes.Add(0);
                return partes.Count switch { 2 => new Version(partes[0], partes[1]), 3 => new Version(partes[0], partes[1], partes[2]), _ => new Version(partes[0], partes[1], partes[2], partes[3]) };
            }
            return V(a).CompareTo(V(b));
        }

        // ---------- temas ----------
        public static List<(string id, string nome)> TemasExtras()
        {
            var l = new List<(string, string)>();
            foreach (var a in Instalados)
                foreach (var t in a.Temas) l.Add(($"addon:{a.Id}/{t.Id}", t.Nome));
            if (CustomizacaoInstalada && TemaPersonalizado() != null) l.Add(("custom", "✏ Personalizado"));
            return l;
        }

        public static TemaAddon AcharTema(string chave)
        {
            if (chave == null || !chave.StartsWith("addon:")) return null;
            var resto = chave.Substring(6);
            int barra = resto.IndexOf('/');
            if (barra <= 0) return null;
            return Achar(resto.Substring(0, barra))?.Temas.FirstOrDefault(t => t.Id == resto.Substring(barra + 1));
        }

        public static TemaAddon TemaPersonalizado()
        {
            if (!CustomizacaoInstalada) return null;
            var d = ConfigService.Atual.TemaPersonalizado;
            if (d == null || !d.TryGetValue("fundo", out var fundo) || string.IsNullOrWhiteSpace(fundo)) return null;
            return new TemaAddon
            {
                Id = "custom", Nome = "Personalizado", Fundo = fundo,
                Superficie = d.GetValueOrDefault("superficie", ""), Texto = d.GetValueOrDefault("texto", ""), Destaque = d.GetValueOrDefault("destaque", "")
            };
        }

        /// <summary>Aplica um tema de addon (e a cor de destaque que ele sugere) e salva.</summary>
        public static void UsarTema(string chave)
        {
            var t = chave == "custom" ? TemaPersonalizado() : AcharTema(chave);
            if (t == null) return;
            var c = ConfigService.Atual;
            c.Tema = chave;
            if (!string.IsNullOrWhiteSpace(t.Destaque)) { c.Accent = t.Destaque; ThemeService.AplicarAccent(t.Destaque); }
            ThemeService.AplicarTema(chave);
            ConfigService.Salvar(true);
        }

        // ---------- ações dos botões ----------
        static readonly string[] ExtensoesBloqueadas = { ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".scr", ".msi", ".msp", ".reg", ".pif", ".com", ".cpl", ".jar" };

        public static async Task Executar(AddonManifest a, AcaoAddon acao, Window dono)
        {
            if (a == null || acao == null) return;
            var alvo = (acao.Alvo ?? "").Trim();
            try
            {
                switch ((acao.Tipo ?? "").Trim().ToLowerInvariant())
                {
                    case "abrir": Abrir(a, alvo, acao.Args, dono); break;
                    case "modo":
                        {
                            var modo = ConfigService.Perfil.Modos.FirstOrDefault(m => m.Id.Equals(alvo, StringComparison.OrdinalIgnoreCase))
                                    ?? ConfigService.Perfil.Modos.FirstOrDefault(m => m.Nome.Equals(alvo, StringComparison.OrdinalIgnoreCase));
                            if (modo == null) { ToastWindow.Mostrar("Modo não encontrado", $"Crie um modo chamado “{alvo}” na tela Início.", "⚠"); return; }
                            var r = await Task.Run(() => ModeService.Ativar(modo.Id));
                            ToastWindow.Mostrar(modo.Nome, r.Resumo, "🎮");
                            break;
                        }
                    case "restaurar":
                        {
                            var r = await Task.Run(() => ModeService.Restaurar());
                            ToastWindow.Mostrar("Desktop restaurado", r.Resumo, "🖥");
                            break;
                        }
                    case "tecla":
                        {
                            await Task.Delay(150);
                            if (!InputService.TeclaEspecial(alvo))
                            {
                                var partes = alvo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                                if (partes.Length == 0 || !InputService.TeclaEspecial(partes[^1], string.Join(",", partes.Take(partes.Length - 1))))
                                    ToastWindow.Mostrar("Tecla desconhecida", alvo, "⚠");
                            }
                            break;
                        }
                    case "texto": await Task.Delay(150); InputService.DigitarTexto(alvo.Length > 2000 ? alvo.Substring(0, 2000) : alvo); break;
                    case "midia":
                        await MediaService.Acao(alvo.ToLowerInvariant() switch { "tocar" or "pausar" or "play" => "playpause", "proxima" or "próxima" => "next", "anterior" => "prev", var x => x });
                        break;
                    case "volume":
                        {
                            if (alvo.Equals("mudo", StringComparison.OrdinalIgnoreCase)) { AudioService.DefinirMudo(); break; }
                            if (int.TryParse(alvo, out int d))
                            {
                                int v = alvo.StartsWith("+") || alvo.StartsWith("-") ? AudioService.LerVolume() + d : d;
                                AudioService.DefinirVolume(Math.Clamp(v, 0, 100));
                                ToastWindow.Mostrar("Volume", $"{Math.Clamp(v, 0, 100)}%", "🔊");
                            }
                            break;
                        }
                    case "http": await HttpLocal(alvo, acao.Metodo, acao.Corpo); break;
                    default: ToastWindow.Mostrar("Ação não suportada", $"Este addon pede “{acao.Tipo}”. Atualize o GameModeHub.", "⚠"); break;
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"Addon {a.Id} ação {acao.Tipo}: {ex.Message}");
                ToastWindow.Mostrar("Não deu certo", ex.Message, "⚠");
            }
        }

        static void Abrir(AddonManifest a, string alvo, string args, Window dono)
        {
            if (alvo.Length == 0) return;
            alvo = Environment.ExpandEnvironmentVariables(alvo);
            args = Cortar(args, 500);

            if (alvo.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || alvo.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo(alvo) { UseShellExecute = true })?.Dispose();
                return;
            }

            bool ehLink = Regex.IsMatch(alvo, @"^[a-zA-Z][a-zA-Z0-9+.-]{1,30}:(?!\\)");   // steam://, discord:, ms-settings:…
            if (ehLink)
            {
                var esquema = alvo.Substring(0, alvo.IndexOf(':')).ToLowerInvariant();
                if (esquema is "file" or "javascript" or "vbscript" or "data" or "search-ms" or "ms-msdt" or "shell")
                    throw new InvalidOperationException("tipo de link bloqueado por segurança");
                args = "";
            }
            else
            {
                if (!Path.IsPathRooted(alvo)) throw new InvalidOperationException("o addon precisa indicar o caminho completo do programa");
                var cheio = Path.GetFullPath(alvo);
                if (cheio.StartsWith(Path.GetFullPath(Paths.AddonsDir), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("addons não podem abrir programas que vieram dentro deles");
                if (ExtensoesBloqueadas.Contains(Path.GetExtension(cheio).ToLowerInvariant()))
                    throw new InvalidOperationException("scripts e instaladores não podem ser abertos por addons");
                if (!File.Exists(cheio) && !Directory.Exists(cheio))
                    throw new FileNotFoundException("não encontrei no seu PC: " + cheio);
                alvo = cheio;
            }

            var chave = a.Id + "|" + alvo + (args.Length > 0 ? " " + args : "");
            var c = ConfigService.Atual;
            if (!c.AddonsPermitidos.Contains(chave))
            {
                var r = MessageBox.Show(dono,
                    $"O addon “{a.Nome}” quer abrir:\n\n{alvo}{(args.Length > 0 ? "  " + args : "")}\n\nPermitir? (Sim = este addon pode abrir isso sem perguntar de novo)",
                    "GameModeHub — permissão do addon", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return;
                c.AddonsPermitidos.Add(chave);
                ConfigService.Salvar(true);
            }
            var psi = new ProcessStartInfo(alvo) { UseShellExecute = true, ErrorDialog = false };
            if (args.Length > 0) psi.Arguments = args;
            if (File.Exists(alvo)) psi.WorkingDirectory = Path.GetDirectoryName(alvo);
            Process.Start(psi)?.Dispose();
        }

        static async Task HttpLocal(string url, string metodo, string corpo)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https") ||
                !(u.IsLoopback || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("addons só podem chamar programas do próprio PC (localhost)");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            using var req = new HttpRequestMessage((metodo ?? "GET").Trim().ToUpperInvariant() == "POST" ? HttpMethod.Post : HttpMethod.Get, u);
            if (req.Method == HttpMethod.Post) req.Content = new StringContent(corpo ?? "", Encoding.UTF8, (corpo ?? "").TrimStart().StartsWith("{") ? "application/json" : "text/plain");
            using var resp = await http.SendAsync(req);
            ToastWindow.Mostrar(resp.IsSuccessStatusCode ? "Feito" : "O programa respondeu com erro", $"{(int)resp.StatusCode} {resp.ReasonPhrase}", resp.IsSuccessStatusCode ? "✔" : "⚠");
        }
    }
}
