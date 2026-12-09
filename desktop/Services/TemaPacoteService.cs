// ======================================================================================================
//  ARQUIVO: Services/TemaPacoteService.cs
//  TEMAS em pacote (.gmhtema = zip com tema.json + wallpaper): carregar instalados, ler/validar, instalar da loja de temas (SHA-256), montar pacote no "Criar tema", salvar "meus temas", exportar, usar/desativar.
//  Ajustado(p) devolve o tema com os ajustes de vidro do usuario. Aplicacao visual: ThemeService.AplicarPacote.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    // ================= FORMATO DO PACOTE DE TEMA (.gmhtema = .zip com tema.json + imagem) =================
    // Pacotes de tema são DECLARATIVOS: só cores, estilo e uma imagem de fundo. Não trazem código.

    public sealed class TemaPacote
    {
        public int Formato { get; set; } = 1;
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public string Versao { get; set; } = "1.0";
        public string Autor { get; set; } = "";
        public string AutorLink { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string Icone { get; set; } = "🎨";
        public CoresPacote Cores { get; set; } = new();
        public EstiloPacote Estilo { get; set; } = new();
        /// <summary>Imagem de fundo (arquivo dentro do pacote: .jpg, .png ou .webp). Opcional.</summary>
        public string Wallpaper { get; set; } = "";
        public int WallpaperDesfoque { get; set; } = 20;
        public int WallpaperEscurecer { get; set; } = 25;

        [JsonIgnore] public string Pasta { get; set; } = "";
        [JsonIgnore] public bool Oficial { get; set; }
        /// <summary>Criado por você no app (Criar tema).</summary>
        [JsonIgnore] public bool Meu { get; set; }
        [JsonIgnore] public string CaminhoWallpaper => Wallpaper.Length > 0 ? Path.Combine(Pasta, Wallpaper) : "";
    }

    /// <summary>Todas as cores são "#RRGGBB" ou "#AARRGGBB" (com transparência). Só fundo e texto são obrigatórios.</summary>
    public sealed class CoresPacote
    {
        public string Fundo { get; set; } = "";
        public string Superficie { get; set; } = "";
        public string Superficie2 { get; set; } = "";
        public string Texto { get; set; } = "";
        public string Apagado { get; set; } = "";
        public string Linha { get; set; } = "";
        /// <summary>Se preenchida, a linha/borda vira um degradê (efeito de brilho do vidro).</summary>
        public string LinhaFim { get; set; } = "";
        public string Perigo { get; set; } = "";
        public string Destaque { get; set; } = "";
        /// <summary>Cartões (pode ter transparência). Com CartaoFim vira degradê do canto de cima ao de baixo.</summary>
        public string Cartao { get; set; } = "";
        public string CartaoFim { get; set; } = "";
        public string Lateral { get; set; } = "";
        public string LateralFim { get; set; } = "";
        /// <summary>NOVO 4.6: tinta (com transparência) por cima do vidro da janela. Vidro claro = branco translúcido; vazio = vidro puro.</summary>
        public string Janela { get; set; } = "";
    }

    public sealed class EstiloPacote
    {
        /// <summary>Arredondamento dos cartões (8 a 32).</summary>
        public int RaioCartao { get; set; } = 16;
        /// <summary>NOVO 4.6: fundo da janela. "" = normal; "acrilico" = vidro de verdade (desfoca o que está atrás do app, como o papel de parede do PC); "mica" = tinge com o papel de parede. Precisa do Windows 11 22H2+; em outros sistemas o tema usa a cor de fundo normal.</summary>
        public string Fundo { get; set; } = "";
    }

    public sealed class CatalogoTemas
    {
        public int Formato { get; set; } = 1;
        public List<ItemLojaTema> Temas { get; set; } = new();
    }

    public sealed class ItemLojaTema
    {
        public string Id { get; set; } = "";
        public string Nome { get; set; } = "";
        public string Versao { get; set; } = "1.0";
        public string Autor { get; set; } = "";
        public string Descricao { get; set; } = "";
        public string Icone { get; set; } = "🎨";
        public bool Oficial { get; set; }
        /// <summary>Caminho do .gmhtema no repositório da loja (ex.: "temas/gmh.vidro-liquido.gmhtema").</summary>
        public string Arquivo { get; set; } = "";
        public string Sha256 { get; set; } = "";
        /// <summary>Imagem de prévia no repositório (ex.: "temas/previews/gmh.vidro-liquido.jpg"). Opcional.</summary>
        public string Preview { get; set; } = "";
    }

    /// <summary>
    /// NOVO 4.5: loja de temas + pacotes instalados. Instalar, usar, desativar (volta tudo como estava) e remover.
    /// </summary>
    public static class TemaPacoteService
    {
        public const string Extensao = ".gmhtema";
        const long TamanhoMaximo = 25L * 1024 * 1024;
        const long ImagemMaxima = 14L * 1024 * 1024;
        static readonly Regex RxId = new(@"^[a-z0-9][a-z0-9._-]{2,63}$", RegexOptions.Compiled);
        static readonly string[] ExtImagem = { ".jpg", ".jpeg", ".png", ".webp" };

        static readonly HttpClient Http = CriarHttp();
        static HttpClient CriarHttp()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("GameModeHub/" + AppInfo.Versao);
            return h;
        }

        public static event Action Mudou;
        public static List<TemaPacote> Instalados { get; private set; } = new();
        public static TemaPacote Achar(string id) => Instalados.FirstOrDefault(t => t.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase));
        public static TemaPacote Ativo => Achar(ConfigService.Atual.TemaPacote);

        public static List<(string id, string nome)> TemasExtras() => Instalados.Select(t => ("pacote:" + t.Id, t.Nome)).ToList();

        // ---------- carregar ----------
        public static void Carregar()
        {
            var lista = new List<TemaPacote>();
            try
            {
                Directory.CreateDirectory(Paths.TemasDir);
                foreach (var dir in Directory.GetDirectories(Paths.TemasDir))
                {
                    var nome = Path.GetFileName(dir);
                    if (nome.StartsWith(".")) { try { Directory.Delete(dir, true); } catch { } continue; }
                    try
                    {
                        var t = JsonSerializer.Deserialize<TemaPacote>(File.ReadAllText(Path.Combine(dir, "tema.json")), AddonService.Json);
                        Validar(t);
                        if (!string.Equals(t.Id, nome, StringComparison.OrdinalIgnoreCase)) continue;
                        t.Pasta = dir;
                        var origem = Path.Combine(dir, ".origem");
                        var tipoOrigem = File.Exists(origem) ? File.ReadAllText(origem).Trim() : "";
                        t.Oficial = tipoOrigem == "oficial"; t.Meu = tipoOrigem == "meu";
                        if (t.Wallpaper.Length > 0 && !File.Exists(t.CaminhoWallpaper)) t.Wallpaper = "";
                        lista.Add(t);
                    }
                    catch (Exception ex) { Log.Warn($"Tema '{nome}' ignorado: {ex.Message}"); }
                }
            }
            catch (Exception ex) { Log.Warn("Temas: " + ex.Message); }
            Instalados = lista.OrderBy(t => t.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // ---------- validar ----------
        static string Cortar(string s, int max) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max) : s; }
        static string CorOk(string hex)
        {
            hex = (hex ?? "").Trim();
            if (hex.Length == 0) return "";
            if (!Regex.IsMatch(hex, "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")) throw new InvalidDataException($"cor inválida: {hex}");
            return hex;
        }

        static void Validar(TemaPacote t)
        {
            if (t == null) throw new InvalidDataException("tema.json vazio");
            t.Id = (t.Id ?? "").Trim().ToLowerInvariant();
            if (!RxId.IsMatch(t.Id)) throw new InvalidDataException("id inválido (use letras minúsculas, números, ponto ou traço)");
            t.Nome = Cortar(t.Nome, 32);
            if (t.Nome.Length == 0) throw new InvalidDataException("o tema precisa de um nome");
            t.Versao = Cortar(t.Versao, 16); t.Autor = Cortar(t.Autor, 40); t.Descricao = Cortar(t.Descricao, 300);
            t.Icone = Cortar(t.Icone, 4); if (t.Icone.Length == 0) t.Icone = "🎨";
            t.AutorLink = (t.AutorLink ?? "").StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? t.AutorLink.Trim() : "";
            t.Cores ??= new(); t.Estilo ??= new();
            var c = t.Cores;
            c.Fundo = CorOk(c.Fundo); c.Superficie = CorOk(c.Superficie); c.Superficie2 = CorOk(c.Superficie2); c.Texto = CorOk(c.Texto);
            c.Apagado = CorOk(c.Apagado); c.Linha = CorOk(c.Linha); c.LinhaFim = CorOk(c.LinhaFim); c.Perigo = CorOk(c.Perigo);
            c.Destaque = CorOk(c.Destaque); c.Cartao = CorOk(c.Cartao); c.CartaoFim = CorOk(c.CartaoFim); c.Lateral = CorOk(c.Lateral); c.LateralFim = CorOk(c.LateralFim); c.Janela = CorOk(c.Janela);
            if (c.Fundo.Length == 0 || c.Texto.Length == 0) throw new InvalidDataException("o tema precisa de pelo menos as cores 'fundo' e 'texto'");
            t.Estilo.RaioCartao = Math.Clamp(t.Estilo.RaioCartao, 8, 32);
            t.Estilo.Fundo = (t.Estilo.Fundo ?? "").Trim().ToLowerInvariant();
            if (t.Estilo.Fundo != "acrilico" && t.Estilo.Fundo != "mica") t.Estilo.Fundo = "";   // valor desconhecido = janela normal
            t.Wallpaper = (t.Wallpaper ?? "").Trim();
            if (t.Wallpaper.Length > 0)
            {
                if (t.Wallpaper != Path.GetFileName(t.Wallpaper) || t.Wallpaper.StartsWith(".") || !ExtImagem.Contains(Path.GetExtension(t.Wallpaper).ToLowerInvariant()))
                    throw new InvalidDataException("imagem de fundo inválida (use .jpg, .png ou .webp na raiz do pacote)");
            }
            t.WallpaperDesfoque = Math.Clamp(t.WallpaperDesfoque, 0, 100);
            t.WallpaperEscurecer = Math.Clamp(t.WallpaperEscurecer, 0, 100);
        }

        public static TemaPacote Ler(string arquivo)
        {
            using var z = ZipFile.OpenRead(arquivo);
            var e = z.GetEntry("tema.json") ?? throw new InvalidDataException("não é um tema do GameModeHub (falta o tema.json)");
            if (e.Length > 128 * 1024) throw new InvalidDataException("tema.json grande demais");
            using var r = new StreamReader(e.Open(), Encoding.UTF8);
            var t = JsonSerializer.Deserialize<TemaPacote>(r.ReadToEnd(), AddonService.Json);
            Validar(t);
            return t;
        }

        // ---------- criar o seu próprio tema (Criar tema) ----------

        /// <summary>Tudo o que a janela "Criar tema" mostra. Fica salvo junto do tema (criador.json) para você poder editar depois.</summary>
        public sealed class EstadoCriador
        {
            public string Nome { get; set; } = "";
            public string Autor { get; set; } = "";
            public string Icone { get; set; } = "🎨";
            public string Descricao { get; set; } = "";
            public bool Vidro { get; set; } = true;
            public string Fundo { get; set; } = "#0A0F26";
            public string Texto { get; set; } = "#FFFFFF";
            public string Destaque { get; set; } = "#4F86FF";
            public string CorCartao { get; set; } = "#FFFFFF";
            public int OpacidadeCartao { get; set; } = 26;
            public bool Brilho { get; set; } = true;
            public int Raio { get; set; } = 22;
            public int Desfoque { get; set; } = 0;
            public int Escurecer { get; set; } = 12;
            public bool TemImagem { get; set; }
            /// <summary>NOVO 4.6: janela transparente (acrílico do Windows 11): mostra o papel de parede do PC por trás do app, desfocado.</summary>
            public bool Transparente { get; set; }
        }

        public static string Slug(string s)
        {
            var norm = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var ch in norm)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(ch);
            var r = Regex.Replace(sb.ToString().ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            return r.Length > 28 ? r.Substring(0, 28).Trim('-') : r;
        }

        /// <summary>id no formato "autor.nome" (ex.: "joao.meu-tema"). Sem autor usa "meu".</summary>
        public static string IdDoTema(string autor, string nome)
        {
            var a = Slug(autor); if (a.Length == 0) a = "meu";
            var n = Slug(nome); if (n.Length == 0) n = "tema";
            var id = a + "." + n;
            while (id.Length < 3) id += "x";
            return id;
        }

        /// <summary>Monta o pacote a partir do que foi escolhido na janela "Criar tema" (cores, vidro, raio, imagem).</summary>
        public static TemaPacote MontarPacote(EstadoCriador e, string imagem)
        {
            string A(string hex, int pct)   // aplica transparência (0–100 %) a "#RRGGBB"
            {
                var c = ThemeService.CorDe(hex, System.Windows.Media.Colors.White);
                return $"#{(int)Math.Round(255 * Math.Clamp(pct, 0, 100) / 100.0):X2}{c.R:X2}{c.G:X2}{c.B:X2}";
            }
            var fundo = ThemeService.CorDe(e.Fundo, System.Windows.Media.Colors.Black);
            var texto = ThemeService.CorDe(e.Texto, System.Windows.Media.Colors.White);
            string Rgb(System.Windows.Media.Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            var t = new TemaPacote
            {
                Id = IdDoTema(e.Autor, e.Nome), Nome = e.Nome.Trim(), Autor = e.Autor.Trim(), Descricao = e.Descricao.Trim(), Icone = e.Icone, Versao = "1.0",
                Estilo = new EstiloPacote { RaioCartao = e.Raio, Fundo = e.Transparente ? "acrilico" : "" },
                Wallpaper = imagem, WallpaperDesfoque = e.Desfoque, WallpaperEscurecer = e.Escurecer,
                Cores = new CoresPacote
                {
                    Fundo = Rgb(fundo), Texto = Rgb(texto), Destaque = Rgb(ThemeService.CorDe(e.Destaque, System.Windows.Media.Colors.SeaGreen)),
                    Superficie = Rgb(ThemeService.Misturar(fundo, e.Vidro ? System.Windows.Media.Colors.White : texto, 0.10)),
                    Apagado = Rgb(ThemeService.Misturar(texto, fundo, 0.30)),
                    Cartao = A(e.CorCartao, e.OpacidadeCartao),
                    CartaoFim = e.Brilho ? A(e.CorCartao, (int)(e.OpacidadeCartao * 0.35)) : "",
                    Lateral = A(e.CorCartao, (int)(e.OpacidadeCartao * (e.Vidro ? 0.8 : 1.0))),
                    LateralFim = e.Brilho ? A(e.CorCartao, (int)(e.OpacidadeCartao * 0.3)) : "",
                    Linha = e.Brilho ? A("#FFFFFF", 55) : A(Rgb(texto), 16),
                    LinhaFim = e.Brilho ? A("#FFFFFF", 10) : "",
                    Superficie2 = A(e.CorCartao, Math.Min(100, (int)(e.OpacidadeCartao * 1.2) + 4)),
                    Janela = e.Transparente && ThemeService.Luminancia(fundo) > 0.5 ? A(Rgb(fundo), 72) : ""
                }
            };
            return t;
        }

        static void Gravar(TemaPacote t, string pasta, byte[] imagem, string estadoJson)
        {
            File.WriteAllText(Path.Combine(pasta, "tema.json"), JsonSerializer.Serialize(t, AddonService.Json), new UTF8Encoding(false));
            if (imagem != null && t.Wallpaper.Length > 0) File.WriteAllBytes(Path.Combine(pasta, t.Wallpaper), imagem);
            if (estadoJson != null) File.WriteAllText(Path.Combine(pasta, "criador.json"), estadoJson, new UTF8Encoding(false));
        }

        /// <summary>Salva o tema criado na lista "Meus temas" (sem passar pela loja) e, se já estava em uso, reaplica.</summary>
        public static TemaPacote SalvarMeu(EstadoCriador e, byte[] imagemJpg, string idAntigo = null)
        {
            var t = MontarPacote(e, imagemJpg != null ? "wallpaper.jpg" : "");
            Validar(t);
            Directory.CreateDirectory(Paths.TemasDir);
            var tmp = Path.Combine(Paths.TemasDir, ".tmp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                Gravar(t, tmp, imagemJpg, JsonSerializer.Serialize(e, AddonService.Json));
                File.WriteAllText(Path.Combine(tmp, ".origem"), "meu");
                var existente = Achar(t.Id);
                if (existente != null && !existente.Meu) throw new InvalidDataException("já existe um tema da loja com esse nome e autor. Mude o nome do seu tema.");
                bool emUso = string.Equals(ConfigService.Atual.TemaPacote, t.Id, StringComparison.OrdinalIgnoreCase)
                          || (idAntigo != null && string.Equals(ConfigService.Atual.TemaPacote, idAntigo, StringComparison.OrdinalIgnoreCase));
                if (idAntigo != null && !idAntigo.Equals(t.Id, StringComparison.OrdinalIgnoreCase) && Achar(idAntigo) is { Meu: true })
                    Remover(idAntigo);                  // renomeou: tira o antigo (desativa se estava em uso)
                var destino = Path.Combine(Paths.TemasDir, t.Id);
                if (Directory.Exists(destino))
                {
                    var velho = Path.Combine(Paths.TemasDir, ".old-" + Guid.NewGuid().ToString("N"));
                    Directory.Move(destino, velho);
                    try { Directory.Delete(velho, true); } catch { }
                }
                Directory.Move(tmp, destino);
                Carregar();
                Log.Info("Tema criado: " + t.Id);
                Usar(t.Id);                             // salvar já usa o tema (ou reaplica, se estava em uso)
                return Achar(t.Id) ?? t;
            }
            catch { try { Directory.Delete(tmp, true); } catch { } throw; }
        }

        /// <summary>O estado salvo do criador (para o botão "Editar" dos temas feitos aqui). Null se não existir.</summary>
        public static EstadoCriador LerEstado(TemaPacote t)
        {
            try
            {
                var f = Path.Combine(t.Pasta, "criador.json");
                return File.Exists(f) ? JsonSerializer.Deserialize<EstadoCriador>(File.ReadAllText(f), AddonService.Json) : null;
            }
            catch { return null; }
        }

        /// <summary>Gera o arquivo .gmhtema (tema.json + imagem + prévia) para postar na loja. Confere se o app consegue abri-lo.</summary>
        public static string Exportar(EstadoCriador e, byte[] imagemJpg, byte[] previaJpg, string pastaDestino)
        {
            var t = MontarPacote(e, imagemJpg != null ? "wallpaper.jpg" : "");
            Validar(t);
            Directory.CreateDirectory(pastaDestino);
            var tmp = Path.Combine(Path.GetTempPath(), "gmh-exp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                Gravar(t, tmp, imagemJpg, null);
                if (previaJpg != null) File.WriteAllBytes(Path.Combine(tmp, "preview.jpg"), previaJpg);
                var zip = Path.Combine(pastaDestino, t.Id + Extensao);
                if (File.Exists(zip)) File.Delete(zip);
                ZipFile.CreateFromDirectory(tmp, zip);
                if (new FileInfo(zip).Length > TamanhoMaximo) { File.Delete(zip); throw new InvalidDataException("o tema ficou grande demais (máx. 25 MB). Use uma imagem menor."); }
                Ler(zip);   // se o app não consegue abrir, a loja também não conseguiria
                return zip;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        // ---------- instalar ----------
        public static TemaPacote InstalarArquivo(string arquivo, bool oficial)
        {
            if (new FileInfo(arquivo).Length > TamanhoMaximo) throw new InvalidDataException("arquivo grande demais (máx. 25 MB)");
            var t = Ler(arquivo);
            Directory.CreateDirectory(Paths.TemasDir);
            var tmp = Path.Combine(Paths.TemasDir, ".tmp-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                using (var z = ZipFile.OpenRead(arquivo))
                {
                    long total = 0;
                    foreach (var e in z.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;
                        var rel = e.FullName.Replace('\\', '/');
                        if (rel.Contains('/') || rel.StartsWith(".")) continue;            // só arquivos na raiz do pacote
                        var ext = Path.GetExtension(rel).ToLowerInvariant();
                        bool permitido = rel == "tema.json" || ExtImagem.Contains(ext);       // nada de programas ou scripts
                        if (!permitido) continue;
                        if (e.Length > ImagemMaxima) throw new InvalidDataException("arquivo grande demais dentro do tema");
                        total += e.Length;
                        if (total > 40L * 1024 * 1024) throw new InvalidDataException("tema grande demais depois de extraído");
                        e.ExtractToFile(Path.Combine(tmp, rel), true);
                    }
                }
                if (t.Wallpaper.Length > 0)
                {
                    var img = Path.Combine(tmp, t.Wallpaper);
                    if (!File.Exists(img)) throw new InvalidDataException($"a imagem '{t.Wallpaper}' não está dentro do tema");
                    if (WallpaperService.Carregar(img, 0, 64) == null) throw new InvalidDataException("a imagem de fundo do tema não abre");
                }
                File.WriteAllText(Path.Combine(tmp, ".origem"), oficial ? "oficial" : "comunidade");
                var destino = Path.Combine(Paths.TemasDir, t.Id);
                bool emUso = string.Equals(ConfigService.Atual.TemaPacote, t.Id, StringComparison.OrdinalIgnoreCase);
                if (Directory.Exists(destino))
                {
                    var velho = Path.Combine(Paths.TemasDir, ".old-" + Guid.NewGuid().ToString("N"));
                    Directory.Move(destino, velho);
                    try { Directory.Delete(velho, true); } catch { }
                }
                Directory.Move(tmp, destino);
                Log.Info($"Tema instalado: {t.Id} {t.Versao} ({(oficial ? "oficial" : "comunidade")})");
                Carregar();
                if (emUso) System.Windows.Application.Current.Dispatcher.Invoke(() => Usar(t.Id));   // atualização do tema em uso: reaplica na thread da tela (aqui estamos em segundo plano)
                else Mudou?.Invoke();
            }
            catch { try { Directory.Delete(tmp, true); } catch { } throw; }
            return t;
        }

        // ---------- usar / desativar / remover ----------
        public static void Usar(string id)
        {
            var t = Achar(id) ?? throw new InvalidOperationException("tema não encontrado");
            var c = ConfigService.Atual;
            if (c.TemaPacote.Length == 0)
                c.PacoteAntes = new AntesDoPacote
                {
                    Tema = c.Tema.StartsWith("pacote:", StringComparison.Ordinal) ? "Dark" : c.Tema, Accent = c.Accent, WallpaperPath = c.WallpaperPath,
                    Desfoque = c.DesfoqueWallpaper, Fosco = c.NivelFoscoWallpaper, Tinting = c.TintingWallpaperAtivo
                };
            c.TemaPacote = t.Id;
            c.Tema = "pacote:" + t.Id;
            if (t.Wallpaper.Length > 0)
            {
                c.WallpaperPath = t.CaminhoWallpaper;
                c.DesfoqueWallpaper = t.WallpaperDesfoque;
                c.NivelFoscoWallpaper = t.WallpaperEscurecer;
                c.TintingWallpaperAtivo = true;
            }
            else if (t.Estilo.Fundo.Length > 0 && ThemeService.SuportaVidroReal)
                c.WallpaperPath = "";   // vidro de verdade: sem imagem do app, para o papel de parede do PC aparecer por trás ("Desativar" devolve a imagem de antes)
            if (t.Cores.Destaque.Length > 0) { c.Accent = t.Cores.Destaque.Length == 9 ? "#" + t.Cores.Destaque.Substring(3) : t.Cores.Destaque; ThemeService.AplicarAccent(c.Accent); }
            ThemeService.AplicarTema(c.Tema);
            ConfigService.Salvar(true);
            Log.Info("Tema em uso: " + t.Id);
            Mudou?.Invoke();
        }

        // ---------- ajuste de transparência dos temas de vidro (botão ⚙) ----------

        /// <summary>Temas de vidro transparente (acrílico/mica) têm o botão ⚙ de ajustes.</summary>
        public static bool TemAjusteVidro(TemaPacote t) => t.Estilo.Fundo.Length > 0 && ThemeService.SuportaVidroReal;
        public static bool FundoClaro(TemaPacote t) => ThemeService.Luminancia(ThemeService.CorDe(t.Cores.Fundo, System.Windows.Media.Colors.Black)) > 0.5;

        public static AjusteVidro AjusteDe(string id) =>
            ConfigService.Atual.AjustesVidro.TryGetValue(id ?? "", out var a) && a != null ? a : new AjusteVidro();

        /// <summary>Quanto de tinta (0–100 %) o tema traz por padrão sobre o vidro da janela.</summary>
        public static int JanelaPadraoPct(TemaPacote t) =>
            t.Cores.Janela.Length == 9 ? (int)Math.Round(Convert.ToInt32(t.Cores.Janela.Substring(1, 2), 16) * 100 / 255.0) : t.Cores.Janela.Length == 7 ? 100 : 0;

        /// <summary>Guarda o ajuste e, se o tema está em uso, aplica na hora (a janela muda ao vivo). cartoes: 20–200 %; janela: 0–100 % ou -1 (padrão).</summary>
        public static void DefinirAjuste(string id, int cartoes, int janela)
        {
            var c = ConfigService.Atual;
            c.AjustesVidro[id] = new AjusteVidro { Cartoes = Math.Clamp(cartoes, 20, 200), Janela = janela < 0 ? -1 : Math.Clamp(janela, 0, 100) };
            ConfigService.Salvar();
            if (string.Equals(c.TemaPacote, id, StringComparison.OrdinalIgnoreCase)) ThemeService.AplicarTema(c.Tema);
        }

        public static void RestaurarAjuste(string id)
        {
            var c = ConfigService.Atual;
            if (!c.AjustesVidro.Remove(id)) return;
            ConfigService.Salvar();
            if (string.Equals(c.TemaPacote, id, StringComparison.OrdinalIgnoreCase)) ThemeService.AplicarTema(c.Tema);
        }

        static string Esc(string hex, double k)
        {
            if (string.IsNullOrEmpty(hex)) return "";
            int a = hex.Length == 9 ? Convert.ToInt32(hex.Substring(1, 2), 16) : 255;
            int a2 = Math.Clamp((int)Math.Round(a * k), 0, 255);
            return "#" + a2.ToString("X2") + hex.Substring(hex.Length - 6);
        }

        /// <summary>Cópia do tema com os ajustes do usuário aplicados (é o que o app usa de verdade). Sem ajuste, devolve o próprio tema.</summary>
        public static TemaPacote Ajustado(TemaPacote t)
        {
            if (t.Estilo.Fundo.Length == 0) return t;
            var a = AjusteDe(t.Id);
            if (a.Cartoes == 100 && a.Janela < 0) return t;
            double k = a.Cartoes / 100.0;
            var n = new CoresPacote();
            foreach (var p in typeof(CoresPacote).GetProperties()) p.SetValue(n, p.GetValue(t.Cores));
            n.Cartao = Esc(t.Cores.Cartao, k); n.CartaoFim = Esc(t.Cores.CartaoFim, k);
            n.Lateral = Esc(t.Cores.Lateral, k); n.LateralFim = Esc(t.Cores.LateralFim, k);
            n.Superficie2 = Esc(t.Cores.Superficie2, k);
            if (a.Janela >= 0)
            {
                string rgb = (t.Cores.Janela.Length >= 7 ? t.Cores.Janela : t.Cores.Fundo).Substring((t.Cores.Janela.Length >= 7 ? t.Cores.Janela : t.Cores.Fundo).Length - 6);
                int al = (int)Math.Round(a.Janela * 255 / 100.0);
                n.Janela = al <= 0 ? "" : "#" + al.ToString("X2") + rgb;
            }
            var c = new TemaPacote { Cores = n };
            foreach (var p in typeof(TemaPacote).GetProperties().Where(p => p.CanWrite && p.Name != nameof(TemaPacote.Cores))) p.SetValue(c, p.GetValue(t));
            return c;
        }

        /// <summary>Volta tema, cor de destaque e papel de parede para o que estava antes de ativar o pacote.</summary>
        public static void Desativar()
        {
            var c = ConfigService.Atual;
            if (c.TemaPacote.Length == 0) return;
            var a = c.PacoteAntes ?? new AntesDoPacote();
            c.TemaPacote = "";
            c.Tema = string.IsNullOrWhiteSpace(a.Tema) ? "Dark" : a.Tema;
            if (!string.IsNullOrWhiteSpace(a.Accent)) { c.Accent = a.Accent; ThemeService.AplicarAccent(c.Accent); }
            c.WallpaperPath = a.WallpaperPath ?? "";
            c.DesfoqueWallpaper = a.Desfoque; c.NivelFoscoWallpaper = a.Fosco; c.TintingWallpaperAtivo = a.Tinting;
            c.PacoteAntes = new();
            ThemeService.AplicarTema(c.Tema);
            ConfigService.Salvar(true);
            Log.Info("Tema desativado");
            Mudou?.Invoke();
        }

        public static void Remover(string id)
        {
            var t = Achar(id);
            if (t == null) return;
            if (string.Equals(ConfigService.Atual.TemaPacote, t.Id, StringComparison.OrdinalIgnoreCase)) Desativar();
            var velho = Path.Combine(Paths.TemasDir, ".old-" + Guid.NewGuid().ToString("N"));
            Directory.Move(t.Pasta, velho);
            try { Directory.Delete(velho, true); } catch { }
            Log.Info("Tema removido: " + t.Id);
            Carregar();
            Mudou?.Invoke();
        }

        // ---------- loja ----------
        /// <summary>GMH_LOJA_TEMAS_LOCAL=&lt;pasta&gt;: usa uma cópia local da loja (só para testes).</summary>
        static string LojaLocal => Environment.GetEnvironmentVariable("GMH_LOJA_TEMAS_LOCAL");

        static async Task<byte[]> LerBytes(string relativo, long maximo)
        {
            relativo = relativo.Replace('\\', '/').TrimStart('/');
            if (relativo.Contains("..") || relativo.Contains(':')) throw new InvalidDataException("caminho inválido");
            var local = LojaLocal;
            if (!string.IsNullOrWhiteSpace(local))
            {
                var f = Path.Combine(local, relativo.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(f)) throw new FileNotFoundException(relativo);
                var b = await File.ReadAllBytesAsync(f);
                if (b.LongLength > maximo) throw new InvalidDataException("arquivo grande demais");
                return b;
            }
            using var resp = await Http.GetAsync(AddonService.BaseLoja + relativo, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();
            if (resp.Content.Headers.ContentLength > maximo) throw new InvalidDataException("arquivo grande demais");
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.LongLength > maximo) throw new InvalidDataException("arquivo grande demais");
            return bytes;
        }

        public static async Task<List<ItemLojaTema>> LerLoja()
        {
            var json = Encoding.UTF8.GetString(await LerBytes("temas/catalogo.json", 512 * 1024));
            var cat = JsonSerializer.Deserialize<CatalogoTemas>(json, AddonService.Json) ?? new CatalogoTemas();
            var lista = new List<ItemLojaTema>();
            foreach (var i in cat.Temas ?? new())
            {
                if (i == null || !RxId.IsMatch((i.Id ?? "").ToLowerInvariant())) continue;
                if (string.IsNullOrWhiteSpace(i.Arquivo) || i.Arquivo.Contains("..") || i.Arquivo.Contains(':')) continue;
                if (!Regex.IsMatch(i.Sha256 ?? "", "^[0-9a-fA-F]{64}$")) continue;          // sem hash não entra
                i.Id = i.Id.ToLowerInvariant();
                i.Nome = Cortar(i.Nome, 32); i.Autor = Cortar(i.Autor, 40); i.Descricao = Cortar(i.Descricao, 300);
                i.Icone = Cortar(i.Icone, 4); if (i.Icone.Length == 0) i.Icone = "🎨";
                if ((i.Preview ?? "").Contains("..") || (i.Preview ?? "").Contains(':')) i.Preview = "";
                lista.Add(i);
            }
            return lista;
        }

        public static async Task<byte[]> BaixarPrevia(ItemLojaTema i)
        {
            if (string.IsNullOrWhiteSpace(i.Preview)) return null;
            try { return await LerBytes(i.Preview, 3L * 1024 * 1024); } catch { return null; }
        }

        public static async Task<TemaPacote> BaixarDaLoja(ItemLojaTema item)
        {
            var bytes = await LerBytes(item.Arquivo, TamanhoMaximo);
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            if (!hash.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("o arquivo baixado não confere com a loja (pode estar corrompido). Tente de novo mais tarde.");
            var tmp = Path.Combine(Path.GetTempPath(), "gmh-" + Guid.NewGuid().ToString("N") + Extensao);
            await File.WriteAllBytesAsync(tmp, bytes);
            try
            {
                var t = Ler(tmp);
                if (t.Id != item.Id) throw new InvalidDataException("o arquivo não é o tema anunciado na loja");
                return await Task.Run(() => InstalarArquivo(tmp, item.Oficial));
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
    }
}
