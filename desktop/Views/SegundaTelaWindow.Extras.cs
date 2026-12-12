// ======================================================================================================
//  ARQUIVO: Views/SegundaTelaWindow.Extras.cs
//  Parte do MENU HOME (3.4.38): a bateria dos controles no alto da tela e a tela "Botoes extras", no jeito do Switch 2: escolher o botao de tras (ou o pequeno de cima), apertar A e depois apertar o botao que ele deve imitar.
//  Nada aqui fala direto com o controle: quem le e grava e o ControlesExtras, sempre fora da linha da tela.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed partial class SegundaTelaWindow
    {
        readonly string _jogoId;                 // "cemu:00050000…"; "" = aberto pela aba, sem jogo
        readonly bool _soExtras;
        List<ControleExtra> _controles = new();
        List<BateriaControle> _baterias = new();
        Task _procura;
        Action<string> _capturar;                // esperando o botão a imitar

        // ---------- bateria ----------
        /// <summary>Lê os controles fora da tela e mostra a bateria; repete a cada 30 s enquanto a tela estiver aberta.</summary>
        void ProcurarControles()
        {
            if (!_home || _procura != null) return;
            _procura = Task.Run(async () =>
            {
                while (!_encerrando)
                {
                    await Reler();
                    for (int i = 0; i < 60 && !_encerrando; i++) await Task.Delay(500);
                }
            });
        }

        async Task Reler()
        {
            List<ControleExtra> c; List<BateriaControle> b;
            try { c = ControlesExtras.Procurar(); b = ControlesExtras.Baterias(c); } catch (Exception ex) { Log.Warn("Controles: " + ex.Message); return; }
            await Dispatcher.InvokeAsync(() =>
            {
                if (_capturar == null && !_gravando) _controles = c;
                _baterias = b; MostrarBaterias();
            });
        }

        StackPanel _cantoBateria;
        FrameworkElement CantoBateria()
        {
            _cantoBateria = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
            MostrarBaterias();
            return _cantoBateria;
        }

        void MostrarBaterias()
        {
            if (_cantoBateria == null) return;
            _cantoBateria.Children.Clear();
            var lista = _baterias.Take(3).ToList();
            _cantoBateria.Margin = new Thickness(0, (190 - lista.Count * 52) / 2.0, 44, 0);
            foreach (var b in lista)
            {
                var l = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Height = 52 };
                TextBlock P(string t, Brush cor, FontWeight peso) { var x = T(t, 25, cor, peso); x.VerticalAlignment = VerticalAlignment.Center; x.TextWrapping = TextWrapping.NoWrap; return x; }
                l.Children.Add(P(b.Nome, Suave, FontWeights.Normal));
                if (b.Porcento >= 0)
                {
                    var nivel = P((b.Carregando ? "⚡ " : "") + b.Porcento + "%", Escuro, FontWeights.SemiBold); nivel.Margin = new Thickness(16, 0, 12, 0);
                    l.Children.Add(nivel); l.Children.Add(Pilha(b.Porcento));
                }
                else { var t = P(b.Texto, Escuro, FontWeights.SemiBold); t.Margin = new Thickness(16, 0, 0, 0); l.Children.Add(t); }
                _cantoBateria.Children.Add(l);
            }
        }

        static FrameworkElement Pilha(int p)
        {
            var g = new Grid { Width = 58, Height = 28, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Border { Width = 52, HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = Escuro, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(7) });
            g.Children.Add(new Border { Width = 5, Height = 12, HorizontalAlignment = HorizontalAlignment.Right, Background = Escuro, CornerRadius = new CornerRadius(0, 3, 3, 0) });
            g.Children.Add(new Border { Width = Math.Max(4, 40 * p / 100.0), Height = 16, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 0), CornerRadius = new CornerRadius(3), Background = Cor(p <= 20 ? "#E2453C" : p <= 40 ? "#E8A21D" : "#3DAF57") });
            return g;
        }

        // ---------- botões extras ----------
        static int _qualControle;                // lembra enquanto o app estiver aberto
        int _qualExtra; bool _soEste, _gravando;
        ControleExtra Atual => _controles.Count == 0 ? null : _controles[Math.Min(_qualControle, _controles.Count - 1)];
        static readonly string[] Lados = { "em cima, à esquerda", "em cima, à direita", "atrás, à esquerda", "atrás, à direita" };

        void AbrirExtras()
        {
            _soEste = false;
            if (_controles.Count > 0) { MontarExtras(); return; }
            Limpar();
            Faixas("Botões extras", "Procurando o controle…");
            Task.Run(async () => { await Reler(); _ = Dispatcher.BeginInvoke(new Action(() => { if (!_encerrando) MontarExtras(); })); });
        }

        void SairDosExtras() { if (_soExtras) { _aoBotao = null; _escolha.TrySetResult(EscolhaTela.SemMudar); } else MontarEscolha(2); }

        void MontarExtras()
        {
            var c = Atual;
            if (c == null) { SemControle(); return; }
            Limpar();
            var rodape = new List<(string, string, Action)> { ("✥", "Mudar", () => MoverExtra((_qualExtra + 1) % 4)), Comando(Botao.A, "Trocar"), Comando(Botao.X, "Voltar ao normal") };
            if (_controles.Count > 1) rodape.Add(Comando(Botao.RB, "Outro controle"));
            rodape.Add(Comando(Botao.B, _soExtras ? "Sair" : "Voltar"));
            Faixas("Botões extras", c.Nome + (c.Perfil > 0 ? "  ·  perfil " + c.Perfil : ""), rodape.ToArray());
            _palco.Children.Add(CantoBateria());

            if (c.SemPerfil || !c.PodeProgramar)
            {
                Recado(c.PodeProgramar ? "Falta ligar um perfil no controle" : "Não consegui ler os botões deste controle",
                    c.PodeProgramar ? $"O {c.Nome} está no modo de fábrica, que não guarda mudanças.\nAperte {AtalhosControle.Nome(Botao.A)} e eu preparo um perfil para você." : $"Desligue e ligue o controle, e aperte {AtalhosControle.Nome(Botao.A)} para tentar de novo.");
                _aoBotao = (s, b) =>
                {
                    if (b is Botao.B or Botao.Guia) SairDosExtras();
                    else if (b is Botao.LB or Botao.RB) OutroControle();
                    else if (b is Botao.A or Botao.Start) { if (c.PodeProgramar) Trabalhar("Preparando o controle…", () => ControlesExtras.Preparar(c), true); else AbrirDeNovo(); }
                };
                return;
            }

            // desenho no meio e uma ficha para cada botão dos lados, ligadas por uma linha
            const double escala = 0.80, fx = 960 - 530 * escala, fy = 290;
            var tela = new Canvas { Width = 1920, Height = 1080 };
            var pontos = SegundaTelaDesenhos.PontosExtras.Select(p => new Point(fx + p.X * escala, fy + p.Y * escala)).ToArray();
            var fichas = new[] { new Point(64, 226), new Point(1456, 226), new Point(64, 600), new Point(1456, 600) };
            var desenho = new Image { Source = SegundaTelaDesenhos.ControleExtras(_qualExtra, TomClaro, Tom), Width = 1060 * escala, Height = 720 * escala };
            Canvas.SetLeft(desenho, fx); Canvas.SetTop(desenho, fy); tela.Children.Add(desenho);
            for (int i = 0; i < 4; i++)
            {
                bool f = i == _qualExtra, esq = c.Extras[i].Esquerda;
                // os de cima: linha reta até em cima do botão e depois desce; os de trás: direto
                var de = new Point(esq ? fichas[i].X + 400 : fichas[i].X, fichas[i].Y + (c.Extras[i].Atras ? 100 : 36));
                var linha = new Polyline { Points = { de, new Point(c.Extras[i].Atras ? de.X + (esq ? 50 : -50) : pontos[i].X, de.Y), pontos[i] }, Stroke = f ? new SolidColorBrush(Tom) : Cor("#8FA3AE"), StrokeThickness = f ? 6 : 3, StrokeLineJoin = PenLineJoin.Round };
                tela.Children.Add(linha);
                var bola = new Ellipse { Width = f ? 22 : 14, Height = f ? 22 : 14, Fill = linha.Stroke, Stroke = Brushes.White, StrokeThickness = 3 };
                Canvas.SetLeft(bola, pontos[i].X - bola.Width / 2); Canvas.SetTop(bola, pontos[i].Y - bola.Height / 2); tela.Children.Add(bola);
                var ficha = Ficha(c, i, f); Canvas.SetLeft(ficha, fichas[i].X); Canvas.SetTop(ficha, fichas[i].Y); tela.Children.Add(ficha);
            }
            _palco.Children.Add(tela);
            _palco.Children.Add(Alcance());

            _aoBotao = (s, b) =>
            {
                if (b is Botao.Esq or Botao.Dir) MoverExtra(b == Botao.Dir ? _qualExtra | 1 : _qualExtra & ~1);
                else if (b is Botao.Cima or Botao.Baixo) MoverExtra(b == Botao.Baixo ? _qualExtra | 2 : _qualExtra & ~2);
                else if (b is Botao.A or Botao.Start) PedirBotao();
                else if (b == Botao.X) Normal();
                else if (b == Botao.Y) { if (_jogoId.Length > 0) { _soEste = !_soEste; MontarExtras(); } }
                else if (b is Botao.LB or Botao.RB) OutroControle();
                else if (b is Botao.B or Botao.Guia) SairDosExtras();
            };
        }

        void MoverExtra(int i) { if (i == _qualExtra || _aoBotao == null) return; _qualExtra = i; MontarExtras(); }
        void OutroControle() { if (_controles.Count < 2) return; _qualControle = (Math.Min(_qualControle, _controles.Count - 1) + 1) % _controles.Count; MontarExtras(); }

        static Button Invisivel(FrameworkElement dentro, string nome, Action ao)
        {
            var b = new Button { Content = dentro, Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) }, Focusable = false, Cursor = Cursors.Hand };
            AutomationProperties.SetName(b, nome);
            b.Click += (s, e) => ao();
            return b;
        }

        FrameworkElement Ficha(ControleExtra c, int i, bool foco)
        {
            var x = c.Extras[i]; var (alvo, origem) = ControlesExtras.Situacao(c, _jogoId, x.Id);
            var g = new Grid { Width = 400, Height = 200 };
            if (foco) g.Children.Add(new Border { CornerRadius = new CornerRadius(38), BorderThickness = new Thickness(8), BorderBrush = new SolidColorBrush(TomClaro), Margin = new Thickness(-10), Effect = new DropShadowEffect { Color = TomClaro, BlurRadius = 34, ShadowDepth = 0, Opacity = 0.9 } });
            g.Children.Add(new Border { CornerRadius = new CornerRadius(30), BorderThickness = new Thickness(3), BorderBrush = Brushes.White, Background = new LinearGradientBrush(Colors.White, _tema.Papel, 90), Effect = new DropShadowEffect { Color = _tema.Sombra, BlurRadius = 24, ShadowDepth = 5, Direction = 270, Opacity = 0.3 } });
            var d = new StackPanel { Margin = new Thickness(26, 18, 20, 14) };
            var alto = new TextBlock { FontSize = 25, Foreground = Suave };
            alto.Inlines.Add(new System.Windows.Documents.Run(x.Id) { FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Tom), FontSize = 32 });
            alto.Inlines.Add(new System.Windows.Documents.Run("   " + Lados[i]));
            d.Children.Add(alto);
            var l = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var bola = Bolinha(ControlesExtras.Rotulo(alvo), 70); if (alvo == "") bola.Background = Cor("#B4C1C8");
            l.Children.Add(bola);
            var t = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var desc = T(ControlesExtras.Descricao(alvo), 25, Escuro, FontWeights.SemiBold); desc.TextAlignment = TextAlignment.Left; desc.HorizontalAlignment = HorizontalAlignment.Left; t.Children.Add(desc);
            if (origem != "" || alvo is not ("" or "?")) { var s = T(origem == "" ? "do programa do controle" : origem == ControlesExtras.Emuladores ? "nos emuladores" : "só neste jogo", 21, origem == "" ? Suave : new SolidColorBrush(Tom), FontWeights.SemiBold); s.HorizontalAlignment = HorizontalAlignment.Left; t.Children.Add(s); }
            l.Children.Add(t);
            d.Children.Add(l);
            g.Children.Add(d);
            return Invisivel(g, $"{x.Id}: {ControlesExtras.Descricao(alvo)}", () => { if (_aoBotao == null) return; _qualExtra = i; MontarExtras(); PedirBotao(); });
        }

        /// <summary>"Em todos os emuladores" ou "só neste jogo" (botão Y).</summary>
        FrameworkElement Alcance()
        {
            var dentro = new StackPanel { Orientation = Orientation.Horizontal };
            bool tem = _jogoId.Length > 0;
            if (tem) dentro.Children.Add(Bolinha(AtalhosControle.Nome(Botao.Y), 38));
            var t = T(!tem ? "As mudanças valem só nos emuladores" : _soEste ? "Mudar: só neste jogo" : "Mudar: em todos os emuladores", 27, new SolidColorBrush(Tom), FontWeights.SemiBold);
            t.Margin = new Thickness(14, -2, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; dentro.Children.Add(t);
            var chapa = new Border { Background = Cor("#F2FFFFFF"), BorderBrush = new SolidColorBrush(TomClaro), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(29), Height = 58, Padding = new Thickness(8, 0, 26, 0), Child = dentro };
            var b = Invisivel(chapa, "Onde vale a mudança", () => _aoBotao?.Invoke(-1, Botao.Y));
            b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(0, 0, 0, 130);
            return b;
        }

        // ---------- trocar ----------
        const int EsperaMs = 8000;
        void PedirBotao()
        {
            var c = Atual; if (c == null) return;
            var x = c.Extras[_qualExtra];
            _aoBotao = null;
            var p = Veu(1060, 420);
            var bola = Bolinha(x.Id, 84); bola.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(bola);
            var t = T($"Aperte agora o botão que o {x.Id} deve imitar", 40, Escuro, FontWeights.SemiBold); t.Margin = new Thickness(0, 26, 0, 8); p.Children.Add(t);
            p.Children.Add(T("Para cancelar, é só esperar a barra acabar", 27, Suave, FontWeights.Normal));
            var barra = new Border { Width = 700, Height = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Tom), HorizontalAlignment = HorizontalAlignment.Left };
            p.Children.Add(new Border { Width = 700, Height = 14, CornerRadius = new CornerRadius(7), Background = Cor("#DCE6EB"), Margin = new Thickness(0, 30, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Child = barra });
            barra.BeginAnimation(WidthProperty, new DoubleAnimation(700, 0, TimeSpan.FromMilliseconds(EsperaMs)));
            var fim = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(EsperaMs) };
            fim.Tick += (s, e) => { fim.Stop(); if (_capturar == null || _encerrando) return; _capturar = null; MontarExtras(); };
            fim.Start();
            _capturar = nome => { fim.Stop(); _capturar = null; if (nome == null) MontarExtras(); else Mudar(nome); };
        }

        void Mudar(string alvo)
        {
            var c = Atual; var x = c.Extras[_qualExtra]; var jogo = _soEste ? _jogoId : ControlesExtras.Emuladores;
            if (ControlesExtras.Situacao(c, _jogoId, x.Id) == (alvo, jogo)) { MontarExtras(); return; }
            Trabalhar("Guardando…", () => { ControlesExtras.Definir(c, jogo, x.Id, alvo); return ""; }, false);
        }

        /// <summary>Tira a mudança que está valendo: volta a da outra opção (emuladores) ou a do programa do controle.</summary>
        void Normal()
        {
            var c = Atual; var x = c.Extras[_qualExtra]; var origem = ControlesExtras.Situacao(c, _jogoId, x.Id).origem;
            if (origem != "") Trabalhar("Guardando…", () => { ControlesExtras.Definir(c, origem, x.Id, null); return ""; }, false);
        }

        /// <summary>Faz algo no controle fora da linha da tela. O texto devolvido (ou o erro) aparece até apertar A.</summary>
        void Trabalhar(string aviso, Func<string> f, bool reler)
        {
            if (_gravando) return;
            _gravando = true; _aoBotao = null;
            Veu(820, 240).Children.Add(T(aviso, 40, Escuro, FontWeights.SemiBold));
            Task.Run(async () =>
            {
                string fim;
                try { fim = f(); }
                catch (Exception ex) { Log.Warn("Controles: " + ex.Message); fim = "Não consegui gravar no controle.\nConfira se ele está ligado e perto do receptor, e tente de novo."; reler = true; }
                _gravando = false;
                if (reler) await Reler();
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_encerrando) return;
                    if (fim.Length == 0) { MontarExtras(); return; }
                    var q = Veu(1160, 420); q.Children.Add(T(fim, 36, Escuro, FontWeights.SemiBold));
                    var ok = Comando(AtalhosControle.Nome(Botao.A), "Entendi", () => _aoBotao?.Invoke(-1, Botao.A)); ok.HorizontalAlignment = HorizontalAlignment.Center; ok.Margin = new Thickness(0, 36, 0, 0); q.Children.Add(ok);
                    _aoBotao = (s, b) => { if (b is Botao.A or Botao.B or Botao.Start) AbrirDeNovo(); };
                }));
            });
        }
        void AbrirDeNovo() { _controles = new(); AbrirExtras(); }

        /// <summary>Aviso por cima de tudo.</summary>
        StackPanel Veu(double w, double h)
        {
            var veu = new Grid { Background = Cor("#8CFFFFFF") };
            var chapa = Chapa(w, h); chapa.Margin = new Thickness(0); chapa.Background = Brushes.White;
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(50, 0, 50, 0) };
            chapa.Child = p; veu.Children.Add(chapa); _palco.Children.Add(veu);
            return p;
        }

        void Recado(string titulo, string texto)
        {
            var chapa = Chapa(1240, 460);
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(60, 0, 60, 0) };
            p.Children.Add(T(titulo, 42, Escuro, FontWeights.SemiBold));
            var t = T(texto, 29, Suave, FontWeights.Normal); t.Margin = new Thickness(0, 24, 0, 0); p.Children.Add(t);
            chapa.Child = p; _palco.Children.Add(chapa);
        }

        void SemControle()
        {
            Limpar();
            Faixas("Botões extras", "", Comando(Botao.A, "Procurar de novo"), Comando(Botao.B, _soExtras ? "Sair" : "Voltar"));
            _palco.Children.Add(CantoBateria());
            bool primeiro = _baterias.Any(b => b.Nome == "8BitDo Ultimate");
            Recado(primeiro ? "O 8BitDo Ultimate ainda não dá para programar aqui" : "Nenhum controle com botões extras respondeu",
                primeiro ? "O da primeira geração só troca os botões pelo programa da 8BitDo.\nAqui funcionam o GameSir G7 Pro 8K e o 8BitDo Ultimate 2." :
                "Ligue o GameSir G7 Pro 8K ou o 8BitDo Ultimate 2 (receptor ou cabo, chave no X).\nPor Bluetooth, ou ligado no Switch, o controle não deixa o PC programar os botões.");
            _aoBotao = (s, b) => { if (b is Botao.A or Botao.Start) AbrirDeNovo(); else if (b is Botao.B or Botao.Guia) SairDosExtras(); };
        }
    }
}
