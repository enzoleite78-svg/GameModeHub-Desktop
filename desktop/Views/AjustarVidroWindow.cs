// ======================================================================================================
//  ARQUIVO: Views/AjustarVidroWindow.cs
//  Janela (nao modal) do botao engrenagem dos temas de vidro: sliders de transparencia dos cartoes e da janela, ao vivo. Guarda em AppConfig.AjustesVidro[idDoTema].
// ======================================================================================================
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>
    /// NOVO 4.6.1: botão ⚙ dos temas de vidro transparente. Dois controles que mudam o app AO VIVO:
    /// • Cartões e lateral: mais transparentes ou mais opacos;
    /// • Fundo da janela: tinta sobre o vidro (0 % = vê tudo através; 100 % = janela sólida).
    /// </summary>
    public sealed class AjustarVidroWindow : Window
    {
        readonly TemaPacote _t;
        readonly Slider _cart = new() { Minimum = 20, Maximum = 200, SmallChange = 5, LargeChange = 20, IsMoveToPointEnabled = true };
        readonly Slider _jan = new() { Maximum = 100, SmallChange = 2, LargeChange = 10, IsMoveToPointEnabled = true };
        readonly TextBlock _cartTxt = new(), _janTxt = new(), _aviso = new() { TextWrapping = TextWrapping.Wrap };
        readonly Button _usar = new() { Content = "✔  Usar este tema agora", Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(45) };
        bool _montando = true, _janMexeu;
        readonly int _janPadrao;

        public AjustarVidroWindow(Window dono, TemaPacote t)
        {
            _t = t; Owner = dono;
            Title = "Ajustar vidro — " + t.Nome;
            Width = 430; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            // canto de baixo à direita do app, para você ver a janela mudando enquanto mexe
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = dono.Left + dono.ActualWidth - Width - 18; Top = dono.Top + dono.ActualHeight - 330;
            SetResourceReference(BackgroundProperty, "BgBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");
            SourceInitialized += (s, e) => ThemeService.AplicarBarraTitulo(this);
            // depois que a janela tem tamanho: encosta no canto de baixo do app, sem sair da tela
            Loaded += (s, e) =>
            {
                var area = SystemParameters.WorkArea;
                Top = Math.Min(dono.Top + dono.ActualHeight - ActualHeight - 20, area.Bottom - ActualHeight - 10);
                Top = Math.Max(Top, area.Top + 10);
                Left = Math.Max(area.Left + 10, Math.Min(Left, area.Right - ActualWidth - 10));
            };

            var ajuste = TemaPacoteService.AjusteDe(t.Id);
            _janPadrao = TemaPacoteService.JanelaPadraoPct(t);
            // vidro claro com o fundo todo transparente deixaria o texto escuro ilegível: limita o mínimo
            _jan.Minimum = TemaPacoteService.FundoClaro(t) ? 40 : 0;
            _cart.Value = ajuste.Cartoes;
            _jan.Value = Math.Max(_jan.Minimum, ajuste.Janela >= 0 ? ajuste.Janela : _janPadrao);
            _janMexeu = ajuste.Janela >= 0;

            var p = new StackPanel { Margin = new Thickness(24, 18, 24, 20) };
            var tit = new TextBlock { Text = $"{t.Icone}  {t.Nome}" };
            tit.Style = (Style)FindResource("Titulo");
            p.Children.Add(tit);
            p.Children.Add(Sub("Mexa nos controles e veja o app mudando ao vivo.", new Thickness(0, 2, 0, 14)));

            p.Children.Add(Bloco("Cartões e lateral", "mais transparentes  ◄  ►  mais opacos", _cart, _cartTxt));
            p.Children.Add(Bloco("Fundo da janela", "vê tudo por trás  ◄  ►  janela sólida", _jan, _janTxt));

            _aviso.Style = (Style)FindResource("Sub"); _aviso.Margin = new Thickness(0, 4, 0, 0);
            p.Children.Add(_aviso);
            _usar.Style = (Style)FindResource("BtnPrimario");
            _usar.Click += (s, e) => { try { TemaPacoteService.Usar(_t.Id); Atualizar(); } catch (Exception ex) { ToastWindow.Mostrar("Não deu certo", ex.Message, "⚠"); } };
            p.Children.Add(_usar);

            var linha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var restaurar = new Button { Content = "↺  Restaurar padrão" }; restaurar.Style = (Style)FindResource("BtnSecundario");
            restaurar.Click += (s, e) =>
            {
                _montando = true;
                TemaPacoteService.RestaurarAjuste(_t.Id);
                _cart.Value = 100; _jan.Value = Math.Max(_jan.Minimum, _janPadrao); _janMexeu = false;
                _montando = false; Atualizar();
            };
            var fechar = new Button { Content = "Fechar", Margin = new Thickness(8, 0, 0, 0) }; fechar.Style = (Style)FindResource("BtnSecundario");
            fechar.Click += (s, e) => Close();
            linha.Children.Add(restaurar); linha.Children.Add(fechar);
            p.Children.Add(linha);
            Content = p;

            _cart.ValueChanged += (s, e) => Mudou();
            _jan.ValueChanged += (s, e) => { if (!_montando) _janMexeu = true; Mudou(); };
            _timer.Tick += (s, e) => { _timer.Stop(); Aplicar(); };
            Closed += (s, e) => { _timer.Stop(); Aplicar(); ConfigService.SalvarAgora(); };
            _montando = false;
            Atualizar();
        }

        UIElement Bloco(string rotulo, string dica, Slider s, TextBlock valor)
        {
            var b = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var topo = new DockPanel();
            valor.FontWeight = FontWeights.SemiBold; DockPanel.SetDock(valor, Dock.Right);
            topo.Children.Add(valor);
            topo.Children.Add(new TextBlock { Text = rotulo, FontWeight = FontWeights.SemiBold });
            b.Children.Add(topo);
            s.Margin = new Thickness(0, 6, 0, 2);
            b.Children.Add(s);
            b.Children.Add(Sub(dica, new Thickness(0)));
            return b;
        }

        TextBlock Sub(string texto, Thickness m)
        {
            var t = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = m, FontSize = 11.5 };
            t.Style = (Style)FindResource("Sub");
            return t;
        }

        void Mudou()
        {
            _cartTxt.Text = (int)_cart.Value + "%" + ((int)_cart.Value == 100 ? " (padrão)" : "");
            _janTxt.Text = (int)_jan.Value + "%" + (!_janMexeu || (int)_jan.Value == _janPadrao ? " (padrão)" : "");
            if (_montando) return;
            _timer.Stop(); _timer.Start();   // junta vários movimentos seguidos: aplica a cada ~45 ms
        }

        void Aplicar()
        {
            if (_montando) return;
            try { TemaPacoteService.DefinirAjuste(_t.Id, (int)Math.Round(_cart.Value), _janMexeu ? (int)Math.Round(_jan.Value) : -1); }
            catch (Exception ex) { Log.Warn("Ajustar vidro: " + ex.Message); }
        }

        void Atualizar()
        {
            bool emUso = string.Equals(ConfigService.Atual.TemaPacote, _t.Id, StringComparison.OrdinalIgnoreCase);
            _usar.Visibility = emUso ? Visibility.Collapsed : Visibility.Visible;
            _aviso.Text = emUso ? "" : "Este tema não está em uso. Use-o para ver o resultado ao vivo (os ajustes ficam guardados).";
            Mudou();
        }
    }
}
