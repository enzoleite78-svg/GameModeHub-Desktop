// ======================================================================================================
//  ARQUIVO: Views/CriarTemaWindow.cs
//  "Criar tema": editor de cores/imagem/estilo com previa ao vivo, salvar, exportar .gmhtema e abrir o upload no GitHub para postar na loja (nada e enviado sozinho).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameModeHub.Core;
using GameModeHub.Services;
using static GameModeHub.Services.TemaPacoteService;

namespace GameModeHub.Views
{
    /// <summary>
    /// NOVO 4.5: criar o seu próprio tema (cores, vidro, imagem de fundo) com prévia ao vivo.
    /// 💾 Salvar e usar  → fica em "Meus temas" no Temas+.
    /// 📤 Postar na loja → gera o arquivo .gmhtema e leva você à página de envio da loja no GitHub (você usa a sua conta; o dono da loja aprova).
    /// </summary>
    public sealed class CriarTemaWindow : Window
    {
        static readonly string[] Icones = { "🎨", "🌃", "💧", "🔥", "🌸", "🌊", "🌙", "⚡", "🍃", "👾", "🎮", "❄", "🌈", "⭐", "🍂", "🖤" };
        const int LarguraPrevia = 480, AlturaPrevia = 270;

        readonly Window _dono;
        readonly EstadoCriador _e = new();
        readonly string _idAntigo;
        byte[] _imagem;
        bool _montando = true;

        // formulário
        readonly TextBox _nome = new(), _autor = new(), _desc = new();
        readonly ComboBox _icone = new();
        readonly RadioButton _vidro = new() { Content = "💧 Vidro (translúcido)", GroupName = "estilo", Margin = new Thickness(0, 0, 14, 0) };
        readonly RadioButton _solido = new() { Content = "▣ Sólido", GroupName = "estilo" };
        readonly CheckBox _brilho = new() { Content = "Bordas com brilho de vidro" };
        readonly CheckBox _transp = new() { Content = "Janela transparente (Windows 11): mostra o papel de parede do PC por trás do app", Margin = new Thickness(0, 4, 0, 6) };
        readonly Slider _opac = Slide(0, 100), _raio = Slide(8, 32), _desf = Slide(0, 100), _escur = Slide(0, 100);
        readonly TextBlock _opacTxt = new(), _raioTxt = new(), _desfTxt = new(), _escurTxt = new(), _imgTxt = new() { TextWrapping = TextWrapping.Wrap };
        readonly Dictionary<string, (TextBox caixa, Border amostra)> _cores = new();

