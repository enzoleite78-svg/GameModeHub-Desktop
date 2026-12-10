// ======================================================================================================
//  ARQUIVO: Views/ControleView.cs
//  Tela "Controle e atalhos": controle conectado, controle como mouse, estilo dos botoes, lista de atalhos (editar/restaurar de fabrica). Pagina montada por codigo (nao XAML).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>NOVO 3.4.19: modo mouse e a central de atalhos do controle (tela "Controle e atalhos").</summary>
    public sealed class ControleView : StackPanel
    {
        private readonly Window _dono;
        private readonly TextBlock _estadoMouse = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
        private readonly TextBlock _aoVivo = new() { TextWrapping = TextWrapping.Wrap };
        private readonly StackPanel _lista = new(), _nunca = new();
        private readonly ComboBox _modoPadrao = new() { Width = 260, Height = 36 };
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
        private Action<ushort> _ouvinte;
        private bool _montando = true;

        private static AppConfig C => ConfigService.Atual;

        public ControleView(Window dono)
        {
            _dono = dono;
            MontarEstilo();
            MontarMouse();
            MontarAtalhos();
            _timer.Tick += (s, e) => AtualizarEstado();
            Loaded += (s, e) => Ligar();
            Unloaded += (s, e) => Desligar();
            IsVisibleChanged += (s, e) => { if (IsVisible) Ligar(); else Desligar(); };
        }

        private void Ligar()
        {
            Desligar();
            _ouvinte = m => Dispatcher.BeginInvoke(new Action(() => _aoVivo.Text = m == 0 ? "Aperte botões no controle para ver aqui." : "Você está apertando: " + AtalhosControle.Texto(m)));
            if (App.Controle != null) App.Controle.BotoesMudaram += _ouvinte;
            _timer.Start();
        }

        private void Desligar()
        {
            if (_ouvinte != null && App.Controle != null) App.Controle.BotoesMudaram -= _ouvinte;
            _ouvinte = null;
            _timer.Stop();
        }

        /// <summary>Chamado toda vez que a tela é aberta.</summary>
        public void Atualizar()
        {
            _montando = true;
            var perfil = ConfigService.Perfil;
            _modoPadrao.ItemsSource = new[] { "Primeiro modo da lista" }.Concat(perfil.Modos.Select(m => m.Nome)).ToList();
            _modoPadrao.SelectedIndex = perfil.Modos.FindIndex(m => m.Id == perfil.ModoIdAtalhoPadrao) + 1;
            _montando = false;
            MontarLista();
            MontarNunca();
            AtualizarEstado();
            _aoVivo.Text = "Aperte botões no controle para ver aqui.";
        }

        private void AtualizarEstado()
        {
            var conectado = App.Controle?.Conectado == true;
            _estadoMouse.Text = !conectado ? "🎮 Nenhum controle conectado."
                : !C.ModoMouse ? "🖱 Modo mouse desligado."
                : "Agora: " + (ModoMouseService.Ativo ? "🖱 o controle é um mouse" : "🎮 controle normal") + " — " + ModoMouseService.Motivo + ".";
        }

        // ================= DESENHO DOS BOTÕES (só visual) =================
        private void MontarEstilo()
        {
            Children.Add(Rotulo("DESENHO DOS BOTÕES"));
            var p = new StackPanel();
            var linha = new WrapPanel();
            foreach (var (id, nome) in new[] { (AtalhosControle.Xbox, "Xbox"), (AtalhosControle.PlayStation, "PlayStation"), (AtalhosControle.Nintendo, "Nintendo") })
            {
                var rb = new RadioButton { Content = nome, GroupName = "estilo-botoes", IsChecked = AtalhosControle.Estilo == id, MinWidth = 120 };
                rb.SetResourceReference(StyleProperty, "Segmento");
                var escolha = id;
                rb.Checked += (s, e) =>
                {
                    C.EstiloBotoes = escolha;
                    ConfigService.Salvar(true);
                    // refaz a tela com os nomes novos
                    if (Parent is ContentControl dono)
                        Dispatcher.BeginInvoke(new Action(() => { var nova = new ControleView(_dono); dono.Content = nova; nova.Atualizar(); }));
                };
                linha.Children.Add(rb);
            }
            p.Children.Add(linha);
            var amostra = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var b in new[] { Services.Botao.A, Services.Botao.B, Services.Botao.X, Services.Botao.Y, Services.Botao.LB, Services.Botao.RB, Services.Botao.Back, Services.Botao.Start })
            { var chip = ChipBotao(b); chip.Margin = new Thickness(0, 0, 6, 6); amostra.Children.Add(chip); }
            p.Children.Add(amostra);
            p.Children.Add(Sub("Muda só os nomes que aparecem no app; os atalhos continuam nos mesmos lugares do controle. O app lê controles no padrão Xbox: um controle PlayStation ou Nintendo precisa aparecer como Xbox (pela Steam ou por programas como o DS4Windows).", new Thickness(0, 6, 0, 0)));
            Children.Add(Cartao(p));
        }

        private static Border ChipBotao(Botao botao)
        {
            var chip = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 3, 9, 3), BorderThickness = new Thickness(1), MinWidth = 30 };
            chip.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            chip.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            var texto = new TextBlock { Text = AtalhosControle.Nome(botao), FontWeight = FontWeights.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
            if (AtalhosControle.Estilo == AtalhosControle.PlayStation && botao is Services.Botao.A or Services.Botao.B or Services.Botao.X or Services.Botao.Y) texto.FontSize = 16;   // símbolos maiores
            if (AtalhosControle.Cor(botao) is { } cor) texto.Foreground = new System.Windows.Media.SolidColorBrush(ThemeService.CorDe(cor, System.Windows.Media.Colors.Gray));
            chip.Child = texto;
            return chip;
        }

        // ================= MODO MOUSE =================
        private void MontarMouse()
        {
            Children.Add(Rotulo("CONTROLE COMO MOUSE"));
            var p = new StackPanel();
            p.Children.Add(Chave("Usar o controle como mouse fora dos jogos", C.ModoMouse, v => { C.ModoMouse = v; }));
            var auto = Chave("Ligar sozinho quando precisar de mouse (área de trabalho, janelas, caixas de erro)", C.MouseAutomatico, v => { C.MouseAutomatico = v; });
            auto.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(auto);
            p.Children.Add(Sub("Em jogos, telas cheias, Big Picture e emuladores o controle continua normal. Select + Start (1 s) liga ou desliga na hora.".Replace("Select + Start", AtalhosControle.Rotular("{Select} + {Start}")), new Thickness(0, 8, 0, 0)));

            var vel = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var rot = new TextBlock { Text = "Velocidade do cursor", Width = 170, VerticalAlignment = VerticalAlignment.Center };
            var num = new TextBlock { Width = 30, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = C.MouseVelocidade.ToString() };
            DockPanel.SetDock(rot, Dock.Left); DockPanel.SetDock(num, Dock.Right);
            var sl = new Slider { Minimum = 1, Maximum = 10, Value = C.MouseVelocidade, IsSnapToTickEnabled = true, TickFrequency = 1 };
            System.Windows.Automation.AutomationProperties.SetName(sl, "Velocidade do cursor");
            sl.ValueChanged += (s, e) => { C.MouseVelocidade = (int)sl.Value; num.Text = C.MouseVelocidade.ToString(); ConfigService.Salvar(); };
            vel.Children.Add(rot); vel.Children.Add(num); vel.Children.Add(sl);
            p.Children.Add(vel);

            _estadoMouse.Margin = new Thickness(0, 14, 0, 10);
            p.Children.Add(_estadoMouse);

            var guia = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 14, 10) };
            guia.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            var grade = new StackPanel();
            foreach (var (botao, faz) in new[]
            {
                ("Analógico esquerdo", "move o cursor"), ("{RT} / {LT} (segurando)", "cursor rápido / cursor preciso"),
                ("{A}", "clique (segure para arrastar)"), ("{X}", "botão direito"), ("{Y}", "Enter"), ("{B}", "Esc"),
                ("Analógico direito", "rola a página"), ("Direcional", "setas do teclado"), ("{Select} + {X}", "teclado na tela ({A} digita, {X} apaga, {B} fecha)")
            })
            {
                var d = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var a = new TextBlock { Text = AtalhosControle.Rotular(botao), Width = 190, FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(a, Dock.Left);
                d.Children.Add(a);
                var b = new TextBlock { Text = AtalhosControle.Rotular(faz), TextWrapping = TextWrapping.Wrap };
                b.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                d.Children.Add(b);
                grade.Children.Add(d);
            }
            guia.Child = grade;
            p.Children.Add(guia);

            var teclado = Botao("⌨  Abrir o teclado na tela", "BtnSecundario", () => TecladoVirtual.Alternar());
            teclado.HorizontalAlignment = HorizontalAlignment.Left; teclado.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(teclado);

            p.Children.Add(Sub("Nunca virar mouse nestes programas (para um jogo ou emulador em janela):", new Thickness(0, 14, 0, 4)));
            p.Children.Add(_nunca);
            var add = Botao("➕  Adicionar programa", "BtnSecundario", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Programas (*.exe)|*.exe", Title = "Em qual programa o controle nunca deve virar mouse?" };
                if (dlg.ShowDialog(_dono) != true) return;
                var nome = Path.GetFileNameWithoutExtension(dlg.FileName);
                if (!C.MouseNunca.Contains(nome, StringComparer.OrdinalIgnoreCase)) C.MouseNunca = C.MouseNunca.Append(nome).ToList();
                ConfigService.Salvar(true);
                MontarNunca();
            });
            add.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(add);
            p.Children.Add(Sub("Se o cursor andar rápido demais ou pular, a Steam também está usando o controle como mouse: em Steam → Configurações → Controle, desligue a configuração de área de trabalho. Janelas abertas “como administrador” só aceitam o controle se o " + AppInfo.Nome + " também estiver como administrador.", new Thickness(0, 12, 0, 0)));
            Children.Add(Cartao(p));
        }

        private void MontarNunca()
        {
            _nunca.Children.Clear();
            if (C.MouseNunca.Count == 0) { _nunca.Children.Add(Sub("Nenhum.", new Thickness(0, 0, 0, 6))); return; }
            foreach (var nome in C.MouseNunca.ToList())
            {
                var d = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var x = Botao("✕", "BtnIcone", () => { C.MouseNunca = C.MouseNunca.Where(n => n != nome).ToList(); ConfigService.Salvar(true); MontarNunca(); });
                x.ToolTip = "Tirar da lista";
                DockPanel.SetDock(x, Dock.Right);
                d.Children.Add(x);
                d.Children.Add(new TextBlock { Text = nome + ".exe", VerticalAlignment = VerticalAlignment.Center });
                _nunca.Children.Add(d);
            }
        }

        // ================= ATALHOS =================
        private void MontarAtalhos()
        {
            Children.Add(Rotulo("ATALHOS DO CONTROLE"));
            var p = new StackPanel();
            p.Children.Add(Chave("Atalhos do controle ligados (funcionam dentro do jogo)", C.CombosControle, v => { C.CombosControle = v; _lista.Opacity = v ? 1 : 0.45; }));
            _aoVivo.SetResourceReference(StyleProperty, "Sub");
            _aoVivo.Margin = new Thickness(0, 10, 0, 8);
            p.Children.Add(_aoVivo);
            _lista.Opacity = C.CombosControle ? 1 : 0.45;
            p.Children.Add(_lista);

            var botoes = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            botoes.Children.Add(Botao("➕  Novo atalho", "BtnPrimario", () => Editar(null)));
            botoes.Children.Add(Botao("↺  Voltar aos de fábrica", "BtnSecundario", () =>
            {
                if (MessageBox.Show(_dono, "Voltar todos os atalhos do controle aos de fábrica?\n\nOs atalhos que você criou serão apagados.", "" + AppInfo.Nome + "", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                AtalhosControle.RestaurarDeFabrica();
                MontarLista();
            }));
            p.Children.Add(botoes);

            var padrao = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var rot = new TextBlock { Text = "Qual é o “modo padrão”", Width = 190, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rot, Dock.Left);
            padrao.Children.Add(rot);
            _modoPadrao.HorizontalAlignment = HorizontalAlignment.Left;
            _modoPadrao.SelectionChanged += (s, e) =>
            {
                if (_montando || _modoPadrao.SelectedIndex < 0) return;
                var perfil = ConfigService.Perfil;
                perfil.ModoIdAtalhoPadrao = _modoPadrao.SelectedIndex == 0 ? "" : perfil.Modos[_modoPadrao.SelectedIndex - 1].Id;
                ConfigService.Salvar(true);
            };
            padrao.Children.Add(_modoPadrao);
            p.Children.Add(padrao);
            p.Children.Add(Sub("Nas telas do " + AppInfo.Nome + " e no Modo TV: direcional move, {A} confirma, {B} volta.".Replace("{A}", AtalhosControle.Nome(Services.Botao.A)).Replace("{B}", AtalhosControle.Nome(Services.Botao.B)), new Thickness(0, 12, 0, 0)));
            Children.Add(Cartao(p));
        }

        private void MontarLista()
        {
            _lista.Children.Clear();
            var itens = AtalhosControle.Lista;
            if (itens.Count == 0) { _lista.Children.Add(Sub("Nenhum atalho. Crie um ou volte aos de fábrica.", new Thickness(0))); return; }
            foreach (var a in itens.ToList())
            {
                var linha = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 0, 0, 6) };
                linha.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
                var d = new DockPanel();

                var acoes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(acoes, Dock.Right);
                var liga = new CheckBox { IsChecked = a.Ligado, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0), ToolTip = "Ligado" };
                liga.SetResourceReference(StyleProperty, "Interruptor");
                System.Windows.Automation.AutomationProperties.SetName(liga, "Ligar atalho: " + AtalhosControle.Descricao(a));
                var item = a;
                liga.Click += (s, e) => { item.Ligado = liga.IsChecked == true; ConfigService.Salvar(true); };
                acoes.Children.Add(liga);
                var editar = Botao("✎", "BtnIcone", () => Editar(item)); editar.ToolTip = "Editar"; editar.Margin = new Thickness(0);
                var apagar = Botao("🗑", "BtnIcone", () => { C.AtalhosControle = AtalhosControle.Lista.Where(x => x != item).ToList(); ConfigService.Salvar(true); MontarLista(); });
                apagar.ToolTip = "Apagar"; apagar.Margin = new Thickness(4, 0, 0, 0);
                acoes.Children.Add(editar); acoes.Children.Add(apagar);
                d.Children.Add(acoes);

                var texto = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var chips = new WrapPanel();
                var apertar = AtalhosControle.NomesDosBotoes.Where(n => (a.Botoes & (ushort)n.botao) != 0).Select(n => n.botao).ToList();
                for (int i = 0; i < apertar.Count; i++)
                {
                    if (i > 0) chips.Children.Add(new TextBlock { Text = "+", Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
                    chips.Children.Add(ChipBotao(apertar[i]));
                }
                var tempo = Sub("  " + AtalhosControle.TempoTexto(a.SegurarMs), new Thickness(6, 0, 0, 0));
                tempo.VerticalAlignment = VerticalAlignment.Center;
                chips.Children.Add(tempo);
                texto.Children.Add(chips);
                texto.Children.Add(new TextBlock { Text = AtalhosControle.Descricao(a), Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap });
                d.Children.Add(texto);
                linha.Child = d;
                _lista.Children.Add(linha);
            }
        }

        private void Editar(AtalhoControle atalho)
        {
            var w = new AtalhoControleWindow(_dono, atalho);
            if (w.ShowDialog() != true) return;
            var nova = AtalhosControle.Lista.ToList();   // cópia: o leitor do controle pode estar percorrendo a lista
            int i = atalho == null ? -1 : nova.IndexOf(atalho);
            if (i >= 0) nova[i] = w.Resultado; else nova.Add(w.Resultado);
            C.AtalhosControle = nova;
            ConfigService.Salvar(true);
            MontarLista();
        }

        // ================= peças =================
        private CheckBox Chave(string texto, bool valor, Action<bool> mudar)
        {
            var c = new CheckBox { Content = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap }, IsChecked = valor };
            c.SetResourceReference(StyleProperty, "Interruptor");
            System.Windows.Automation.AutomationProperties.SetName(c, texto);
            c.Click += (s, e) => { mudar(c.IsChecked == true); ConfigService.Salvar(true); AtualizarEstado(); };
            return c;
        }

        private static TextBlock Rotulo(string t) { var x = new TextBlock { Text = t }; x.SetResourceReference(StyleProperty, "Rotulo"); return x; }
        private static TextBlock Sub(string t, Thickness m) { var x = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = m }; x.SetResourceReference(StyleProperty, "Sub"); return x; }
        private static Border Cartao(UIElement c) { var b = new Border { Child = c }; b.SetResourceReference(StyleProperty, "Card"); return b; }
        private static Button Botao(string texto, string estilo, Action acao)
        {
            var b = new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) };
            b.SetResourceReference(StyleProperty, estilo);
            b.Click += (s, e) => acao();
            return b;
        }
    }
}
