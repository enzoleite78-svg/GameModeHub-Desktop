// ======================================================================================================
//  ARQUIVO: Views/PecasTela.cs
//  Pecas de tela reaproveitadas pelas telas montadas em codigo da 3.4.34:
//    Peca         cartoes, textos, botoes, chaves e linhas com o estilo do tema.
//    Explicacao   o cartao "O que esta aba faz": aparece aberto ate a pessoa clicar em Entendi; depois vira um botao pequeno que abre de novo.
//    AvisoWindow  pergunta com lista do que vai acontecer e uma caixinha opcional (usada ao desligar algo em Geral -> Opcoes de instalacao).
// ======================================================================================================
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    internal static class Peca
    {
        public static T Estilo<T>(T el, string estilo) where T : FrameworkElement { el.SetResourceReference(FrameworkElement.StyleProperty, estilo); return el; }
        public static Border Cartao(UIElement conteudo) => Estilo(new Border { Child = conteudo }, "Card");
        public static TextBlock Sub(string texto, Thickness margem = default) => Estilo(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = margem }, "Sub");
        public static TextBlock Forte(string texto, double tam = 15) => new() { Text = texto, FontSize = tam, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        /// <summary>Texto que se confere a cada 2 s enquanto está na tela (o código de parear troca a cada 10 min e depois de cada uso).</summary>
        public static TextBlock Vivo(Func<string> texto, double tam)
        {
            var t = new TextBlock { Text = texto(), FontSize = tam, TextWrapping = TextWrapping.Wrap };
            var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            relogio.Tick += (s, e) => { if (t.IsVisible && texto() is var novo && novo != t.Text) t.Text = novo; };
            t.Loaded += (s, e) => relogio.Start(); t.Unloaded += (s, e) => relogio.Stop();
            return t;
        }
        public static string CodigoParear() { var c = App.Servidor?.CodigoPareamento ?? "------"; return c.Length == 6 ? c.Insert(3, " ") : c; }
        public static TextBlock Texto(string texto, Thickness margem = default) => new() { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = margem };
        public static TextBlock Rotulo(string t) => Estilo(new TextBlock { Text = t }, "Rotulo");

        public static Button Botao(string texto, string estilo, Action acao)
        {
            var b = Estilo(new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) }, estilo);
            b.Click += (s, e) => acao();
            return b;
        }

        public static CheckBox Chave(string texto, bool valor, Action<bool> aoMudar, bool forte = false)
        {
            var c = new CheckBox { Content = texto, IsChecked = valor, Margin = new Thickness(0, forte ? 0 : 10, 0, 0), FontWeight = forte ? FontWeights.SemiBold : FontWeights.Normal };
            c.SetResourceReference(FrameworkElement.StyleProperty, "Interruptor");
            AutomationProperties.SetName(c, texto);
            c.Click += (s, e) => { aoMudar(c.IsChecked == true); ConfigService.Salvar(true); };
            return c;
        }

        public static FrameworkElement Linha(string rotulo, FrameworkElement el)
        {
            var d = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            d.Children.Add(new TextBlock { Text = rotulo, Width = 190, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            d.Children.Add(el);
            return d;
        }

        /// <summary>Etiqueta: "47 MB / para baixar".</summary>
        public static Border Etiqueta(string grande, string pequeno)
        {
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = grande, FontSize = 19, FontWeight = FontWeights.SemiBold });
            p.Children.Add(Sub(pequeno));
            var b = new Border { Child = p, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 18, 10), Margin = new Thickness(0, 0, 10, 8), MinWidth = 150 };
            b.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            return b;
        }
    }

    internal sealed class Explicacao : ContentControl
    {
        readonly string _id, _titulo; readonly string[] _linhas;

        public Explicacao(string id, string titulo, params string[] linhas)
        {
            _id = id; _titulo = titulo; _linhas = linhas;
            Focusable = false; MaxWidth = 780; HorizontalAlignment = HorizontalAlignment.Left;
            Mostrar(!ConfigService.Atual.ExplicacoesVistas.Contains(id));
        }

        /// <summary>true = encolhe por enquanto (sem marcar como lida), para telas que precisam de altura.</summary>
        public void Encolher(bool sim) => Mostrar(!sim && !ConfigService.Atual.ExplicacoesVistas.Contains(_id));

        void Mostrar(bool aberto)
        {
            if (!aberto)
            {
                var b = Peca.Botao("ⓘ  O que esta aba faz?", "BtnTexto", () => Mostrar(true));
                b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 4);
                Content = b;
                return;
            }
            var p = new StackPanel();
            p.Children.Add(Peca.Forte(_titulo));
            foreach (var l in _linhas) p.Children.Add(Peca.Texto(l, new Thickness(0, 6, 0, 0)));
            var ok = Peca.Botao("✔  Entendi", "BtnSecundario", () =>
            {
                if (!ConfigService.Atual.ExplicacoesVistas.Contains(_id)) { ConfigService.Atual.ExplicacoesVistas.Add(_id); ConfigService.Salvar(true); }
                Mostrar(false);
            });
            ok.HorizontalAlignment = HorizontalAlignment.Left; ok.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(ok);
            var c = Peca.Cartao(p); c.Margin = new Thickness(0, 0, 0, 12);
            Content = c;
        }
    }

    internal sealed class AvisoWindow : Window
    {
        readonly CheckBox _extra;

        AvisoWindow(Window dono, string titulo, string texto, (string titulo, string[] linhas)[] blocos, string extra, string extraDetalhe, string confirmar)
        {
            Owner = dono; Title = AppInfo.Nome;
            Width = 580; SizeToContent = SizeToContent.Height; MaxHeight = SystemParameters.WorkArea.Height - 20;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            SetResourceReference(BackgroundProperty, "BgBrush"); SetResourceReference(ForegroundProperty, "TextBrush"); SetResourceReference(FontFamilyProperty, "UiFont");
            SourceInitialized += (s, e) => ThemeService.AplicarBarraTitulo(this);

            var p = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
            p.Children.Add(Peca.Forte(titulo, 19));
            if (texto.Length > 0) p.Children.Add(Peca.Texto(texto, new Thickness(0, 8, 0, 0)));
            foreach (var (t, linhas) in blocos.Where(b => b.linhas.Length > 0))
            {
                var b = new StackPanel();
                b.Children.Add(Peca.Forte(t, 13.5));
                foreach (var l in linhas) b.Children.Add(Peca.Texto(l, new Thickness(0, 5, 0, 0)));
                var c = Peca.Cartao(b); c.Margin = new Thickness(0, 14, 0, 0); c.Padding = new Thickness(16, 12, 16, 14);
                p.Children.Add(c);
            }
            if (extra != null)
            {
                _extra = new CheckBox { IsChecked = false, Margin = new Thickness(2, 16, 0, 0), Content = new TextBlock { Text = extra, TextWrapping = TextWrapping.Wrap } };
                _extra.SetResourceReference(ForegroundProperty, "TextBrush");
                AutomationProperties.SetName(_extra, extra);
                p.Children.Add(_extra);
                if (!string.IsNullOrEmpty(extraDetalhe)) p.Children.Add(Peca.Sub(extraDetalhe, new Thickness(24, 3, 0, 0)));
            }
            var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            var nao = Peca.Estilo(new Button { Content = "Cancelar", IsCancel = true, IsDefault = true }, "BtnSecundario");
            var sim = Peca.Estilo(new Button { Content = confirmar, Margin = new Thickness(8, 0, 0, 0) }, "BtnPerigo");
            sim.Click += (s, e) => DialogResult = true;
            botoes.Children.Add(nao); botoes.Children.Add(sim);
            p.Children.Add(botoes);
            Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        /// <summary>extra = texto da caixinha (null = sem caixinha). Devolve se confirmou e se a caixinha estava marcada.</summary>
        public static (bool sim, bool extra) Perguntar(Window dono, string titulo, string texto, (string titulo, string[] linhas)[] blocos, string extra, string extraDetalhe, string confirmar)
        {
            var w = new AvisoWindow(dono, titulo, texto, blocos, extra, extraDetalhe, confirmar);
            return (w.ShowDialog() == true, w._extra?.IsChecked == true);
        }
    }
}
