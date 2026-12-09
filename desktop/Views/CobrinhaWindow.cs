// ======================================================================================================
//  ARQUIVO: Views/CobrinhaWindow.cs
//  Easter egg: jogo da cobrinha (10 cliques em "e_Almeida25" nos creditos).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>
    /// NOVO 4.3: easter egg — 10 cliques no nome dos créditos abrem a cobrinha.
    /// Setas/WASD ou direcional/analógico do controle. Espaço/Enter/A = começar ou pausar. Esc/B = sair.
    /// </summary>
    public sealed class CobrinhaWindow : Window
    {
        const int Col = 26, Lin = 18, Tam = 24;
        readonly Canvas _tela = new() { Width = Col * Tam, Height = Lin * Tam, ClipToBounds = true };
        readonly TextBlock _placar = new() { FontSize = 15, FontWeight = FontWeights.SemiBold };
        readonly TextBlock _recorde = new() { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right };
        readonly TextBlock _aviso = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        readonly Border _painelAviso = new() { CornerRadius = new CornerRadius(14), Padding = new Thickness(22, 16, 22, 16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
        readonly LinkedList<(int x, int y)> _cobra = new();
        readonly Queue<(int dx, int dy)> _fila = new();
        readonly Random _rnd = new();
        (int dx, int dy) _dir = (1, 0);
        (int x, int y) _comida;
        int _pontos;
        bool _rodando, _fim = true;
        readonly Action<Botao> _botao;

        public CobrinhaWindow()
        {
            Title = "🐍 Cobrinha — GameModeHub";
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            SetResourceReference(BackgroundProperty, "BgBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont");

            var fundoTela = new Border { CornerRadius = new CornerRadius(12), Child = _tela, Padding = new Thickness(0) };
            fundoTela.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            fundoTela.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            fundoTela.BorderThickness = new Thickness(1);

            _painelAviso.SetResourceReference(Border.BackgroundProperty, "ToastBrush");
            _painelAviso.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            _painelAviso.BorderThickness = new Thickness(1);
            _painelAviso.Child = _aviso;
            var grade = new Grid();
            grade.Children.Add(fundoTela);
            grade.Children.Add(_painelAviso);

            _recorde.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            var topo = new DockPanel { Margin = new Thickness(2, 0, 2, 10) };
            DockPanel.SetDock(_recorde, Dock.Right);
            topo.Children.Add(_recorde);
            topo.Children.Add(_placar);

            var dica = new TextBlock { Text = "Setas / WASD / controle  ·  Espaço = pausar  ·  Esc = sair", FontSize = 11.5, Margin = new Thickness(2, 10, 2, 0), HorizontalAlignment = HorizontalAlignment.Center };
            dica.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

            var raiz = new StackPanel { Margin = new Thickness(20) };
            raiz.Children.Add(topo);
            raiz.Children.Add(grade);
            raiz.Children.Add(dica);
            Content = raiz;

            _timer.Tick += (s, e) => Passo();
            KeyDown += Tecla;
            _botao = b => Dispatcher.BeginInvoke(() => Controle(b));
            if (App.Controle != null) App.Controle.BotaoPressionado += _botao;
            Closed += (s, e) =>
            {
                _timer.Stop();
                if (App.Controle != null) App.Controle.BotaoPressionado -= _botao;
            };
            SourceInitialized += (s, e) => ThemeService.AplicarBarraTitulo(this);

            Novo();
            Mensagem("🐍 Cobrinha secreta\nEspaço, Enter ou A para começar");
        }

        void Novo()
        {
            _cobra.Clear(); _fila.Clear();
            for (int i = 0; i < 4; i++) _cobra.AddFirst((5 + i, Lin / 2));
            _dir = (1, 0); _pontos = 0; _timer.Interval = TimeSpan.FromMilliseconds(120);
            NovaComida();
            Desenhar();
        }

        void NovaComida()
        {
            var livres = new List<(int, int)>();
            for (int x = 0; x < Col; x++) for (int y = 0; y < Lin; y++) if (!_cobra.Contains((x, y))) livres.Add((x, y));
            _comida = livres.Count == 0 ? (-1, -1) : livres[_rnd.Next(livres.Count)];
        }

        void Comecar()
        {
            if (_fim) { Novo(); _fim = false; }
            _rodando = !_rodando;
            if (_rodando) { _painelAviso.Visibility = Visibility.Collapsed; _timer.Start(); }
            else { _timer.Stop(); Mensagem("⏸ Pausado\nEspaço ou A para continuar"); }
        }

        void Virar(int dx, int dy)
        {
            if (!_rodando) return;
            var ultimo = _fila.Count > 0 ? _fila.Last() : _dir;
            if (ultimo.dx == -dx && ultimo.dy == -dy) return;   // não volta para trás
            if (ultimo == (dx, dy) || _fila.Count >= 3) return;
            _fila.Enqueue((dx, dy));
        }

        void Tecla(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Up: case Key.W: Virar(0, -1); break;
                case Key.Down: case Key.S: Virar(0, 1); break;
                case Key.Left: case Key.A: Virar(-1, 0); break;
                case Key.Right: case Key.D: Virar(1, 0); break;
                case Key.Space: case Key.Enter: case Key.P: Comecar(); break;
                case Key.Escape: Close(); break;
                default: return;
            }
            e.Handled = true;
        }

        void Controle(Botao b)
        {
            if (!IsActive) return;
            switch (b)
            {
                case Botao.Cima: Virar(0, -1); break;
                case Botao.Baixo: Virar(0, 1); break;
                case Botao.Esq: Virar(-1, 0); break;
                case Botao.Dir: Virar(1, 0); break;
                case Botao.A: case Botao.Start: Comecar(); break;
                case Botao.B: Close(); break;
            }
        }

        void Passo()
        {
            if (_fila.Count > 0) _dir = _fila.Dequeue();
            var cab = _cobra.First.Value;
            var novo = (x: cab.x + _dir.dx, y: cab.y + _dir.dy);
            bool comeu = novo == _comida;
            if (!comeu) _cobra.RemoveLast();
            if (novo.x < 0 || novo.y < 0 || novo.x >= Col || novo.y >= Lin || _cobra.Contains(novo))
            {
                if (!comeu) _cobra.AddLast(_cobra.Last.Value);
                Perdeu();
                return;
            }
            _cobra.AddFirst(novo);
            if (comeu)
            {
                _pontos++;
                if (_pontos % 5 == 0 && _timer.Interval.TotalMilliseconds > 60) _timer.Interval -= TimeSpan.FromMilliseconds(8);
                NovaComida();
                if (App.Controle != null && App.Controle.Conectado) App.Controle.Vibrar(60, 18000);
            }
            Desenhar();
        }

        void Perdeu()
        {
            _timer.Stop(); _rodando = false; _fim = true;
            var c = ConfigService.Atual;
            bool recorde = _pontos > c.CobrinhaRecorde;
            if (recorde) { c.CobrinhaRecorde = _pontos; ConfigService.Salvar(true); }
            if (App.Controle != null && App.Controle.Conectado) App.Controle.Vibrar(300, 40000);
            Desenhar();
            Mensagem((recorde && _pontos > 0 ? "🏆 Novo recorde!\n" : "💥 Fim de jogo\n") + $"{_pontos} ponto(s)\nEspaço ou A para jogar de novo");
        }

        void Mensagem(string texto) { _aviso.Text = texto; _painelAviso.Visibility = Visibility.Visible; }

        void Desenhar()
        {
            _tela.Children.Clear();
            var accent = (Brush)Application.Current.FindResource("AccentBrush");
            var suave = (Brush)Application.Current.FindResource("AccentSoftBrush");
            var perigo = (Brush)Application.Current.FindResource("DangerBrush");
            if (_comida.x >= 0)
            {
                var maca = new Ellipse { Width = Tam - 8, Height = Tam - 8, Fill = perigo };
                Canvas.SetLeft(maca, _comida.x * Tam + 4); Canvas.SetTop(maca, _comida.y * Tam + 4);
                _tela.Children.Add(maca);
            }
            bool primeiro = true;
            foreach (var (x, y) in _cobra)
            {
                var r = new Rectangle { Width = Tam - 2, Height = Tam - 2, RadiusX = 6, RadiusY = 6, Fill = primeiro ? accent : suave, Stroke = accent, StrokeThickness = primeiro ? 0 : 1 };
                Canvas.SetLeft(r, x * Tam + 1); Canvas.SetTop(r, y * Tam + 1);
                _tela.Children.Add(r);
                primeiro = false;
            }
            _placar.Text = $"🍎 {_pontos}";
            _recorde.Text = $"Recorde: {Math.Max(_pontos, ConfigService.Atual.CobrinhaRecorde)}";
        }
    }
}
