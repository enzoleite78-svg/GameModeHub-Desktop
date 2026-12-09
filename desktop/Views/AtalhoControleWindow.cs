// ======================================================================================================
//  ARQUIVO: Views/AtalhoControleWindow.cs
//  Editor de um atalho do controle: grava a combinacao de botoes, escolhe a acao e o parametro (modo, tecla ou programa).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>NOVO 3.4.19: criar ou editar um atalho do controle (gravando pelo próprio controle ou clicando nos botões).</summary>
    public sealed class AtalhoControleWindow : Window
    {
        public AtalhoControle Resultado { get; private set; }

        private readonly AtalhoControle _original;
        private ushort _mascara, _gravada;
        private bool _gravando;
        private readonly Dictionary<Botao, Button> _chips = new();
        private readonly TextBlock _combo = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly Button _gravar = new() { Content = "🎮  Gravar pelo controle", HorizontalAlignment = HorizontalAlignment.Left };
        private readonly ComboBox _acao = new() { Height = 36 };
        private readonly ComboBox _modo = new() { Height = 36 };
        private readonly TextBox _tecla = new();
        private readonly TextBlock _programa = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        private readonly StackPanel _parametro = new();
        private readonly ComboBox _tempo = new() { Height = 36, Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly TextBlock _erro = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        private string _caminho = "";
        private Action<ushort> _ouvinte;

        private static readonly int[] Tempos = { 0, 500, 1000, 1500, 2000, 3500 };

        public AtalhoControleWindow(Window dono, AtalhoControle atalho)
        {
            _original = atalho;
            Owner = dono;
            Title = atalho == null ? "Novo atalho do controle" : "Editar atalho do controle";
            Width = 560; SizeToContent = SizeToContent.Height; MaxHeight = SystemParameters.WorkArea.Height - 20;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
            SetResourceReference(BackgroundProperty, "BgBrush");
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");
            SourceInitialized += (s, e) => ThemeService.AplicarBarraTitulo(this);

            var p = new StackPanel { Margin = new Thickness(24, 18, 24, 22) };

            p.Children.Add(Rotulo("1. QUAIS BOTÕES"));
            _combo.Margin = new Thickness(0, 0, 0, 10);
            p.Children.Add(_combo);
            var grade = new WrapPanel();
            foreach (var (botao, nome) in AtalhosControle.NomesDosBotoes)
            {
                var b = new Button { Content = nome, MinWidth = 58, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 6) };
                System.Windows.Automation.AutomationProperties.SetName(b, "Botão " + nome);
                var bt = botao;
                b.Click += (s, e) => { _mascara = (ushort)(_mascara ^ (ushort)bt); Atualizar(); };
                _chips[botao] = b;
                grade.Children.Add(b);
            }
            p.Children.Add(grade);
            Estilo(_gravar, "BtnSecundario"); _gravar.Margin = new Thickness(0, 4, 0, 0);
            _gravar.Click += (s, e) => Gravar();
            p.Children.Add(_gravar);

            p.Children.Add(Rotulo("2. O QUE FAZ"));
            _acao.ItemsSource = AtalhosControle.Acoes.Select(a => a.Nome).ToList();
            System.Windows.Automation.AutomationProperties.SetName(_acao, "Ação do atalho");
            _acao.SelectionChanged += (s, e) => MontarParametro();
            p.Children.Add(_acao);
            _parametro.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(_parametro);
            _modo.ItemsSource = ConfigService.Perfil.Modos.Select(m => m.Nome).ToList();

            p.Children.Add(Rotulo("3. COMO APERTAR"));
            _tempo.ItemsSource = Tempos.Select(t => t == 0 ? "Na hora" : $"Segurando {t / 1000.0:0.#} s").ToList();
            p.Children.Add(_tempo);

            _erro.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            p.Children.Add(_erro);
            var linha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var salvar = new Button { Content = "✔  Salvar atalho", IsDefault = true }; Estilo(salvar, "BtnPrimario");
            salvar.Click += (s, e) => Salvar();
            var cancelar = new Button { Content = "Cancelar", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) }; Estilo(cancelar, "BtnSecundario");
            linha.Children.Add(salvar); linha.Children.Add(cancelar);
            p.Children.Add(linha);
            Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            // valores
            _mascara = atalho?.Botoes ?? 0;
            _acao.SelectedIndex = Math.Max(0, Array.FindIndex(AtalhosControle.Acoes, a => a.Id == (atalho?.Acao ?? "teclado")));
            int ti = Array.IndexOf(Tempos, atalho?.SegurarMs ?? 0);
            _tempo.SelectedIndex = ti < 0 ? 0 : ti;
            var par = atalho?.Parametro ?? "";
            _modo.SelectedIndex = Math.Max(0, ConfigService.Perfil.Modos.FindIndex(m => m.Id == par));
            if (AtalhosControle.Acao(atalho?.Acao)?.Parametro == ParametroAtalho.Tecla) _tecla.Text = par;
            if (AtalhosControle.Acao(atalho?.Acao)?.Parametro == ParametroAtalho.Programa) _caminho = par;
            MontarParametro();
            Atualizar();

            _ouvinte = m => Dispatcher.BeginInvoke(new Action(() => AoApertar(m)));
            if (App.Controle != null) { App.Controle.BotoesMudaram += _ouvinte; App.Controle.Gravando = false; }
            // enquanto esta janela está aberta, os atalhos não disparam (senão "testar" os botões executaria ações)
            if (App.Controle != null) App.Controle.Gravando = true;
            Closed += (s, e) => { if (App.Controle != null) { App.Controle.BotoesMudaram -= _ouvinte; App.Controle.Gravando = false; } };
        }

        private ParametroAtalho TipoAtual => _acao.SelectedIndex >= 0 ? AtalhosControle.Acoes[_acao.SelectedIndex].Parametro : ParametroAtalho.Nenhum;

        private void MontarParametro()
        {
            _parametro.Children.Clear();
            switch (TipoAtual)
            {
                case ParametroAtalho.Modo:
                    _parametro.Children.Add(Sub("Qual modo:"));
                    _parametro.Children.Add(_modo);
                    break;
                case ParametroAtalho.Tecla:
                    _parametro.Children.Add(Sub("Escreva a tecla ou combinação. Exemplos: f5, enter, ctrl+shift+esc, win+g, alt+f4"));
                    _parametro.Children.Add(_tecla);
                    break;
                case ParametroAtalho.Programa:
                    var d = new DockPanel();
                    var escolher = new Button { Content = "Escolher programa…", Margin = new Thickness(0, 0, 10, 0) }; Estilo(escolher, "BtnSecundario");
                    escolher.Click += (s, e) =>
                    {
                        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Programas (*.exe;*.lnk)|*.exe;*.lnk", Title = "Escolha o programa" };
                        if (dlg.ShowDialog(this) == true) { _caminho = dlg.FileName; _programa.Text = _caminho; }
                    };
                    DockPanel.SetDock(escolher, Dock.Left);
                    d.Children.Add(escolher);
                    _programa.Text = _caminho.Length > 0 ? _caminho : "Nenhum programa escolhido";
                    d.Children.Add(_programa);
                    _parametro.Children.Add(d);
                    break;
            }
        }

        private void Gravar()
        {
            if (App.Controle == null || !App.Controle.Conectado) { _erro.Text = "Nenhum controle conectado. Você pode montar o atalho clicando nos botões acima."; return; }
            _erro.Text = "";
            _gravando = true; _gravada = 0;
            _gravar.Content = "Aperte os botões juntos e depois solte…";
        }

        private void AoApertar(ushort apertados)
        {
            if (!_gravando) return;
            if (apertados != 0)
            {
                _gravada |= apertados;
                _mascara = _gravada;
                Atualizar();
            }
            else if (_gravada != 0)
            {
                _gravando = false;
                _gravar.Content = "🎮  Gravar de novo";
            }
        }

        private void Atualizar()
        {
            _combo.Text = AtalhosControle.Texto(_mascara);
            foreach (var (botao, b) in _chips)
                Estilo(b, (_mascara & (ushort)botao) != 0 ? "BtnPrimario" : "BtnSecundario");
        }

        private void Salvar()
        {
            int tempo = Tempos[Math.Max(0, _tempo.SelectedIndex)];
            if (_mascara == 0) { _erro.Text = "Escolha pelo menos um botão."; return; }
            // um botão sozinho atrapalharia os jogos: só os “de menu”, e segurando
            int quantos = AtalhosControle.Botoes(_mascara).Count;
            bool deMenu = _mascara is (ushort)Botao.Guia or (ushort)Botao.Back or (ushort)Botao.Start or (ushort)Botao.L3 or (ushort)Botao.R3;
            if (quantos == 1 && !(deMenu && tempo >= 1000))
            { _erro.Text = AtalhosControle.Rotular("Um botão sozinho atrapalharia os jogos. Junte dois botões, ou use {Guia}, {Select}, {Start}, L3 ou R3 segurando pelo menos 1 s."); return; }

            var lista = AtalhosControle.Lista;
            var repetido = lista.FirstOrDefault(a => a != _original && a.Botoes == _mascara);
            if (repetido != null) { _erro.Text = $"{AtalhosControle.Texto(_mascara)} já é usado em: {AtalhosControle.Descricao(repetido)}."; return; }

            var acao = AtalhosControle.Acoes[Math.Max(0, _acao.SelectedIndex)];
            string parametro = "";
            switch (acao.Parametro)
            {
                case ParametroAtalho.Modo:
                    if (_modo.SelectedIndex < 0) { _erro.Text = "Escolha o modo."; return; }
                    parametro = ConfigService.Perfil.Modos[_modo.SelectedIndex].Id;
                    break;
                case ParametroAtalho.Tecla:
                    parametro = _tecla.Text.Trim().ToLowerInvariant();
                    if (!AtalhosControle.TeclaValida(parametro)) { _erro.Text = "Não reconheci essa tecla. Exemplos: f5, enter, ctrl+shift+esc."; return; }
                    break;
                case ParametroAtalho.Programa:
                    if (_caminho.Length == 0) { _erro.Text = "Escolha o programa."; return; }
                    parametro = _caminho;
                    break;
            }
            Resultado = new AtalhoControle { Botoes = _mascara, SegurarMs = tempo, Acao = acao.Id, Parametro = parametro, Ligado = _original?.Ligado ?? true };
            DialogResult = true;
        }

        private TextBlock Rotulo(string t) { var x = new TextBlock { Text = t }; x.SetResourceReference(StyleProperty, "Rotulo"); return x; }
        private TextBlock Sub(string t) { var x = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) }; x.SetResourceReference(StyleProperty, "Sub"); return x; }
        private static void Estilo(FrameworkElement e, string chave) => e.SetResourceReference(StyleProperty, chave);
    }
}
