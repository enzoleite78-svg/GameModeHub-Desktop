// ======================================================================================================
//  ARQUIVO: Views/SegundaTelaWindow.cs
//  Tela cheia da SEGUNDA TELA: escolher uma ou duas telas (os cartoes vem do emulador: Wii U = Pro Controller/GamePad, 3DS = so na TV/segunda tela), esperar o Switch conectar e "carregando". Toca a musica escolhida (MP3) em repeticao.
//  Tambem e o MENU HOME (home = true; 3.4.37): Continuar, Fechar o jogo ou Botoes extras, com o jogo pausado. A bateria e os botoes extras ficam em SegundaTelaWindow.Extras.cs.
//  A mesma classe serve para a janela do monitor da segunda tela (principal = false): so mostra avisos, sem musica nem botoes.
//  Le os 4 controles direto (XInput) para saber QUAL controle apertou A: assim o Switch e reconhecido mesmo se nao for o "Controller 1". Botao Y (tecla Y) = lembrar a escolha deste jogo. Quem usa: SegundaTelaService e SegundaTelaView (previa).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed partial class SegundaTelaWindow : Window
    {
        #region Windows
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int a, uint flags);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
        #endregion

        Brush Borda => new SolidColorBrush(Color.FromRgb((byte)(_tema.Papel.R * 0.87), (byte)(_tema.Papel.G * 0.87), (byte)(_tema.Papel.B * 0.87)));   // contorno dos botões brancos
        readonly TemaTela _tema; Color Tom => _tema.Cor; Color TomClaro => _tema.Clara;   // Wii U azul, 3DS vermelho
        static readonly Brush Escuro = Cor("#3C4A52"), Suave = Cor("#6F8490");
        static Brush Cor(string h) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)); b.Freeze(); return b; }

        static SegundaTelaConfig Cfg => ConfigService.Atual.SegundaTela;
        readonly EmuDuasTelas _emu;
        readonly bool _principal, _home;
        readonly string _jogo;
        (int x, int y, int w, int h)? _ret;
        readonly Grid _palco = new() { Width = 1920, Height = 1080 };
        MediaPlayer _musica;
        readonly DispatcherTimer _leitor = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        readonly int[] _antes = new int[4]; readonly bool[] _solto = new bool[4];
        Action<int, Botao> _aoBotao;                   // (número do controle, botão); -1 = teclado
        bool _encerrando, _escolhido;
        TaskCompletionSource<EscolhaTela> _escolha = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<(bool ok, int slot)> _espera = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>A pessoa marcou "sempre assim neste jogo" (botão Y).</summary>
        public bool LembrarEscolha { get; private set; }

        /// <param name="jogoId">"cemu:…": para os botões extras valerem só neste jogo. "" = sem jogo.</param>
        /// <param name="soExtras">Abre direto nos botões extras (pela aba Segunda Tela).</param>
        /// <param name="perguntar">false = já abre em "carregando" (a escolha deste jogo está lembrada, ou é um teste de conexão).</param>
        public SegundaTelaWindow(EmuDuasTelas emu, string jogo, (int x, int y, int w, int h)? retangulo, bool principal, bool perguntar = true, bool home = false, string jogoId = "", bool soExtras = false)
        {
            _emu = emu; _tema = emu.Tema; _jogo = jogo; _ret = retangulo; _principal = principal; _home = home; _jogoId = jogoId; _soExtras = soExtras;
            Title = home ? "Menu HOME" : principal ? "Escolha como jogar" : "Segunda Tela";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
            ShowActivated = principal; Background = Brushes.White; Cursor = Cursors.Arrow;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); Foreground = Escuro;
            UseLayoutRounding = true; Opacity = 0;

            var fundo = new Image { Stretch = Stretch.UniformToFill, Source = Figura(emu.Fundo, _tema.Fundo, 2560) };
            var raiz = new Grid();
            raiz.Children.Add(fundo);
            raiz.Children.Add(new Viewbox { Child = _palco, Stretch = Stretch.Uniform });
            Content = raiz;

            SourceInitialized += (s, e) => Posicionar(_ret);
            PreviewKeyDown += AoTeclar;
            Closing += (s, e) => { if (!_encerrando) { e.Cancel = true; Desistir(); } };   // Alt+F4 = seguir sem mudar nada
            _leitor.Tick += (s, e) => LerControles();
            if (!principal) MostrarPronto(); else if (soExtras) AbrirExtras(); else if (perguntar) MontarEscolha(); else Carregar("Abrindo…");
        }

        // ---------- abrir, posicionar, fechar ----------
        public void Abrir(bool comMusica = true)
        {
            Show();
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            if (!_principal) return;
            TrazerParaFrente();
            _leitor.Start();
            ProcurarControles();
            if (comMusica) Tocar();
        }

        /// <summary>Ocupa uma tela inteira (coordenadas em pixels do Windows). null = fica onde está.</summary>
        public void Posicionar((int x, int y, int w, int h)? r)
        {
            if (r != null) _ret = r;
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var d = _ret;
            if (d == null) { var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; d = (b.X, b.Y, b.Width, b.Height); }
            // duas vezes: se a tela tem outra escala (125%, 150%), a primeira muda o DPI e a segunda acerta o tamanho
            for (int i = 0; i < 2; i++) SetWindowPos(h, new IntPtr(-1), d.Value.x, d.Value.y, d.Value.w, d.Value.h, _principal ? 0u : 0x0010u);
        }

        public void TrazerParaFrente()
        {
            var h = new WindowInteropHelper(this).Handle;
            Posicionar(null);
            keybd_event(0, 0, 0, IntPtr.Zero); keybd_event(0, 0, 2, IntPtr.Zero);   // "toque" vazio: o Windows só deixa trocar o foco quem recebeu a última entrada
            Native.SetForegroundWindow(h);
            Activate(); Focus();
        }

        public void Encerrar()
        {
            if (_encerrando) return;
            _encerrando = true; _aoBotao = null;
            _leitor.Stop();
            _escolha.TrySetResult(EscolhaTela.SemMudar); _espera.TrySetResult((false, -1));
            try { _musica?.Stop(); _musica?.Close(); } catch { }
            _musica = null;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
            a.Completed += (s, e) => Close();
            BeginAnimation(OpacityProperty, a);
        }

        void Desistir()
        {
            _aoBotao = null;
            _escolha.TrySetResult(EscolhaTela.SemMudar);
            _espera.TrySetResult((false, -1));
        }

        // ---------- música ----------
        void Tocar()
        {
            if (string.IsNullOrWhiteSpace(_emu.Musica) || !File.Exists(_emu.Musica)) return;
            try
            {
                _musica = new MediaPlayer { Volume = Math.Clamp(_emu.Volume, 0, 100) / 100.0 };
                _musica.MediaEnded += (s, e) => { _musica.Position = TimeSpan.Zero; _musica.Play(); };
                _musica.MediaFailed += (s, e) => Log.Warn("Segunda Tela: música: " + e.ErrorException?.Message);
                _musica.Open(new Uri(_emu.Musica));
                _musica.Play();
            }
            catch (Exception ex) { Log.Warn("Segunda Tela: música: " + ex.Message); }
        }

        // ---------- entrada ----------
        static readonly (int bit, string nome)[] Imitaveis = Enum.GetValues<Botao>().Where(b => b != Botao.Guia && b != 0).Select(b => ((int)b, b.ToString())).Append((GamepadService.LT, "LT")).Append((GamepadService.RT, "RT")).ToArray();

        void LerControles()
        {
            for (int i = 0; i < 4; i++)
            {
                if (!GamepadService.Tudo(i, out int b, out int lx, out int ly)) { _solto[i] = false; _antes[i] = 0; continue; }
                if (!_home) b &= ~(int)Botao.Guia;
                if (_capturar == null)   // o analógico esquerdo também anda pelo menu
                {
                    if (lx < -16000) b |= (int)Botao.Esq; else if (lx > 16000) b |= (int)Botao.Dir;
                    else if (ly > 16000) b |= (int)Botao.Cima; else if (ly < -16000) b |= (int)Botao.Baixo;
                }
                if (!_solto[i]) { if (b == 0) _solto[i] = true; _antes[i] = b; continue; }   // só conta o que for apertado DEPOIS de soltar
                int novos = b & ~_antes[i];
                _antes[i] = b;
                if (novos == 0) continue;
                if (_capturar != null)
                {
                    foreach (var (bit, nome) in Imitaveis) if ((novos & bit) != 0) { _capturar(nome); return; }
                    continue;
                }
                foreach (var bt in new[] { Botao.Esq, Botao.Dir, Botao.Cima, Botao.Baixo, Botao.LB, Botao.RB, Botao.X, Botao.A, Botao.Start, Botao.B, Botao.Y, Botao.Guia })
                    if ((novos & (int)bt) != 0) { _aoBotao?.Invoke(i, bt); if (_capturar != null) return; }
            }
        }

        void AoTeclar(object s, KeyEventArgs e)
        {
            Botao? b = e.Key switch { Key.Left => Botao.Esq, Key.Right => Botao.Dir, Key.Up => Botao.Cima, Key.Down => Botao.Baixo, Key.PageUp => Botao.LB, Key.PageDown => Botao.RB, Key.X or Key.Delete => Botao.X, Key.Enter or Key.Space => Botao.A, Key.Escape or Key.Back => Botao.B, Key.Y => Botao.Y, _ => null };
            if (b == null || e.IsRepeat) return;
            e.Handled = true;
            if (_capturar != null) { _capturar(b == Botao.B ? null : b.ToString()); return; }   // Esc cancela
            _aoBotao?.Invoke(-1, b.Value);
        }

        // ---------- peças ----------
        static TextBlock T(string texto, double tam, Brush cor, FontWeight peso) => new()
        {
            Text = texto, FontSize = tam, Foreground = cor, FontWeight = peso, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center
        };

        static ImageSource Figura(string arquivo, Func<ImageSource> padrao, int largura)
        {
            if (!string.IsNullOrWhiteSpace(arquivo) && File.Exists(arquivo))
                try
                {
                    var b = new BitmapImage();
                    b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    b.UriSource = new Uri(arquivo); b.DecodePixelWidth = largura; b.EndInit(); b.Freeze();
                    return b;
                }
                catch (Exception ex) { Log.Warn("Segunda Tela: imagem: " + ex.Message); }
            return padrao();
        }

        void Limpar() { _aoBotao = null; _cantoBateria = null; _palco.Children.Clear(); }

        /// <summary>Faixa de cima e de baixo, brancas e translúcidas: o texto continua legível com qualquer papel de fundo.</summary>
        void Faixas(string titulo, string sub, params (string simbolo, string texto, Action acao)[] rodape)
        {
            var cima = new Border { VerticalAlignment = VerticalAlignment.Top, Height = 190, Background = Cor("#D9FFFFFF") };
            var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Children.Add(T(titulo, 58, Escuro, FontWeights.SemiBold));
            if (sub.Length > 0) t.Children.Add(T(sub, 30, Suave, FontWeights.Normal));
            cima.Child = t;
            _palco.Children.Add(cima);
            _palco.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Top, Height = 6, Margin = new Thickness(0, 190, 0, 0), Background = new SolidColorBrush(Tom) });
            if (rodape.Length == 0) return;
            var linha = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            foreach (var (simbolo, texto, acao) in rodape) linha.Children.Add(Comando(simbolo, texto, acao));
            _palco.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Bottom, Height = 104, Background = Cor("#D9FFFFFF"), Child = linha });
        }

        /// <summary>O botão do controle desenhado: bolinha escura com a letra branca, como nos menus da Nintendo.</summary>
        static Border Bolinha(string simbolo, double tam = 44)
        {
            var t = T(simbolo, tam * (simbolo.Length > 1 ? 0.42 : 0.62), Brushes.White, FontWeights.Bold);
            t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, -2, 0, 0);
            return new Border { Height = tam, MinWidth = tam, Padding = new Thickness(simbolo.Length > 1 ? 14 : 0, 0, simbolo.Length > 1 ? 14 : 0, 0), CornerRadius = new CornerRadius(tam / 2), Background = Escuro, Child = t, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Botão branco do rodapé: bolinha + texto. Também funciona com o mouse e com o toque do Moonlight.</summary>
        FrameworkElement Comando(string simbolo, string texto, Action acao)
        {
            var l = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 28, 0) };
            l.Children.Add(Bolinha(simbolo));
            var t = T(texto, 27, Escuro, FontWeights.SemiBold); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(16, -2, 0, 0); t.TextWrapping = TextWrapping.NoWrap;
            l.Children.Add(t);
            var borda = Borda;
            var chapa = new Border { Height = 66, CornerRadius = new CornerRadius(33), BorderThickness = new Thickness(3), BorderBrush = borda, Background = new LinearGradientBrush(Colors.White, _tema.Papel, 90), Child = l };
            var b = new Button { Content = chapa, Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }, Margin = new Thickness(13, 0, 13, 0), Focusable = false, Cursor = Cursors.Hand };
            AutomationProperties.SetName(b, texto);
            b.MouseEnter += (s, e) => chapa.BorderBrush = new SolidColorBrush(TomClaro);
            b.MouseLeave += (s, e) => chapa.BorderBrush = borda;
            b.Click += (s, e) => acao();
            return b;
        }

        (string, string, Action) Comando(Botao b, string texto) => (AtalhosControle.Nome(b), texto, () => _aoBotao?.Invoke(-1, b));

        // ---------- 1) escolha ----------
        readonly List<(Button botao, Border anel, ScaleTransform escala, EscolhaTela escolha)> _cartoes = new();
        int _foco;

        void MontarEscolha(int foco = 0)
        {
            Limpar(); _cartoes.Clear();
            if (_home) Faixas("Menu HOME", _jogo + (_jogoId.Length > 0 ? "  ·  pausado" : ""),
                ("◀ ▶", "Mudar", () => _aoBotao?.Invoke(-1, _foco == _cartoes.Count - 1 ? Botao.Esq : Botao.Dir)), Comando(Botao.A, "Escolher"), Comando(Botao.B, "Voltar ao jogo"));
            else Faixas("Como você quer jogar?", _jogo,
                ("◀ ▶", "Mudar", () => _aoBotao?.Invoke(-1, _foco == _cartoes.Count - 1 ? Botao.Esq : Botao.Dir)), Comando(Botao.A, "Escolher"), Comando(Botao.Y, "Lembrar"), Comando(Botao.B, "Continuar como está"));
            if (_home) _palco.Children.Add(CantoBateria());
            var linha = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, _home ? 80 : 26, 0, 0) };
            linha.Children.Add(_home ? Cartao(EscolhaTela.SemMudar, new CartaoTela("Continuar", "Voltar ao jogo", "", () => SegundaTelaDesenhos.Continuar(_emu.Id == "3ds"), "")) : Cartao(EscolhaTela.Uma, _emu.Uma));
            linha.Children.Add(_home ? Cartao(EscolhaTela.Fechar, new CartaoTela("Fechar o jogo", "Salve dentro do jogo antes", "", SegundaTelaDesenhos.Fechar, "")) : Cartao(EscolhaTela.Duas, _emu.Duas));
            if (_home) linha.Children.Add(Cartao(EscolhaTela.Extras, new CartaoTela("Botões extras", "Programar os botões de trás", "", () => SegundaTelaDesenhos.ControleExtras(-1, TomClaro, Tom), "")));
            _palco.Children.Add(linha);
            if (!_home) _palco.Children.Add(MontarLembrar());
            _foco = foco; _mouseAntes = System.Windows.Forms.Cursor.Position; Destacar();
            _aoBotao = (slot, b) =>
            {
                if (b == Botao.Esq) { _foco = Math.Max(0, _foco - 1); Destacar(); }
                else if (b == Botao.Dir) { _foco = Math.Min(_cartoes.Count - 1, _foco + 1); Destacar(); }
                else if (b == Botao.Y) { if (!_home) AlternarLembrar(); }
                else if (b is Botao.A or Botao.Start) Escolher(_cartoes[_foco].escolha);
                else if (b is Botao.B or Botao.Guia) { _aoBotao = null; _escolha.TrySetResult(EscolhaTela.SemMudar); }
            };
        }

        // ---- "sempre assim neste jogo" ----
        TextBlock _marca; Border _chapaLembrar;
        FrameworkElement MontarLembrar()
        {
            _marca = T("", 27, Escuro, FontWeights.SemiBold);
            var dentro = new StackPanel { Orientation = Orientation.Horizontal };
            dentro.Children.Add(Bolinha(AtalhosControle.Nome(Botao.Y), 38)); dentro.Children.Add(_marca); _marca.Margin = new Thickness(14, -2, 0, 0);
            var chapa = _chapaLembrar = new Border { Background = Cor("#F2FFFFFF"), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(29), Height = 58, Padding = new Thickness(8, 0, 26, 0), Child = dentro };
            _marca.VerticalAlignment = VerticalAlignment.Center;
            var b = new Button { Content = chapa, Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }, Focusable = false, Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 120) };
            AutomationProperties.SetName(b, "Sempre assim neste jogo");
            b.Click += (s, e) => AlternarLembrar();
            MostrarLembrar();
            return b;
        }
        void AlternarLembrar() { if (_escolhido) return; LembrarEscolha = !LembrarEscolha; MostrarLembrar(); }
        void MostrarLembrar()
        {
            _marca.Text = (LembrarEscolha ? "☑" : "☐") + "  Sempre assim neste jogo, sem perguntar";
            _marca.Foreground = LembrarEscolha ? new SolidColorBrush(Tom) : Escuro;
            _chapaLembrar.BorderBrush = LembrarEscolha ? new SolidColorBrush(TomClaro) : Borda;
        }

        FrameworkElement Cartao(EscolhaTela e, CartaoTela dados)
        {
            var (nome, sub) = (dados.Nome, dados.Sub);
            var figura = Figura(dados.ImagemPropria, dados.Desenho, 900);
            var conteudo = new Grid { Width = _home ? 520 : 700, Height = _home ? 540 : 600 };
            var escala = new ScaleTransform(1, 1);
            var anel = new Border { CornerRadius = new CornerRadius(54), BorderThickness = new Thickness(10), BorderBrush = new SolidColorBrush(TomClaro), Margin = new Thickness(-16), Opacity = 0, Effect = new DropShadowEffect { Color = TomClaro, BlurRadius = 46, ShadowDepth = 0, Opacity = 1 } };
            var chapa = new Border
            {
                CornerRadius = new CornerRadius(42), BorderThickness = new Thickness(3), BorderBrush = Cor("#FFFFFF"),
                Background = new LinearGradientBrush(Colors.White, _tema.Papel, 90),
                Effect = new DropShadowEffect { Color = _tema.Sombra, BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.35 }
            };
            var dentro = new DockPanel { Margin = new Thickness(44, 40, 44, 34) };
            var textos = new StackPanel();
            textos.Children.Add(T(nome, 46, Escuro, FontWeights.SemiBold));
            textos.Children.Add(T(sub, 27, Suave, FontWeights.Normal));
            DockPanel.SetDock(textos, Dock.Bottom);
            dentro.Children.Add(textos);
            var img = new Image { Source = figura, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 24), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            dentro.Children.Add(img);
            conteudo.Children.Add(anel); conteudo.Children.Add(chapa); conteudo.Children.Add(dentro);

            // botão sem moldura própria: o desenho todo é o cartão
            var molde = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
            var b = new Button { Content = conteudo, Template = molde, Margin = new Thickness(_home ? 34 : 50, 0, _home ? 34 : 50, 0), RenderTransform = escala, RenderTransformOrigin = new Point(0.5, 0.5), Focusable = false, Cursor = Cursors.Hand };
            AutomationProperties.SetName(b, nome);
            int i = _cartoes.Count;
            // só conta se o mouse ANDOU: parado em cima do cartão quando a tela abre, ele não pode mudar a escolha de quem usa o controle
            b.MouseMove += (s, a) => { if (MouseAndou() && _aoBotao != null && _foco != i) { _foco = i; Destacar(); } };
            b.Click += (s, a) => { if (_aoBotao != null) { _foco = i; Destacar(); Escolher(e); } };
            _cartoes.Add((b, anel, escala, e));
            return b;
        }

        System.Drawing.Point? _mouseAntes;
        bool MouseAndou()
        {
            var p = System.Windows.Forms.Cursor.Position;
            var antes = _mouseAntes ??= p;
            if (Math.Abs(p.X - antes.X) + Math.Abs(p.Y - antes.Y) < 6) return false;
            _mouseAntes = p; return true;
        }

        void Destacar()
        {
            for (int i = 0; i < _cartoes.Count; i++)
            {
                bool f = i == _foco; var c = _cartoes[i];
                var t = TimeSpan.FromMilliseconds(170);
                var suave = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                c.escala.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(f ? 1.06 : 0.95, t) { EasingFunction = suave });
                c.escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(f ? 1.06 : 0.95, t) { EasingFunction = suave });
                if (f) c.anel.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(850)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                else c.anel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, t));
            }
        }

        void Escolher(EscolhaTela e)
        {
            if (_escolhido) return;
            if (e == EscolhaTela.Extras) { AbrirExtras(); return; }   // outra tela, sem sair do menu
            _escolhido = true; _aoBotao = null;
            var (_, anel, escala, _) = _cartoes[_foco];
            anel.BeginAnimation(OpacityProperty, null); anel.Opacity = 1;
            var pulo = new DoubleAnimationUsingKeyFrames();
            pulo.KeyFrames.Add(new EasingDoubleKeyFrame(0.98, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
            pulo.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
            pulo.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420))));
            pulo.Completed += (s, a) => _escolha.TrySetResult(e);
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, pulo);
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, pulo.Clone());
        }

        public Task<EscolhaTela> EsperarEscolha() => _escolha.Task;

        // ---------- 2) esperar o Switch ----------
        /// <summary>Espera alguém apertar A e diz em qual controle (-1 = teclado). ok = false: apertou B.</summary>
        public Task<(bool ok, int slot)> EsperarControle(Func<string> situacao)
        {
            Dispatcher.Invoke(() =>
            {
                Limpar();
                Faixas("Conecte o Switch", _jogo, Comando(Botao.A, "Começar (aperte no Switch)"), Comando(Botao.B, "Continuar como está"));
                var chapa = Chapa(1240, 620);
                var dp = new DockPanel { Margin = new Thickness(60, 46, 60, 40) };
                var estado = T("", 30, new SolidColorBrush(Tom), FontWeights.SemiBold); estado.Margin = new Thickness(0, 26, 0, 0);
                DockPanel.SetDock(estado, Dock.Bottom); dp.Children.Add(estado);
                var fig = new Image { Source = Figura(_emu.Duas.ImagemPropria, _emu.Duas.Desenho, 900), Width = 480, Margin = new Thickness(0, 0, 50, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(fig, Dock.Left); dp.Children.Add(fig);
                var passos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                int n = 1;
                foreach (var p in new[] { "Abra o Moonlight no Switch", "Escolha este PC e depois “Desktop”", "Quando a imagem aparecer no Switch, aperte A nele" })
                {
                    var l = new DockPanel { Margin = new Thickness(0, 14, 0, 14) };
                    var bola = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = new SolidColorBrush(Tom), Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center };
                    var num = T((n++).ToString(), 30, Brushes.White, FontWeights.Bold); num.VerticalAlignment = VerticalAlignment.Center; bola.Child = num;
                    l.Children.Add(bola);
                    var tx = T(p, 32, Escuro, FontWeights.Normal); tx.TextAlignment = TextAlignment.Left; tx.HorizontalAlignment = HorizontalAlignment.Left; tx.VerticalAlignment = VerticalAlignment.Center;
                    l.Children.Add(tx);
                    passos.Children.Add(l);
                }
                dp.Children.Add(passos);
                chapa.Child = dp;
                _palco.Children.Add(chapa);

                // situação do Sunshine: lida fora da tela, a cada 1,5 s
                estado.Text = " ";
                _ = Task.Run(async () =>
                {
                    while (!_espera.Task.IsCompleted)
                    {
                        string t; try { t = situacao?.Invoke() ?? ""; } catch { t = ""; }
                        _ = Dispatcher.BeginInvoke(new Action(() => estado.Text = t));
                        await Task.Delay(1500);
                    }
                });
                _aoBotao = (slot, b) =>
                {
                    if (b is Botao.A or Botao.Start) { _aoBotao = null; _espera.TrySetResult((true, slot)); }
                    else if (b == Botao.B) { _aoBotao = null; _espera.TrySetResult((false, -1)); }
                };
            });
            return _espera.Task;
        }

        Border Chapa(double w, double h) => new()
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(42), BorderThickness = new Thickness(3), BorderBrush = Brushes.White, Margin = new Thickness(0, 105, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Cor("#F4FFFFFF"),
            Effect = new DropShadowEffect { Color = _tema.Sombra, BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.35 }
        };

        // ---------- 3) carregando / avisos / monitor da segunda tela ----------
        public void Carregar(string texto)
        {
            Limpar();
            var chapa = Chapa(820, 420); chapa.Margin = new Thickness(0);
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var bolinhas = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 44) };
            for (int i = 0; i < 4; i++)
            {
                var b = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Margin = new Thickness(12), Background = new SolidColorBrush(Tom), Opacity = 0.2 };
                b.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(420)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 170) });
                bolinhas.Children.Add(b);
            }
            p.Children.Add(bolinhas);
            p.Children.Add(T(texto, 42, Escuro, FontWeights.SemiBold));
            chapa.Child = p;
            _palco.Children.Add(chapa);
        }

        public void Avisar(string texto)
        {
            Limpar();
            var chapa = Chapa(1100, 420); chapa.Margin = new Thickness(0);
            var t = T(texto, 38, Escuro, FontWeights.SemiBold); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(60);
            chapa.Child = t;
            _palco.Children.Add(chapa);
        }

        public void MostrarPronto()
        {
            Limpar();
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(new Image { Source = Figura(_emu.Duas.ImagemPropria, _emu.Duas.Desenho, 900), Width = 760 });
            var faixa = new Border { Background = Cor("#E6FFFFFF"), CornerRadius = new CornerRadius(36), Padding = new Thickness(60, 26, 60, 30), Margin = new Thickness(0, 50, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            var t = new StackPanel();
            t.Children.Add(T("Esta é " + _emu.NomeSegunda, 52, Escuro, FontWeights.SemiBold));
            t.Children.Add(T(Cfg.EsperarSwitch ? "Está vendo isto no Switch? Aperte A para começar" : "Começando…", 34, new SolidColorBrush(Tom), FontWeights.SemiBold));
            faixa.Child = t;
            p.Children.Add(faixa);
            _palco.Children.Add(p);
        }
    }
}
