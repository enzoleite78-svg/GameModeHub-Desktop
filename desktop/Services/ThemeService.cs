// ======================================================================================================
//  ARQUIVO: Services/ThemeService.cs
//  Aplica temas e cores na interface (recursos dinamicos "DynamicResource"): temas internos, personalizado, de addon e de pacote; cor de destaque; barra de titulo; vidro real (acrilico/mica no Windows 11) via AplicarVidroReal.
//  Tambem contem WallpaperService (carregar papel de parede com desfoque).
// ======================================================================================================
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class ThemeService
    {
        /// <summary>NOVO 4.1: temas (a v3 tinha temas; o remake só tinha o escuro).</summary>
        public static readonly (string id, string nome)[] Temas =
        {
            ("Dark", "Escuro"), ("OLED", "OLED"), ("DarkBlue", "Azul-noite"), ("Light", "Claro")
        };

        public static string TemaAtual { get; private set; } = "Dark";
        public static bool Escuro => _temaEscuro;

        /// <summary>Aceita os nomes da v3 ("Dark Blue", "Light Purple"…) e devolve um dos temas atuais.</summary>
        public static string Normalizar(string tema)
        {
            tema ??= "";
            if (tema.StartsWith("Light", StringComparison.OrdinalIgnoreCase) || tema.Equals("Claro", StringComparison.OrdinalIgnoreCase)) return "Light";
            if (tema.Equals("OLED", StringComparison.OrdinalIgnoreCase)) return "OLED";
            if (tema.IndexOf("Blue", StringComparison.OrdinalIgnoreCase) >= 0 || tema.IndexOf("Azul", StringComparison.OrdinalIgnoreCase) >= 0) return "DarkBlue";
            return "Dark";
        }

        public static void AplicarTema(string tema)
        {
#if LITE
            tema = Normalizar(tema) == "Light" ? "Light" : "Dark";   // a Lite só tem claro e escuro
#else
            // NOVO 4.4: pacote de tema da loja de temas ("pacote:<id>")
            if (tema != null && tema.StartsWith("pacote:", StringComparison.Ordinal))
            {
                var pac = TemaPacoteService.Achar(tema.Substring(7));
                if (pac != null) { AplicarPacote(pac); return; }
                Log.Warn("Pacote de tema não encontrado: " + tema);
                tema = "Dark";
            }
            // NOVO 4.3: tema personalizado ("custom") e temas de addons ("addon:<id>/<tema>")
            if (tema != null && (tema == "custom" || tema.StartsWith("addon:", StringComparison.Ordinal)))
            {
                var def = tema == "custom" ? AddonService.TemaPersonalizado() : AddonService.AcharTema(tema);
                if (def != null) { AplicarCores(tema, Derivar(def)); return; }
                tema = "Dark";   // addon removido → volta ao escuro
            }
#endif
            TemaAtual = Normalizar(tema);
            string[] cores = TemaAtual switch
            {
                //            Bg         Surface    Surface2   Card         Line       Text       Muted      Sidebar      Toast        Danger
                "OLED" =>     new[] { "#000000", "#0B0C0E", "#17181C", "#E60B0C0E", "#22242A", "#F2F3F5", "#8A8F99", "#F2050506", "#F20B0C0E", "#FF5C5C" },
                "DarkBlue" => new[] { "#0B1020", "#121A2E", "#1A2440", "#E6121A2E", "#26304A", "#E6EAF5", "#8C97B2", "#E60A0F1D", "#F2121A2E", "#FF6B6B" },
                "Light" =>    new[] { "#F3F4F7", "#FFFFFF", "#E8EAEF", "#F2FFFFFF", "#D7DAE2", "#15171C", "#5F6675", "#F2FAFAFC", "#F7FFFFFF", "#D93636" },
                _ =>          new[] { "#0F1115", "#171A21", "#1F232C", "#E6171A21", "#2A2F3A", "#E8EAF0", "#8B93A3", "#E60C0E12", "#F0171A21", "#FF5C5C" },
            };
            AplicarCores(TemaAtual, cores.Select(h => (Color)ColorConverter.ConvertFromString(h)).ToArray());
        }

        private static bool _temaEscuro = true;

        private static void AplicarCores(string id, Color[] cores, System.Collections.Generic.Dictionary<string, Brush> extras = null, int raio = 16, string fundo = "", string janela = "")
        {
            TemaAtual = id;
            _temaEscuro = Luminancia(cores[0]) < 0.5;
            string[] chaves = { "BgBrush", "SurfaceBrush", "Surface2Brush", "CardBrush", "LineBrush", "TextBrush", "MutedBrush", "SidebarBrush", "ToastBrush", "DangerBrush" };
            var res = Application.Current.Resources;
            for (int i = 0; i < chaves.Length; i++)
                res[chaves[i]] = Congelado(new SolidColorBrush(cores[i]));
            res["SelecaoBrush"] = Congelado(new SolidColorBrush(Escuro ? Colors.White : Color.FromRgb(0x15, 0x17, 0x1C)));
            if (extras != null) foreach (var kv in extras) res[kv.Key] = kv.Value;     // NOVO 4.4: vidro (degradês e transparência)
            res["RaioCard"] = new CornerRadius(raio);
            // NOVO 4.6: vidro de verdade (acrílico/mica): a janela principal fica transparente e o Windows desfoca o que está atrás dela
            _backdrop = !string.IsNullOrEmpty(fundo) && SuportaVidroReal ? fundo : "";
            _janelaTinta = _backdrop.Length > 0 && !string.IsNullOrEmpty(janela) ? CorDe(janela, Colors.Transparent) : Colors.Transparent;
            res["JanelaBrush"] = _backdrop.Length == 0 ? res["BgBrush"] : _janelaTinta.A > 0 ? Congelado(new SolidColorBrush(_janelaTinta)) : Brushes.Transparent;
            foreach (Window w in Application.Current.Windows) AplicarBarraTitulo(w);
        }

#if !LITE
        /// <summary>NOVO 4.4: aplica um pacote da loja de temas (cores, vidro com transparência/degradê e arredondamento).</summary>
        public static void AplicarPacote(TemaPacote p)
        {
            p = TemaPacoteService.Ajustado(p);   // NOVO 4.6.1: transparência escolhida pelo usuário (botão ⚙)
            AplicarCores("pacote:" + p.Id, CoresDoPacote(p), PincelsDoPacote(p), p.Estilo.RaioCartao, p.Estilo.Fundo, p.Cores.Janela);
        }

        /// <summary>As 10 cores base do app para um pacote (também usado na prévia do criador de temas).</summary>
        public static Color[] CoresDoPacote(TemaPacote p)
        {
            var c = p.Cores;
            return Derivar(new TemaAddon { Fundo = c.Fundo, Superficie = c.Superficie, Superficie2 = c.Superficie2, Texto = c.Texto, Apagado = c.Apagado, Linha = c.Linha, Perigo = c.Perigo });
        }

        /// <summary>Pincéis de vidro (cartão, barra lateral, borda, superfície 2) — com transparência e degradê quando o pacote pede.</summary>
        public static System.Collections.Generic.Dictionary<string, Brush> PincelsDoPacote(TemaPacote p)
        {
            var c = p.Cores;
            var extras = new System.Collections.Generic.Dictionary<string, Brush>();
            if (c.Cartao.Length > 0) extras["CardBrush"] = Pincel(c.Cartao, c.CartaoFim);
            if (c.Lateral.Length > 0) extras["SidebarBrush"] = Pincel(c.Lateral, c.LateralFim);
            if (c.Linha.Length > 0) extras["LineBrush"] = Pincel(c.Linha, c.LinhaFim);
            if (c.Superficie2.Length > 0) extras["Surface2Brush"] = Pincel(c.Superficie2, "");
            return extras;
        }

        /// <summary>Cor sólida, ou degradê diagonal (canto de cima à esquerda → canto de baixo à direita) se "fim" estiver preenchido.</summary>
        public static Brush Pincel(string ini, string fim)
        {
            var a = CorDe(ini, Colors.Transparent);
            if (string.IsNullOrEmpty(fim)) return Congelado(new SolidColorBrush(a));
            var g = new LinearGradientBrush(a, CorDe(fim, a), new Point(0, 0), new Point(1, 1));
            g.Freeze(); return g;
        }

        /// <summary>NOVO 4.3: monta as 10 cores do app a partir de poucas cores (fundo, superfície, texto…).</summary>
        public static Color[] Derivar(TemaAddon t)
        {
            var fundo = CorDe(t.Fundo, Color.FromRgb(0x0F, 0x11, 0x15));
            var sup = CorDe(t.Superficie, Misturar(fundo, Colors.White, 0.06));
            var texto = CorDe(t.Texto, Luminancia(fundo) < 0.5 ? Color.FromRgb(0xE8, 0xEA, 0xF0) : Color.FromRgb(0x15, 0x17, 0x1C));
            bool escuro = Luminancia(fundo) < 0.5;
            var sup2 = CorDe(t.Superficie2, Misturar(sup, escuro ? Colors.White : Colors.Black, 0.05));
            var linha = CorDe(t.Linha, Misturar(sup, texto, 0.12));
            var apagado = CorDe(t.Apagado, Misturar(texto, fundo, 0.42));
            var perigo = CorDe(t.Perigo, escuro ? Color.FromRgb(0xFF, 0x5C, 0x5C) : Color.FromRgb(0xD9, 0x36, 0x36));
            var lateral = Misturar(fundo, Colors.Black, escuro ? 0.25 : 0.02);
            return new[]
            {
                fundo, sup, sup2, Alfa(sup, 0xE6), linha, texto, apagado, Alfa(lateral, escuro ? (byte)0xE6 : (byte)0xF2), Alfa(sup, 0xF0), perigo
            };
        }

#endif

        public static double Luminancia(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        public static Color Misturar(Color a, Color b, double t) =>
            Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        private static Color Alfa(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        public static void AplicarAccent(string hex)
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(hex) ? "#3DDC84" : hex);
                var res = Application.Current.Resources;
                res["AccentColor"] = c;
                res["AccentBrush"] = Congelado(new SolidColorBrush(c));
                res["AccentSoftBrush"] = Congelado(new SolidColorBrush(Color.FromArgb(0x30, c.R, c.G, c.B)));
                // texto sobre o accent: escuro se a cor é clara
                double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
                res["OnAccentBrush"] = Congelado(new SolidColorBrush(lum > 0.55 ? Color.FromRgb(6, 20, 12) : Colors.White));
            }
            catch (Exception ex) { Log.Warn("Accent inválido: " + ex.Message); }
        }

        // ---------- NOVO 4.6: vidro de verdade ----------
        static string _backdrop = "";
        static Color _janelaTinta = Colors.Transparent;
        static int _tipoAplicado;   // 0 = nenhum, 2 = mica, 3 = acrílico (o que já foi ligado na janela principal)
        /// <summary>O fundo acrílico/mica só existe no Windows 11 22H2 (build 22621) ou mais novo.</summary>
        public static bool SuportaVidroReal => Environment.OSVersion.Version.Build >= 22621;
        public static bool VidroRealAtivo => _backdrop.Length > 0;

        /// <summary>Liga (ou desliga) o fundo transparente da janela principal. Fora do Windows 11 22H2+ nada acontece e a janela fica normal.</summary>
        static void AplicarVidroReal(Window w, IntPtr h)
        {
            try
            {
                var fonte = HwndSource.FromHwnd(h);
                if (_backdrop.Length > 0)
                {
                    if (fonte?.CompositionTarget != null) fonte.CompositionTarget.BackgroundColor = Colors.Transparent;
                    var m = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    Native.DwmExtendFrameIntoClientArea(h, ref m);
                    int tipo = _backdrop == "mica" ? 2 : 3;
                    if (_tipoAplicado != tipo)    // só liga o vidro se mudou (mexer nos controles de transparência não pode piscar a janela)
                    {
                        Native.DwmSetWindowAttribute(h, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref tipo, 4);
                        _tipoAplicado = tipo;
                    }
                    int cor = unchecked((int)0xFFFFFFFF);                         // padrão: barra de título com o vidro do sistema
                    if (_janelaTinta.A >= 0x70 && Luminancia(_janelaTinta) > 0.6)  // vidro claro: o Windows (escuro) pintaria a barra de preto; usa a cor da tinta
                    {
                        var c = Misturar(Color.FromRgb(_janelaTinta.R, _janelaTinta.G, _janelaTinta.B), Colors.Black, 0.07);
                        cor = c.R | (c.G << 8) | (c.B << 16);
                    }
                    Native.DwmSetWindowAttribute(h, Native.DWMWA_CAPTION_COLOR, ref cor, 4);
                }
                else if (SuportaVidroReal && _tipoAplicado != 0)
                {
                    _tipoAplicado = 0;
                    int nenhum = 1;
                    Native.DwmSetWindowAttribute(h, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref nenhum, 4);
                    var zero = new Native.MARGINS();
                    Native.DwmExtendFrameIntoClientArea(h, ref zero);
                    if (fonte?.CompositionTarget != null) fonte.CompositionTarget.BackgroundColor = Colors.Black;
                }
            }
            catch (Exception ex) { Log.Warn("Vidro real: " + ex.Message); }
        }

        /// <summary>NOVO 4.1: barra de título escura/clara combinando com o tema (Windows 10 20H1+ e 11).</summary>
        public static void AplicarBarraTitulo(Window w)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero) return;
                int escuro = Escuro ? 1 : 0;
                if (Native.DwmSetWindowAttribute(h, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref escuro, 4) != 0)
                    Native.DwmSetWindowAttribute(h, Native.DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref escuro, 4);
                bool principal = w is MainWindow;
                if (principal) AplicarVidroReal(w, h);
                if (!(principal && _backdrop.Length > 0) && Application.Current.Resources["BgBrush"] is SolidColorBrush bg)
                {
                    int cor = bg.Color.R | (bg.Color.G << 8) | (bg.Color.B << 16);
                    Native.DwmSetWindowAttribute(h, Native.DWMWA_CAPTION_COLOR, ref cor, 4);   // só Windows 11; no 10 é ignorado
                }
            }
            catch { }
        }

        public static Color CorDe(string hex, Color padrao)
        {
            if (string.IsNullOrWhiteSpace(hex)) return padrao;
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return padrao; }
        }

        private static SolidColorBrush Congelado(SolidColorBrush b) { b.Freeze(); return b; }
    }

    /// <summary>
    /// Wallpaper com desfoque REAL controlado pelo slider.
    /// Truque leve: decodifica a imagem em resolução menor e deixa o WPF esticar com suavização.
    /// (sem shader, sem custo contínuo de GPU/CPU) — o escurecimento é um slider separado.
    /// </summary>
    public static class WallpaperService
    {
        public static BitmapImage Carregar(string caminho, int desfoque, int larguraFixa = 0)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(caminho) || !File.Exists(caminho)) return null;
                // 0 = nítido (1920 px) ... 100 = bem desfocado (~48 px de largura)
                int largura = larguraFixa > 0 ? larguraFixa : (int)Math.Max(48, 1920 * Math.Pow(1.0 - desfoque / 100.0, 2.2));
                // CORREÇÃO 4.1: lê os bytes em memória. Antes, ao trocar por outra imagem com o mesmo nome
                // ("wallpaper.jpg"), o WPF mostrava a imagem ANTIGA do cache.
                var bytes = File.ReadAllBytes(caminho);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                // CORREÇÃO 4.2: "IgnoreImageCache" com imagem vinda da memória dá erro no WPF ("key" nulo) e o papel
                // de parede não carregava. Carregando da memória não existe cache por nome, então não precisa.
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.DecodePixelWidth = largura;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch (Exception ex) { Log.Warn("Wallpaper: " + ex.Message); return null; }
        }

        /// <summary>Copia a imagem escolhida para a pasta de dados (o app continua portátil e não perde o arquivo).</summary>
        public static string Importar(string origem, string prefixo = "wallpaper")
        {
            try
            {
                Paths.Ensure();
                var pasta = Path.GetFullPath(Paths.WallpaperDir);
                if (Path.GetFullPath(origem).StartsWith(pasta, StringComparison.OrdinalIgnoreCase)) return origem;
                var destino = Path.Combine(pasta, $"{prefixo}-{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(origem).ToLowerInvariant()}");
                File.Copy(origem, destino, true);
                return destino;
            }
            catch (Exception ex) { Log.Warn("Importar wallpaper: " + ex.Message); return origem; }
        }

        /// <summary>Apaga da pasta de dados as imagens que não estão mais em uso (antes ficavam acumulando).</summary>
        public static void LimparNaoUsados()
        {
            try
            {
                var c = ConfigService.Atual;
                var usados = new[] { c.WallpaperPath, c.WallpaperFullscreenPath, c.PacoteAntes?.WallpaperPath }
                    .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => Path.GetFullPath(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(Paths.WallpaperDir))
                    if (!usados.Contains(Path.GetFullPath(f))) { try { File.Delete(f); } catch { } }
            }
            catch { }
        }
    }
}
