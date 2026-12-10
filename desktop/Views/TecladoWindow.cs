// ======================================================================================================
//  ARQUIVO: Views/TecladoWindow.cs
//  Teclado na tela proprio (janela sem foco: WS_EX_NOACTIVATE). Para testar digitacao use clique real do mouse em outro programa; Invoke por UIA muda o foco e da falso negativo.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using GameModeHub.Services;
using GameModeHub.Core;

namespace GameModeHub.Views
{
    /// <summary>
    /// Teclado na tela: fica por cima, NÃO tira o foco do programa onde você está digitando.
    /// Controle: direcional escolhe, A digita, X apaga, Y espaço, LB maiúsculas, RB símbolos, Start Enter, B fecha.
    /// </summary>
    public sealed class TecladoWindow : Window
    {
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
        private const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;

        private sealed record Tecla(string Rotulo, string Acao, double Largura = 1);

        private static readonly string[] Letras = { "1234567890", "qwertyuiop", "asdfghjklç", "zxcvbnm,.?" };
        private static readonly string[] Simbolos = { "!@#$%&*()-", "_=+[]{}/\\|", ";:'\"<>~^´`", "áéíóúâêôãõ" };

        private bool _maiusculas, _simbolos;
        private int _linha = 1, _coluna;
        private readonly StackPanel _teclas = new();
        private readonly List<List<(Button botao, Tecla tecla)>> _grade = new();

        public TecladoWindow()
        {
            Title = "Teclado do " + AppInfo.Nome + "";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true;
            ShowActivated = false; ShowInTaskbar = false; Focusable = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            SetResourceReference(BackgroundProperty, "BgBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");

            var corpo = new StackPanel { Margin = new Thickness(12) };
            corpo.Children.Add(_teclas);
            var ajuda = new TextBlock { Text = AtalhosControle.Rotular("{A} digita · {X} apaga · {Y} espaço · {LB} maiúsculas · {RB} símbolos · {Start} Enter · {B} ou {Select}+{X} fecha"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
            ajuda.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            corpo.Children.Add(ajuda);
            var borda = new Border { BorderThickness = new Thickness(1), Child = corpo };
            borda.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            Content = borda;
            Montar();

            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
                HwndSource.FromHwnd(h)?.AddHook((IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool tratado) =>
                {
                    if (msg == WM_MOUSEACTIVATE) { tratado = true; return new IntPtr(MA_NOACTIVATE); }
                    return IntPtr.Zero;
                });
            };
            // embaixo, no meio da tela principal
            SizeChanged += (s, e) =>
            {
                var area = SystemParameters.WorkArea;
                Left = area.Left + (area.Width - ActualWidth) / 2;
                Top = area.Bottom - ActualHeight - 12;
            };
        }

        private void Montar()
        {
            _teclas.Children.Clear(); _grade.Clear();
            var linhas = (_simbolos ? Simbolos : Letras)
                .Select(l => l.Select(c => { var s = _maiusculas ? char.ToUpper(c).ToString() : c.ToString(); return new Tecla(s, "txt:" + s); }).ToList()).ToList();
            linhas.Add(new List<Tecla>
            {
                new("⇧", "maiusculas", 1.4), new(_simbolos ? "abc" : "!#1", "simbolos", 1.4), new("Espaço", "txt: ", 3),
                new("⌫", "k:backspace", 1.4), new("Enter", "k:enter", 1.4), new("Tab", "k:tab"), new("✕", "fechar")
            });
            foreach (var linha in linhas)
            {
                var painel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                var itens = new List<(Button, Tecla)>();
                foreach (var t in linha)
                {
                    var b = new Button
                    {
                        Content = new TextBlock { Text = t.Rotulo, FontSize = 18 }, Width = 56 * t.Largura + 6 * (t.Largura - 1), Height = 52,
                        Margin = new Thickness(3), Padding = new Thickness(0), Focusable = false
                    };
                    System.Windows.Automation.AutomationProperties.SetName(b, "Tecla " + t.Rotulo);
                    var tecla = t;
                    b.Click += (s, e) => Apertar(tecla);
                    painel.Children.Add(b);
                    itens.Add((b, t));
                }
                _teclas.Children.Add(painel);
                _grade.Add(itens);
            }
            _linha = Math.Clamp(_linha, 0, _grade.Count - 1);
            _coluna = Math.Clamp(_coluna, 0, _grade[_linha].Count - 1);
            Destacar();
        }

        private void Destacar()
        {
            for (int l = 0; l < _grade.Count; l++)
                for (int c = 0; c < _grade[l].Count; c++)
                {
                    var (b, t) = _grade[l][c];
                    bool sel = l == _linha && c == _coluna;
                    bool ligado = t.Acao == "maiusculas" && _maiusculas;
                    b.SetResourceReference(StyleProperty, sel ? "BtnPrimario" : "BtnSecundario");
                    b.Opacity = ligado && !sel ? 0.7 : 1;
                    b.BorderThickness = new Thickness(ligado ? 2 : 0);
                }
        }

        private void Apertar(Tecla t)
        {
            if (t.Acao.StartsWith("txt:")) InputService.DigitarTexto(t.Acao.Substring(4));
            else if (t.Acao.StartsWith("k:")) InputService.TeclaEspecial(t.Acao.Substring(2));
            else if (t.Acao == "maiusculas") { _maiusculas = !_maiusculas; Montar(); }
            else if (t.Acao == "simbolos") { _simbolos = !_simbolos; Montar(); }
            else if (t.Acao == "fechar") Close();
        }

        public void Controle(Botao b)
        {
            switch (b)
            {
                case Botao.Cima: Mover(-1, 0); break;
                case Botao.Baixo: Mover(1, 0); break;
                case Botao.Esq: Mover(0, -1); break;
                case Botao.Dir: Mover(0, 1); break;
                case Botao.A: Apertar(_grade[_linha][_coluna].tecla); break;
                case Botao.X: InputService.TeclaEspecial("backspace"); break;
                case Botao.Y: InputService.DigitarTexto(" "); break;
                case Botao.LB: _maiusculas = !_maiusculas; Montar(); break;
                case Botao.RB: _simbolos = !_simbolos; Montar(); break;
                case Botao.Start: InputService.TeclaEspecial("enter"); break;
                case Botao.B: Close(); break;
            }
        }

        private void Mover(int dl, int dc)
        {
            if (dl != 0)
            {
                // ao trocar de linha, mantém a posição na tela (as linhas têm tamanhos diferentes)
                double proporcao = (_coluna + 0.5) / _grade[_linha].Count;
                _linha = (_linha + dl + _grade.Count) % _grade.Count;
                _coluna = Math.Clamp((int)(proporcao * _grade[_linha].Count), 0, _grade[_linha].Count - 1);
            }
            else _coluna = (_coluna + dc + _grade[_linha].Count) % _grade[_linha].Count;
            Destacar();
        }
    }
}
