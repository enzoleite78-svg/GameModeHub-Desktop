// ======================================================================================================
//  ARQUIVO: Views/HdrJogosView.cs
//  Tela "HDR nos jogos": lista dos jogos achados com interruptor de HDR por jogo e pastas extras.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>NOVO 4.8: tela "HDR nos jogos".</summary>
    public sealed class HdrJogosView : StackPanel
    {
        readonly Window _dono;
        readonly TextBlock _estado = new() { TextWrapping = TextWrapping.Wrap };
        readonly TextBlock _contagem = new() { TextWrapping = TextWrapping.Wrap };
        readonly StackPanel _lista = new(), _pastas = new();
        readonly TextBox _busca = new() { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        List<JogoInstalado> _jogos = new();
        bool _carregando;

        public HdrJogosView(Window dono)
        {
            _dono = dono;
            MaxWidth = 780; HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(Com(new TextBlock { Text = "HDR nos jogos" }, "Titulo"));
            Children.Add(Sub("O HDR do Windows liga sozinho quando um jogo marcado abre e desliga quando ele fecha. Funciona enquanto o " + AppInfo.Nome + " estiver aberto (ou na bandeja).", new Thickness(0, 4, 0, 14)));

            // ligar a função
            var cartao = new StackPanel();
            var chave = new CheckBox { Content = "Ligar o HDR automaticamente quando um jogo abrir", IsChecked = ConfigService.Atual.HdrJogos.Ativo, FontWeight = FontWeights.SemiBold };
            chave.SetResourceReference(StyleProperty, "Interruptor");
            chave.Click += (s, e) => { HdrJogosService.DefinirAtivo(chave.IsChecked == true); AtualizarEstado(); };
            cartao.Children.Add(chave);
            _estado.SetResourceReference(StyleProperty, "Sub");
            _estado.Margin = new Thickness(0, 8, 0, 0);
            cartao.Children.Add(_estado);
            cartao.Children.Add(Sub("Dica: com o HDR ligado, o “HDR automático” do próprio Windows melhora jogos que não têm HDR. Se um jogo ficar com as cores lavadas, desligue a chavinha dele aqui. Se o jogo não perceber o HDR na primeira vez, feche e abra o jogo.", new Thickness(0, 8, 0, 0)));
            var win = Botao("⚙  Configurações de tela do Windows", "BtnTexto", () => ProcessService.Abrir("ms-settings:display"));
            win.Margin = new Thickness(-6, 6, 0, 0); win.HorizontalAlignment = HorizontalAlignment.Left;
            cartao.Children.Add(win);
            Children.Add(Cartao(cartao));

            // pastas
            Children.Add(Com(new TextBlock { Text = "ONDE PROCURAR" }, "Rotulo"));
            var onde = new StackPanel();
            onde.Children.Add(Sub("Steam (em todos os HDs/SSDs), Epic Games e GOG são achados sozinhos. Se faltar algum jogo, adicione a pasta onde ele está.", new Thickness(0, 0, 0, 8)));
            onde.Children.Add(_pastas);
            var botoes = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            botoes.Children.Add(Botao("📂  Adicionar pasta de jogos", "BtnSecundario", AdicionarPasta));
            botoes.Children.Add(Botao("🔄  Procurar de novo", "BtnSecundario", () => Carregar(true)));
            onde.Children.Add(botoes);
            Children.Add(Cartao(onde));

            // jogos
            Children.Add(Com(new TextBlock { Text = "SEUS JOGOS" }, "Rotulo"));
            var jogos = new StackPanel();
            _contagem.SetResourceReference(StyleProperty, "Sub");
            jogos.Children.Add(_contagem);
            var linha = new WrapPanel { Margin = new Thickness(0, 8, 0, 10) };
            _busca.Margin = new Thickness(0, 0, 8, 0);
            _busca.ToolTip = "Procurar um jogo pelo nome";
            System.Windows.Automation.AutomationProperties.SetName(_busca, "Procurar jogo");
            _busca.TextChanged += (s, e) => MontarLista();
            linha.Children.Add(_busca);
            linha.Children.Add(Botao("Marcar todos", "BtnSecundario", () => MarcarTodos(true)));
            linha.Children.Add(Botao("Desmarcar todos", "BtnSecundario", () => MarcarTodos(false)));
            jogos.Children.Add(linha);
            jogos.Children.Add(_lista);
            Children.Add(Cartao(jogos));

            Action mudou = () => Dispatcher.BeginInvoke(new Action(AtualizarEstado));
            Loaded += (s, e) => { HdrJogosService.Mudou -= mudou; HdrJogosService.Mudou += mudou; };
            Unloaded += (s, e) => HdrJogosService.Mudou -= mudou;
        }

        /// <summary>Chamado toda vez que a tela é aberta.</summary>
        public void Atualizar()
        {
            AtualizarEstado();
            MontarPastas();
            Carregar(false);
        }

        async void Carregar(bool forcar)
        {
            if (_carregando) return;
            _carregando = true;
            _contagem.Text = "Procurando jogos…";
            try
            {
                _jogos = await Task.Run(() => HdrJogosService.Jogos(forcar));
                MontarLista();
            }
            catch (Exception ex) { _contagem.Text = "Não consegui procurar: " + ex.Message; }
            finally { _carregando = false; }
        }

        async void AtualizarEstado()
        {
            bool suporta = await Task.Run(() => DisplayService.AlgumaAtivaSuportaHdr());
            var atual = HdrJogosService.JogoAtual;
            _estado.Text = (suporta ? "✔ Há uma tela com HDR conectada." : "⚠ Nenhuma tela acesa informa suporte a HDR agora. Ligue o monitor/TV com HDR (e o HDR no menu dele).")
                + (atual.Length > 0 ? "  Jogo aberto agora: " + atual + "." : "");
        }

        void MontarPastas()
        {
            _pastas.Children.Clear();
            foreach (var p in ConfigService.Atual.HdrJogos.Pastas.ToList())
            {
                var d = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var x = Botao("✕", "BtnIcone", () => { ConfigService.Atual.HdrJogos.Pastas.Remove(p); ConfigService.Salvar(true); MontarPastas(); Carregar(true); });
                x.ToolTip = "Tirar esta pasta"; x.Margin = new Thickness(6, 0, 0, 0);
                DockPanel.SetDock(x, Dock.Right);
                d.Children.Add(x);
                d.Children.Add(new TextBlock { Text = "📁  " + p, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                _pastas.Children.Add(d);
            }
        }

        void AdicionarPasta()
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Escolha a pasta da Steam, da Epic Games, do GOG ou onde estão seus jogos" };
            if (dlg.ShowDialog(_dono) != true) return;
            if (!HdrJogosService.PastaSegura(dlg.FolderName))
            {
                ToastWindow.Mostrar("Pasta grande demais", "Escolha a pasta onde os jogos estão, não o disco inteiro ou uma pasta do Windows.", "⚠");
                return;
            }
            var lista = ConfigService.Atual.HdrJogos.Pastas;
            if (!lista.Contains(dlg.FolderName, StringComparer.OrdinalIgnoreCase)) lista.Add(dlg.FolderName);
            ConfigService.Salvar(true);
            MontarPastas();
            Carregar(true);
        }

        IEnumerable<JogoInstalado> Filtrados() =>
            _jogos.Where(j => j.Nome.Contains(_busca.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));

        void MarcarTodos(bool ligar)
        {
            foreach (var j in Filtrados()) ConfigService.Atual.HdrJogos.Jogos[j.Id] = ligar;
            ConfigService.Salvar(true);
            MontarLista();
        }

        void MontarLista()
        {
            _lista.Children.Clear();
            var itens = Filtrados().ToList();
            _contagem.Text = _jogos.Count == 0
                ? "Nenhum jogo achado. Use “Adicionar pasta de jogos”."
                : $"{_jogos.Count} jogo(s) · {_jogos.Count(j => HdrJogosService.Marcado(j.Id))} com HDR automático. Desligue a chavinha dos que não devem usar HDR.";
            foreach (var j in itens)
            {
                var texto = new StackPanel();
                texto.Children.Add(new TextBlock { Text = j.Nome, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var detalhe = Sub((j.Loja == "Pasta" ? "Pasta escolhida" : j.Loja) + "  ·  " + j.Pasta, new Thickness(0));
                detalhe.TextWrapping = TextWrapping.NoWrap; detalhe.TextTrimming = TextTrimming.CharacterEllipsis; detalhe.MaxWidth = 620;
                texto.Children.Add(detalhe);
                var c = new CheckBox { Content = texto, IsChecked = HdrJogosService.Marcado(j.Id), Margin = new Thickness(0, 5, 0, 5) };
                c.SetResourceReference(StyleProperty, "Interruptor");
                System.Windows.Automation.AutomationProperties.SetName(c, j.Nome);
                var id = j.Id;
                c.Click += (s, e) => HdrJogosService.Marcar(id, c.IsChecked == true);
                _lista.Children.Add(c);
            }
        }

        static T Com<T>(T el, string estilo) where T : FrameworkElement { el.SetResourceReference(StyleProperty, estilo); return el; }

        static Border Cartao(UIElement conteudo) => Com(new Border { Child = conteudo }, "Card");

        static TextBlock Sub(string texto, Thickness margem) =>
            Com(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = margem }, "Sub");

        static Button Botao(string texto, string estilo, Action acao)
        {
            var b = Com(new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) }, estilo);
            b.Click += (s, e) => acao();
            return b;
        }
    }
}