        // prévia
        readonly Grid _prev = new() { Width = LarguraPrevia, Height = AlturaPrevia, ClipToBounds = true };
        readonly Image _prevImg = new() { Stretch = Stretch.UniformToFill };
        readonly System.Windows.Shapes.Rectangle _prevEscuro = new() { IsHitTestVisible = false };
        readonly Border _prevLateral = new() { Width = 104, HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(0, 0, 1, 0) };
        readonly Border _c1 = new() { BorderThickness = new Thickness(1) }, _c2 = new() { BorderThickness = new Thickness(1) };
        readonly Border _prevBotao = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 5, 12, 5), HorizontalAlignment = HorizontalAlignment.Left };
        readonly TextBlock _pTitulo = new() { Text = "Boa noite", FontSize = 17, FontWeight = FontWeights.SemiBold }, _pSub = new() { Text = "Escolha como quer jogar.", FontSize = 11 };
        readonly TextBlock _pCartaoTit = new() { Text = "Jogar na TV", FontSize = 13, FontWeight = FontWeights.SemiBold }, _pCartaoSub = new() { Text = "Só tela externa · Áudio B", FontSize = 10.5 };
        readonly TextBlock _pBotaoTxt = new() { Text = "Ativar", FontSize = 11.5, FontWeight = FontWeights.SemiBold };
        readonly StackPanel _pNav = new() { Margin = new Thickness(10, 14, 10, 0) };

        static Slider Slide(double min, double max) => new() { Minimum = min, Maximum = max, IsMoveToPointEnabled = true, VerticalAlignment = VerticalAlignment.Center };

        public CriarTemaWindow(Window dono, TemaPacote editar = null)
        {
            _dono = dono; Owner = dono;
            Title = editar == null ? "Criar tema" : "Editar tema";
            Width = 1060; Height = 760; MinWidth = 900; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "BgBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");
            SourceInitialized += (s, e) => ThemeService.AplicarBarraTitulo(this);

            if (editar != null)
            {
                _idAntigo = editar.Id;
                var est = LerEstado(editar);
                if (est != null) CopiarEstado(est, _e);
                else { _e.Nome = editar.Nome; _e.Autor = editar.Autor; _e.Icone = editar.Icone; _e.Descricao = editar.Descricao; }
                if (editar.Wallpaper.Length > 0 && File.Exists(editar.CaminhoWallpaper)) _imagem = File.ReadAllBytes(editar.CaminhoWallpaper);
                _e.TemImagem = _imagem != null;
            }
            Content = Montar();
            Preencher();
            _montando = false;
            Atualizar();
        }

        static void CopiarEstado(EstadoCriador de, EstadoCriador para)
        {
            foreach (var p in typeof(EstadoCriador).GetProperties()) p.SetValue(para, p.GetValue(de));
        }

        // ================= montagem da janela =================
        UIElement Montar()
        {
            var raiz = new Grid { Margin = new Thickness(24, 18, 24, 18) };
            raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 380 });
            raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // ----- esquerda: formulário -----
            var f = new StackPanel();
            var tit = new TextBlock { Text = (_idAntigo == null ? "✏  Criar tema" : "✏  Editar tema") };
            tit.Style = (Style)FindResource("Titulo");
            f.Children.Add(tit);
            f.Children.Add(Sub("Monte o seu tema e veja a prévia ao lado. Salve para usar, ou poste na loja para outras pessoas baixarem.", new Thickness(0, 2, 0, 12)));

            f.Children.Add(Rotulo("SOBRE O TEMA"));
            f.Children.Add(Linha("Nome", _nome)); _nome.MaxLength = 32;
            f.Children.Add(Linha("Seu nome (autor)", _autor)); _autor.MaxLength = 40;
            foreach (var i in Icones) _icone.Items.Add(i);
            _icone.Width = 80; _icone.HorizontalAlignment = HorizontalAlignment.Left;
            f.Children.Add(Linha("Ícone", _icone));
            _desc.MaxLength = 300; _desc.TextWrapping = TextWrapping.Wrap; _desc.AcceptsReturn = false; _desc.MinHeight = 52;
            f.Children.Add(Linha("Descrição", _desc));

            f.Children.Add(Rotulo("ESTILO"));
            var estilo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            estilo.Children.Add(_vidro); estilo.Children.Add(_solido);
            f.Children.Add(estilo);
            _transp.Checked += (s, e) => { _e.Transparente = true; Atualizar(); };
            _transp.Unchecked += (s, e) => { _e.Transparente = false; Atualizar(); };
            f.Children.Add(_transp);
            if (!ThemeService.SuportaVidroReal) f.Children.Add(Sub("Este Windows não tem o fundo transparente (precisa do Windows 11 22H2 ou mais novo). O tema continua funcionando com a cor de fundo.", new Thickness(0, 0, 0, 6)));
            _vidro.Checked += (s, e) => { if (!_montando) AplicarPredefinido(true); };
            _solido.Checked += (s, e) => { if (!_montando) AplicarPredefinido(false); };

            f.Children.Add(Rotulo("CORES"));
            f.Children.Add(LinhaCor("Fundo", "fundo", () => _e.Fundo, v => _e.Fundo = v));
            f.Children.Add(LinhaCor("Texto", "texto", () => _e.Texto, v => _e.Texto = v));
            f.Children.Add(LinhaCor("Destaque", "destaque", () => _e.Destaque, v => _e.Destaque = v));
            f.Children.Add(LinhaCor("Cartões", "cartao", () => _e.CorCartao, v => _e.CorCartao = v));

            f.Children.Add(Rotulo("CARTÕES"));
            f.Children.Add(LinhaSlider("Opacidade", _opac, _opacTxt, v => { _e.OpacidadeCartao = (int)v; _opacTxt.Text = (int)v + "%"; }));
            f.Children.Add(LinhaSlider("Arredondado", _raio, _raioTxt, v => { _e.Raio = (int)v; _raioTxt.Text = ((int)v).ToString(); }));
            _brilho.Margin = new Thickness(0, 4, 0, 6);
            _brilho.Checked += (s, e) => { _e.Brilho = true; Atualizar(); };
            _brilho.Unchecked += (s, e) => { _e.Brilho = false; Atualizar(); };
            f.Children.Add(_brilho);

            f.Children.Add(Rotulo("IMAGEM DE FUNDO"));
            var botoesImg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var escolher = new Button { Content = "Escolher imagem…" }; escolher.Style = (Style)FindResource("BtnSecundario");
            escolher.Click += (s, e) => EscolherImagem();
            var tirar = new Button { Content = "Sem imagem", Margin = new Thickness(8, 0, 0, 0) }; tirar.Style = (Style)FindResource("BtnSecundario");
            tirar.Click += (s, e) => { _imagem = null; _e.TemImagem = false; Atualizar(); };
            botoesImg.Children.Add(escolher); botoesImg.Children.Add(tirar);
            f.Children.Add(botoesImg);
            _imgTxt.Style = (Style)FindResource("Sub"); _imgTxt.Margin = new Thickness(0, 0, 0, 6);
            f.Children.Add(_imgTxt);
            f.Children.Add(LinhaSlider("Desfoque", _desf, _desfTxt, v => { _e.Desfoque = (int)v; _desfTxt.Text = (int)v + "%"; }));
            f.Children.Add(LinhaSlider("Escurecer", _escur, _escurTxt, v => { _e.Escurecer = (int)v; _escurTxt.Text = (int)v + "%"; }));

            _nome.TextChanged += (s, e) => { _e.Nome = _nome.Text; };
            _autor.TextChanged += (s, e) => { _e.Autor = _autor.Text; };
            _desc.TextChanged += (s, e) => { _e.Descricao = _desc.Text; };
            _icone.SelectionChanged += (s, e) => { if (_icone.SelectedItem is string ic) _e.Icone = ic; };

            var rolagem = new ScrollViewer { Content = f, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0) };
            Grid.SetColumn(rolagem, 0);
            raiz.Children.Add(rolagem);

            // ----- direita: prévia + botões -----
            var d = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Width = LarguraPrevia };
            d.Children.Add(Rotulo("PRÉVIA AO VIVO"));
            var moldura = new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Width = LarguraPrevia, Height = AlturaPrevia, HorizontalAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1) };
            moldura.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            MontarPrevia();
            moldura.Child = _prev;
            d.Children.Add(moldura);
            d.Children.Add(Sub("É assim que o app inteiro vai ficar. O vidro mostra a imagem de fundo através dos cartões.", new Thickness(0, 10, 0, 16)));

            var salvar = new Button { Content = "💾  Salvar e usar", Padding = new Thickness(18, 11, 18, 11), HorizontalAlignment = HorizontalAlignment.Stretch };
            salvar.Style = (Style)FindResource("BtnPrimario"); salvar.Click += (s, e) => Salvar();
            var postar = new Button { Content = "📤  Postar na loja de temas", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(18, 11, 18, 11), HorizontalAlignment = HorizontalAlignment.Stretch };
            postar.Style = (Style)FindResource("BtnSecundario"); postar.Click += (s, e) => Postar();
            var cancelar = new Button { Content = "Cancelar", Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
            cancelar.Style = (Style)FindResource("BtnSecundario"); cancelar.Click += (s, e) => Close();
            d.Children.Add(salvar); d.Children.Add(postar); d.Children.Add(cancelar);
            d.Children.Add(Sub("Postar não envia nada sozinho: o app gera o arquivo e abre a página de envio da loja. Quem aprova é o dono da loja.", new Thickness(0, 12, 0, 0)));
            Grid.SetColumn(d, 2);
            raiz.Children.Add(d);
            return raiz;
        }

        void MontarPrevia()
        {
            _prev.Children.Add(_prevImg);
            _prev.Children.Add(_prevEscuro);
            // barra lateral
            var lat = new StackPanel();
            lat.Children.Add(new TextBlock { Text = "🎮  GameModeHub", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 12, 0, 0), Tag = "t" });
            foreach (var n in new[] { "Início", "Celular", "Aparência" })
                _pNav.Children.Add(new TextBlock { Text = n, FontSize = 10.5, Margin = new Thickness(6, 5, 0, 5), Tag = "t" });
            lat.Children.Add(_pNav);
            _prevLateral.Child = lat;
            _prev.Children.Add(_prevLateral);
            // conteúdo
            var conteudo = new Grid { Margin = new Thickness(120, 14, 14, 14) };
            conteudo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            conteudo.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            conteudo.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var cab = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            cab.Children.Add(_pTitulo); cab.Children.Add(_pSub);
            conteudo.Children.Add(cab);
            var c1 = new StackPanel { Margin = new Thickness(12, 8, 12, 8) };
            c1.Children.Add(_pCartaoTit); c1.Children.Add(_pCartaoSub);
            _prevBotao.Child = _pBotaoTxt; _prevBotao.Margin = new Thickness(0, 8, 0, 0);
            c1.Children.Add(_prevBotao);
            _c1.Child = c1; _c1.Margin = new Thickness(0, 0, 0, 8); Grid.SetRow(_c1, 1);
            var c2 = new StackPanel { Margin = new Thickness(12, 8, 12, 8) };
            c2.Children.Add(new TextBlock { Text = "Áudio", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Tag = "t" });
            c2.Children.Add(new TextBlock { Text = "A · Fones     B · Alto-falantes", FontSize = 10.5, Margin = new Thickness(0, 3, 0, 0), Tag = "m" });
            _c2.Child = c2; Grid.SetRow(_c2, 2);
            conteudo.Children.Add(_c1); conteudo.Children.Add(_c2);
            _prev.Children.Add(conteudo);
        }

        // ================= ajudantes de layout =================
        TextBlock Rotulo(string t) { var r = new TextBlock { Text = t, Margin = new Thickness(0, 14, 0, 6) }; r.Style = (Style)FindResource("Rotulo"); return r; }
        TextBlock Sub(string t, Thickness m) { var r = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = m }; r.Style = (Style)FindResource("Sub"); return r; }

        FrameworkElement Linha(string rotulo, Control c)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var r = new TextBlock { Text = rotulo, Width = 130, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(r, Dock.Left);
            dp.Children.Add(r); dp.Children.Add(c);
            return dp;
        }

        FrameworkElement LinhaSlider(string rotulo, Slider s, TextBlock valor, Action<double> aoMudar)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var r = new TextBlock { Text = rotulo, Width = 130, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(r, Dock.Left); dp.Children.Add(r);
            valor.Width = 44; valor.TextAlignment = TextAlignment.Right; valor.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(valor, Dock.Right); dp.Children.Add(valor);
            dp.Children.Add(s);
            s.ValueChanged += (a, b) => { aoMudar(s.Value); if (!_montando) Atualizar(); };
            return dp;
        }

        FrameworkElement LinhaCor(string rotulo, string chave, Func<string> ler, Action<string> gravar)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var r = new TextBlock { Text = rotulo, Width = 130, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(r, Dock.Left); dp.Children.Add(r);
            var amostra = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Escolher cor" };
            amostra.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            var caixa = new TextBox { Width = 100, MaxLength = 7, ToolTip = "Ex.: #1E1E2E" };
            var botao = new Button { Content = "Escolher…", Margin = new Thickness(8, 0, 0, 0) }; botao.Style = (Style)FindResource("BtnSecundario");
            var h = new StackPanel { Orientation = Orientation.Horizontal };
            h.Children.Add(amostra); h.Children.Add(caixa); h.Children.Add(botao);
            dp.Children.Add(h);
            _cores[chave] = (caixa, amostra);
            caixa.TextChanged += (s, e) =>
            {
                var hex = caixa.Text.Trim();
                if (!Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$")) return;
                amostra.Background = new SolidColorBrush(ThemeService.CorDe(hex, Colors.Transparent));
                gravar(hex.ToUpperInvariant());
                if (!_montando) Atualizar();
            };
            void Escolher()
            {
                using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true };
                var atual = ThemeService.CorDe(ler(), Colors.Gray); dlg.Color = System.Drawing.Color.FromArgb(atual.R, atual.G, atual.B);
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) caixa.Text = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
            }
            amostra.MouseLeftButtonUp += (s, e) => Escolher();
            botao.Click += (s, e) => Escolher();
            return dp;
        }

        // ================= estado ↔ controles =================
        void Preencher()
        {
            _nome.Text = _e.Nome; _autor.Text = _e.Autor; _desc.Text = _e.Descricao;
            _icone.SelectedItem = Icones.Contains(_e.Icone) ? _e.Icone : Icones[0]; _e.Icone = (string)_icone.SelectedItem;
            _vidro.IsChecked = _e.Vidro; _solido.IsChecked = !_e.Vidro; _transp.IsChecked = _e.Transparente;
            DefinirCor("fundo", _e.Fundo); DefinirCor("texto", _e.Texto); DefinirCor("destaque", _e.Destaque); DefinirCor("cartao", _e.CorCartao);
            _opac.Value = _e.OpacidadeCartao; _raio.Value = _e.Raio; _desf.Value = _e.Desfoque; _escur.Value = _e.Escurecer; _brilho.IsChecked = _e.Brilho;
            _opacTxt.Text = _e.OpacidadeCartao + "%"; _raioTxt.Text = _e.Raio.ToString(); _desfTxt.Text = _e.Desfoque + "%"; _escurTxt.Text = _e.Escurecer + "%";
        }

        void DefinirCor(string chave, string hex) { _cores[chave].caixa.Text = hex; }

        /// <summary>Vidro e Sólido já vêm com valores bons para você ajustar em cima.</summary>
        void AplicarPredefinido(bool vidro)
        {
            _montando = true;
            _e.Vidro = vidro;
            if (vidro) { DefinirCor("cartao", "#FFFFFF"); _opac.Value = 26; _raio.Value = 22; _brilho.IsChecked = true; _e.Brilho = true; }
            else
            {
                var fundo = ThemeService.CorDe(_e.Fundo, Colors.Black); var texto = ThemeService.CorDe(_e.Texto, Colors.White);
                var c = ThemeService.Misturar(fundo, texto, 0.08);
                DefinirCor("cartao", $"#{c.R:X2}{c.G:X2}{c.B:X2}"); _opac.Value = 92; _raio.Value = 14; _brilho.IsChecked = false; _e.Brilho = false;
            }
            _opacTxt.Text = (int)_opac.Value + "%"; _raioTxt.Text = ((int)_raio.Value).ToString();
            _montando = false;
            Atualizar();
        }

        // ================= imagem =================
        void EscolherImagem()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Escolha a imagem de fundo", Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif|Todos os arquivos|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                if (new FileInfo(dlg.FileName).Length > 40L * 1024 * 1024) throw new InvalidDataException("a imagem é grande demais (máx. 40 MB)");
                _imagem = ParaJpg(dlg.FileName); _e.TemImagem = true;
                Atualizar();
            }
            catch (Exception ex) { MessageBox.Show(this, "Não deu para usar esta imagem:\n\n" + ex.Message, "Criar tema", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        /// <summary>Reduz para no máximo 1920 px de largura e salva como JPEG (o tema fica leve para quem baixar).</summary>
        static byte[] ParaJpg(string caminho)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.StreamSource = new MemoryStream(File.ReadAllBytes(caminho)); bmp.EndInit();
            BitmapSource src = bmp;
            if (bmp.PixelWidth > 1920) { double k = 1920.0 / bmp.PixelWidth; src = new TransformedBitmap(bmp, new ScaleTransform(k, k)); }
            var enc = new JpegBitmapEncoder { QualityLevel = 86 };
            enc.Frames.Add(BitmapFrame.Create(src));
            using var ms = new MemoryStream(); enc.Save(ms);
            return ms.ToArray();
        }

        BitmapImage PreviaDaImagem()
        {
            if (_imagem == null) return null;
            try
            {
                int largura = (int)Math.Max(48, LarguraPrevia * Math.Pow(1.0 - _e.Desfoque / 100.0, 2.2));   // mesma técnica do app: menos pixels = desfoque
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = largura; b.StreamSource = new MemoryStream(_imagem); b.EndInit(); b.Freeze();
                return b;
            }
            catch { return null; }
        }

        /// <summary>Com janela transparente não se usa imagem de fundo (o papel de parede do PC é o fundo).</summary>
        byte[] ImagemFinal() => _e.Transparente ? null : _imagem;

        // ================= prévia ao vivo =================
        void Atualizar()
        {
            if (_montando) return;
            TemaPacote t;
            try { t = MontarPacote(_e, ImagemFinal() != null ? "w.jpg" : ""); } catch { return; }
            var cores = ThemeService.CoresDoPacote(t);
            var pin = ThemeService.PincelsDoPacote(t);
            bool escuro = ThemeService.Luminancia(cores[0]) < 0.5;
            if (_e.Transparente)
            {
                // exemplo de "papel de parede do PC" desfocado por trás do vidro (no app o fundo é o seu papel de parede de verdade)
                _prev.Background = new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(escuro ? Color.FromRgb(38, 54, 110) : Color.FromRgb(170, 198, 242), 0),
                    new GradientStop(escuro ? Color.FromRgb(104, 56, 118) : Color.FromRgb(244, 202, 228), 0.55),
                    new GradientStop(escuro ? Color.FromRgb(30, 88, 112) : Color.FromRgb(188, 232, 226), 1)
                }, 35);
                _prevImg.Source = null; _prevEscuro.Opacity = 0;
            }
            else
            {
                _prev.Background = new SolidColorBrush(cores[0]);
                _prevImg.Source = PreviaDaImagem();
                _prevEscuro.Fill = escuro ? Brushes.Black : Brushes.White;
                _prevEscuro.Opacity = _imagem != null ? _e.Escurecer / 100.0 * 0.9 : 0;
            }
            _prevLateral.Background = pin.GetValueOrDefault("SidebarBrush", new SolidColorBrush(cores[7]));
            var linha = pin.GetValueOrDefault("LineBrush", new SolidColorBrush(cores[4]));
            _prevLateral.BorderBrush = linha;
            foreach (var c in new[] { _c1, _c2 })
            {
                c.Background = pin.GetValueOrDefault("CardBrush", new SolidColorBrush(cores[3]));
                c.BorderBrush = linha; c.CornerRadius = new CornerRadius(_e.Raio);
            }
            var texto = new SolidColorBrush(cores[5]); var apagado = new SolidColorBrush(cores[6]);
            _pTitulo.Foreground = texto; _pSub.Foreground = apagado; _pCartaoTit.Foreground = texto; _pCartaoSub.Foreground = apagado;
            void Pinta(DependencyObject o)
            {
                foreach (var f in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
                {
                    if (f is TextBlock tb && tb.Tag is string tag) tb.Foreground = tag == "m" ? apagado : texto;
                    Pinta(f);
                }
            }
            Pinta(_prev);
            var dest = ThemeService.CorDe(_e.Destaque, Colors.SeaGreen);
            _prevBotao.Background = new SolidColorBrush(dest);
            _pBotaoTxt.Foreground = ThemeService.Luminancia(dest) > 0.55 ? new SolidColorBrush(Color.FromRgb(6, 20, 12)) : Brushes.White;
            _imgTxt.Text = _e.Transparente ? "Janela transparente: o papel de parede do seu PC é o fundo (a imagem daqui não é usada)." : _imagem == null ? "Nenhuma imagem (só as cores). Dica: o vidro fica bem mais bonito com uma imagem de fundo colorida." : $"Imagem pronta ({_imagem.Length / 1024} KB, já reduzida para ficar leve).";
        }

        // ================= salvar / postar =================
        bool Conferir(bool exigirAutor)
        {
            if (_e.Nome.Trim().Length < 2) { MessageBox.Show(this, "Dê um nome ao tema (pelo menos 2 letras).", "Criar tema", MessageBoxButton.OK, MessageBoxImage.Information); _nome.Focus(); return false; }
            if (exigirAutor && _e.Autor.Trim().Length < 2) { MessageBox.Show(this, "Para postar, escreva o seu nome (ou apelido) em \"Seu nome (autor)\". Ele aparece como crédito na loja.", "Postar tema", MessageBoxButton.OK, MessageBoxImage.Information); _autor.Focus(); return false; }
            var f = ThemeService.CorDe(_e.Fundo, Colors.Black); var tx = ThemeService.CorDe(_e.Texto, Colors.White);
            if (Math.Abs(ThemeService.Luminancia(f) - ThemeService.Luminancia(tx)) < 0.3)
            { MessageBox.Show(this, "Pouco contraste: o texto ficaria difícil de ler nesse fundo. Escolha cores mais diferentes.", "Criar tema", MessageBoxButton.OK, MessageBoxImage.Warning); return false; }
            return true;
        }

        void Salvar()
        {
            if (!Conferir(false)) return;
            try
            {
                var t = SalvarMeu(_e, ImagemFinal(), _idAntigo);
                ToastWindow.Mostrar("Tema salvo e em uso", $"“{t.Nome}” está em Meus temas (Aparência → Temas+).", t.Icone);
                DialogResult = true;
            }
            catch (Exception ex) { Log.Warn("Salvar tema: " + ex.Message); MessageBox.Show(this, "Não deu para salvar:\n\n" + ex.Message, "Criar tema", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        void Postar()
        {
            if (!Conferir(true)) return;
            try
            {
                var pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "GameModeHub-Temas");
                var zip = Exportar(_e, ImagemFinal(), GerarPrevia(), pasta);
                var url = $"https://github.com/{AppInfo.RepoAddons}/upload/main/temas";
                var texto = "O arquivo do seu tema foi criado:\n\n" + zip +
                            "\n\nAgora é só enviar para a loja:\n" +
                            "1) Clique em OK: vou abrir a pasta com o arquivo e a página de envio da loja no GitHub.\n" +
                            "2) Entre no GitHub com a sua conta (é grátis criar uma).\n" +
                            "3) Arraste o arquivo " + Path.GetFileName(zip) + " para a página.\n" +
                            "4) Clique em “Propose changes” e depois em “Create pull request”.\n\n" +
                            "O dono da loja confere o seu tema e, se aprovar, ele aparece para todo mundo.";
                if (MessageBox.Show(this, texto, "Postar tema", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
                try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + zip + "\"") { UseShellExecute = true })?.Dispose(); } catch { }
                AddonPageView.AbrirLink(url);
            }
            catch (Exception ex) { Log.Warn("Postar tema: " + ex.Message); MessageBox.Show(this, "Não deu para preparar o tema:\n\n" + ex.Message, "Postar tema", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        /// <summary>Imagem de prévia (480×270) que aparece na loja, tirada da própria prévia da janela.</summary>
        byte[] GerarPrevia()
        {
            _prev.Measure(new Size(LarguraPrevia, AlturaPrevia)); _prev.Arrange(new Rect(0, 0, LarguraPrevia, AlturaPrevia)); _prev.UpdateLayout();
            var rtb = new RenderTargetBitmap(LarguraPrevia, AlturaPrevia, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(_prev);
            var enc = new JpegBitmapEncoder { QualityLevel = 85 };
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var ms = new MemoryStream(); enc.Save(ms);
            return ms.ToArray();
        }
    }
}
