// ======================================================================================================
//  ARQUIVO: GameModeSync/Ui/Estilo.cs
//  Cores e peças prontas das telas do GameModeSync (tudo montado em código, sem XAML): textos, botões, cartões,
//  caixinhas de pergunta. Escuro, parecido com o GameModeHub, para combinar quando virar uma aba dele.
// ======================================================================================================
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GameModeSync.Ui
{
    public static class Estilo
    {
        public static readonly Brush Fundo = Cor("#16161E");
        public static readonly Brush Cartao = Cor("#22222E");
        public static readonly Brush Borda = Cor("#33334A");
        public static readonly Brush Texto = Cor("#ECECF4");
        public static readonly Brush Fraco = Cor("#9A9AB0");
        public static readonly Brush Destaque = Cor("#7C5CFF");
        public static readonly Brush Verde = Cor("#3DDC84");
        public static readonly Brush Amarelo = Cor("#F5C542");
        public static readonly Brush Vermelho = Cor("#FF5C6C");
        public static readonly Brush Azul = Cor("#4FA3FF");

        public static Brush Cor(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        public static TextBlock T(string texto, double tamanho = 13, Brush cor = null, bool negrito = false) => new()
        {
            Text = texto, FontSize = tamanho, Foreground = cor ?? Texto, TextWrapping = TextWrapping.Wrap,
            FontWeight = negrito ? FontWeights.SemiBold : FontWeights.Normal,
        };

        public static Button Botao(string texto, Action clique, bool principal = false, Brush cor = null)
        {
            var b = new Button
            {
                Content = texto, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = Brushes.White, Background = cor ?? (principal ? Destaque : Cor("#34344A")), BorderBrush = Borda, FontSize = 13,
            };
            var modelo = new ControlTemplate(typeof(Button));
            var borda = new FrameworkElementFactory(typeof(Border));
            borda.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borda.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            borda.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            borda.AppendChild(cp);
            modelo.VisualTree = borda;
            var gatilho = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            gatilho.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            modelo.Triggers.Add(gatilho);
            var passar = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            passar.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85));
            modelo.Triggers.Add(passar);
            b.Template = modelo;
            if (clique != null) b.Click += (_, _) => clique();
            return b;
        }

        public static Border Caixa(UIElement dentro, double margemBaixo = 10) => new()
        {
            Background = Cartao, BorderBrush = Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14), Margin = new Thickness(0, 0, 0, margemBaixo), Child = dentro,
        };

        public static TextBox Campo(string texto = "") => new()
        {
            Text = texto, Padding = new Thickness(6, 4, 6, 4), Background = Cor("#2C2C3C"), Foreground = Texto, BorderBrush = Borda,
            CaretBrush = Texto, FontSize = 13, Margin = new Thickness(0, 4, 0, 10),
        };

        public static WrapPanel Linha(params UIElement[] itens)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var i in itens) if (i != null) w.Children.Add(i);
            return w;
        }

        /// <summary>Janela simples por cima da principal, com o conteúdo pedido.</summary>
        public static Window Janela(Window dono, string titulo, UIElement conteudo, double largura = 560)
        {
            var w = new Window
            {
                Title = titulo, Owner = dono, Width = largura, SizeToContent = SizeToContent.Height, MaxHeight = 760,
                WindowStartupLocation = dono != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = Fundo, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Padding = new Thickness(18), Child = conteudo } },
            };
            return w;
        }

        public static bool Perguntar(Window dono, string titulo, string texto) =>
            MessageBox.Show(dono, texto, titulo, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        public static void Avisar(Window dono, string titulo, string texto, bool problema = false) =>
            MessageBox.Show(dono, texto, titulo, MessageBoxButton.OK, problema ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }
}
