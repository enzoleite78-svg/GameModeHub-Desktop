// ======================================================================================================
//  ARQUIVO: Views/TemasPainel.cs
//  Painel de temas em pacote (Usar/Desativar/Remover, ajuste de vidro) e LojaTemasWindow (loja de temas do GitHub).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>
    /// NOVO 4.5 (addon Temas+): fica dentro da tela Aparência. Botão "Loja de temas" + lista dos temas baixados,
    /// onde dá para USAR, DESATIVAR (volta tudo como estava) ou REMOVER cada um.
    /// </summary>
    public sealed class TemasPainel : StackPanel
    {
        readonly Window _dono;
        readonly StackPanel _lista = new() { Margin = new Thickness(0, 14, 0, 0) };
        readonly Action _aoMudar;

        public TemasPainel(Window dono)
        {
            _dono = dono;
            var topo = new DockPanel();
            var loja = new Button { Content = "🛍  Loja de temas", Padding = new Thickness(16, 10, 16, 10) };
            loja.Style = (Style)FindResource("BtnPrimario");
            loja.Click += (s, e) => new LojaTemasWindow { Owner = _dono }.ShowDialog();
            var criar = new Button { Content = "✏  Criar tema", Padding = new Thickness(16, 10, 16, 10), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Monte o seu tema (cores, vidro, imagem de fundo) e, se quiser, poste na loja" };
            criar.Style = (Style)FindResource("BtnSecundario");
            criar.Click += (s, e) => new CriarTemaWindow(_dono).ShowDialog();
            var botoes = new StackPanel { Orientation = Orientation.Horizontal };
            botoes.Children.Add(criar); botoes.Children.Add(loja);
            DockPanel.SetDock(botoes, Dock.Right);
            topo.Children.Add(botoes);
            var txt = new TextBlock { Text = "Baixe temas feitos por mim e pela comunidade, ou crie o seu e poste na loja. Os temas ficam aqui embaixo.", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            txt.Style = (Style)FindResource("Sub");
            topo.Children.Add(txt);
            Children.Add(topo);
            Children.Add(_lista);

            _aoMudar = () => Dispatcher.BeginInvoke(new Action(Refazer));
            Loaded += (s, e) => { TemaPacoteService.Mudou += _aoMudar; Refazer(); };
            Unloaded += (s, e) => TemaPacoteService.Mudou -= _aoMudar;
        }

        void Refazer()
        {
            _lista.Children.Clear();
            var temas = TemaPacoteService.Instalados;
            if (temas.Count == 0)
            {
                var vazio = new TextBlock { Text = "Nenhum tema baixado ainda. Abra a Loja de temas para escolher o primeiro.", TextWrapping = TextWrapping.Wrap };
                vazio.Style = (Style)FindResource("Sub");
                _lista.Children.Add(vazio);
                return;
            }
            string emUso = ConfigService.Atual.TemaPacote;
            foreach (var t in temas) _lista.Children.Add(Linha(t, string.Equals(emUso, t.Id, StringComparison.OrdinalIgnoreCase)));
        }

        UIElement Linha(TemaPacote t, bool emUso)
        {
            var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(14) };
            if (emUso) card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            var dp = new DockPanel();

            var acoes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var principal = new Button { Content = emUso ? "✖  Desativar" : "✔  Usar", Margin = new Thickness(8, 0, 0, 0) };
            principal.Style = (Style)FindResource(emUso ? "BtnSecundario" : "BtnPrimario");
            principal.Click += (s, e) =>
            {
                try { if (emUso) TemaPacoteService.Desativar(); else TemaPacoteService.Usar(t.Id); }
                catch (Exception ex) { Log.Warn("Tema: " + ex.Message); ToastWindow.Mostrar("Não deu certo", ex.Message, "⚠"); }
            };
            var remover = new Button { Content = "🗑", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Remover este tema" };
            remover.Style = (Style)FindResource("BtnPerigo");
            remover.Click += (s, e) =>
            {
                if (MessageBox.Show(_dono, $"Remover o tema “{t.Nome}”?" + (emUso ? "\n\nEle está em uso: o app volta ao tema e ao papel de parede de antes." : "") + "\nVocê pode baixar de novo na loja.",
                        "Remover tema", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                try { TemaPacoteService.Remover(t.Id); ToastWindow.Mostrar("Tema removido", t.Nome, "🗑"); }
                catch (Exception ex) { MessageBox.Show(_dono, "Não deu para remover agora:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            acoes.Children.Add(principal);
            if (TemaPacoteService.TemAjusteVidro(t))
            {
                var cfg = new Button { Content = "⚙", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Ajustar a transparência do vidro" };
                cfg.Style = (Style)FindResource("BtnSecundario");
                cfg.Click += (s, e) => new AjustarVidroWindow(_dono, t).Show();   // sem travar o app: dá para mexer e ver a janela mudar
                acoes.Children.Add(cfg);
            }
            if (t.Meu && TemaPacoteService.LerEstado(t) != null)
            {
                var editar = new Button { Content = "✏", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Editar este tema" };
                editar.Style = (Style)FindResource("BtnSecundario");
                editar.Click += (s, e) => new CriarTemaWindow(_dono, t).ShowDialog();
                acoes.Children.Add(editar);
            }
            acoes.Children.Add(remover);
            DockPanel.SetDock(acoes, Dock.Right);
            dp.Children.Add(acoes);

            // miniatura: o papel de parede do tema ou um degradê com as cores dele
            var mini = new Border { Width = 128, Height = 72, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
            mini.Background = new LinearGradientBrush(ThemeService.CorDe(t.Cores.Fundo, Colors.Black), ThemeService.CorDe(t.Cores.Destaque, Colors.Gray), 45);
            var img = new Image { Stretch = Stretch.UniformToFill };
            mini.Child = img;
            DockPanel.SetDock(mini, Dock.Left);
            dp.Children.Add(mini);
            if (t.Wallpaper.Length > 0)
            {
                var caminho = t.CaminhoWallpaper;
                Task.Run(() => WallpaperService.Carregar(caminho, 0, 320)).ContinueWith(r => Dispatcher.BeginInvoke(new Action(() => img.Source = r.Result)));
            }

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var l1 = new StackPanel { Orientation = Orientation.Horizontal };
            l1.Children.Add(new TextBlock { Text = t.Icone + "  " + t.Nome, FontWeight = FontWeights.SemiBold, FontSize = 14.5, VerticalAlignment = VerticalAlignment.Center });
            l1.Children.Add(Chip(t.Oficial ? "✔ Oficial" : t.Meu ? "✏ Meu tema" : "Comunidade", t.Oficial || t.Meu));
            if (emUso) l1.Children.Add(Chip("EM USO", true));
            info.Children.Add(l1);
            var det = new TextBlock { Text = $"v{t.Versao}  ·  por {(string.IsNullOrWhiteSpace(t.Autor) ? "autor desconhecido" : t.Autor)}", FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
            det.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            info.Children.Add(det);
            if (t.Descricao.Length > 0) info.Children.Add(new TextBlock { Text = t.Descricao, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
            dp.Children.Add(info);
            card.Child = dp;
            return card;
        }

        internal static Border Chip(string texto, bool accent)
        {
            var b = new Border { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Style = (Style)Application.Current.FindResource("Chip");
            var t = new TextBlock { Text = texto, FontSize = 11, FontWeight = FontWeights.SemiBold };
            if (accent) { b.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush"); t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); }   // texto normal: legível também sobre vidro
            b.Child = t;
            return b;
        }
    }

    /// <summary>NOVO 4.5: a loja de temas (lê temas/catalogo.json do repositório da loja; cada arquivo é conferido pelo SHA-256).</summary>
    public sealed class LojaTemasWindow : Window
    {
        readonly StackPanel _lista = new();
        readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) };
        readonly Button _atualizar = new() { Content = "↻  Atualizar", VerticalAlignment = VerticalAlignment.Center };
        List<ItemLojaTema> _itens = new();
        bool _lendo;

        public LojaTemasWindow()
        {
            Title = "Loja de temas";
            Width = 780; Height = 680; MinWidth = 560; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "BgBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");
            SourceInitialized += (s, e) => ThemeService.AplicarBarraTitulo(this);

            var raiz = new DockPanel { Margin = new Thickness(26, 22, 26, 18) };
            var cab = new DockPanel();
            _atualizar.Style = (Style)FindResource("BtnSecundario");
            _atualizar.Click += async (s, e) => await Carregar();
            var criar = new Button { Content = "✏  Criar o meu tema", Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Monte um tema e poste aqui na loja" };
            criar.Style = (Style)FindResource("BtnPrimario");
            criar.Click += (s, e) => new CriarTemaWindow(Owner ?? Application.Current.MainWindow).ShowDialog();
            var botoes = new StackPanel { Orientation = Orientation.Horizontal };
            botoes.Children.Add(criar); botoes.Children.Add(_atualizar);
            DockPanel.SetDock(botoes, Dock.Right);
            cab.Children.Add(botoes);
            var tit = new TextBlock { Text = "🛍  Loja de temas" };
            tit.Style = (Style)FindResource("Titulo");
            cab.Children.Add(tit);
            DockPanel.SetDock(cab, Dock.Top);
            raiz.Children.Add(cab);

            _status.Style = (Style)FindResource("Sub");
            DockPanel.SetDock(_status, Dock.Top);
            raiz.Children.Add(_status);

            raiz.Children.Add(new ScrollViewer { Content = _lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = raiz;

            Loaded += async (s, e) => await Carregar();
            TemaPacoteService.Mudou += AoMudar;
            Closed += (s, e) => TemaPacoteService.Mudou -= AoMudar;
        }

        void AoMudar() => Dispatcher.BeginInvoke(new Action(Montar));

        async Task Carregar()
        {
            if (_lendo) return;
            _lendo = true; _atualizar.IsEnabled = false;
            _status.Text = "Procurando temas na loja…";
            try
            {
                _itens = await TemaPacoteService.LerLoja();
                _status.Text = _itens.Count == 0 ? "A loja ainda não tem temas." : $"{_itens.Count} tema(s) disponíveis. Criados por {AppInfo.Criador} e pela comunidade; cada um é conferido antes de instalar.";
            }
            catch (Exception ex)
            {
                _itens = new();
                string motivo = ex is System.Net.Http.HttpRequestException h && h.StatusCode == System.Net.HttpStatusCode.NotFound ? "ainda não foi publicada"
                              : ex is FileNotFoundException ? "ainda não foi publicada"
                              : ex is TaskCanceledException ? "sem resposta" : "sem internet?";
                _status.Text = $"A loja de temas não respondeu agora ({motivo}).";
                Log.Info("Loja de temas: " + ex.Message);
            }
            _lendo = false; _atualizar.IsEnabled = true;
            Montar();
        }

        void Montar()
        {
            _lista.Children.Clear();
            void Grupo(string titulo, IEnumerable<ItemLojaTema> itens)
            {
                var l = itens.OrderBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (l.Count == 0) return;
                _lista.Children.Add(new TextBlock { Text = titulo, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 0, 8) });
                foreach (var i in l) _lista.Children.Add(Cartao(i));
            }
            Grupo("✔ Oficiais", _itens.Where(i => i.Oficial));
            Grupo("Da comunidade", _itens.Where(i => !i.Oficial));
        }

        UIElement Cartao(ItemLojaTema i)
        {
            var inst = TemaPacoteService.Achar(i.Id);
            var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 0, 12), Padding = new Thickness(14) };
            var dp = new DockPanel();

            Button b;
            if (inst == null) { b = new Button { Content = "⬇  Baixar" }; b.Style = (Style)FindResource("BtnPrimario"); }
            else if (AddonService.CompararVersao(i.Versao, inst.Versao) > 0) { b = new Button { Content = $"↑  Atualizar para v{i.Versao}" }; b.Style = (Style)FindResource("BtnPrimario"); }
            else { b = new Button { Content = "✔ Baixado", IsEnabled = false }; b.Style = (Style)FindResource("BtnSecundario"); }
            b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(12, 0, 0, 0);
            b.Click += async (s, e) =>
            {
                b.IsEnabled = false; var antes = b.Content; b.Content = "Baixando…";
                try
                {
                    var t = await TemaPacoteService.BaixarDaLoja(i);
                    ToastWindow.Mostrar("Tema baixado", $"{t.Nome} — já está na lista de temas (tela Aparência)", t.Icone);
                }
                catch (Exception ex)
                {
                    Log.Warn($"Baixar tema {i.Id}: {ex.Message}");
                    MessageBox.Show(this, "Não deu para baixar este tema:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning);
                    b.Content = antes; b.IsEnabled = true;
                }
            };
            DockPanel.SetDock(b, Dock.Right);
            dp.Children.Add(b);

            var prev = new Border { Width = 200, Height = 113, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
            prev.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            var img = new Image { Stretch = Stretch.UniformToFill };
            prev.Child = img;
            DockPanel.SetDock(prev, Dock.Left);
            dp.Children.Add(prev);
            _ = CarregarPrevia(i, img);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var l1 = new StackPanel { Orientation = Orientation.Horizontal };
            l1.Children.Add(new TextBlock { Text = i.Icone + "  " + i.Nome, FontWeight = FontWeights.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            if (i.Oficial) l1.Children.Add(TemasPainel.Chip("✔ Oficial", true));
            info.Children.Add(l1);
            var det = new TextBlock { Text = $"v{i.Versao}  ·  por {(string.IsNullOrWhiteSpace(i.Autor) ? "autor desconhecido" : i.Autor)}", FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
            det.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            info.Children.Add(det);
            if (i.Descricao.Length > 0) info.Children.Add(new TextBlock { Text = i.Descricao, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
            dp.Children.Add(info);
            card.Child = dp;
            return card;
        }

        static async Task CarregarPrevia(ItemLojaTema i, Image img)
        {
            var bytes = await TemaPacoteService.BaixarPrevia(i);
            if (bytes == null) return;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 420;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit(); bmp.Freeze();
                img.Source = bmp;
            }
            catch { }
        }
    }
}
