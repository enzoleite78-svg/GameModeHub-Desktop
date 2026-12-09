// ======================================================================================================
//  ARQUIVO: Views/LimpezaPainel.cs
//  Painel do addon Limpeza: marcar opcoes, Analisar (so mede) e Limpar, com progresso.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>NOVO 4.8: tela do addon "Limpeza" (BleachBit por dentro do GameModeHub).</summary>
    public sealed class LimpezaPainel : StackPanel
    {
        readonly Window _dono;
        readonly Dictionary<string, CheckBox> _chaves = new();
        readonly Dictionary<string, TextBlock> _tamanhos = new();
        readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
        Button _analisar, _limpar, _parar;
        CancellationTokenSource _cts;

        public LimpezaPainel(Window dono)
        {
            _dono = dono;
            Margin = new Thickness(0, 6, 0, 0);
            Width = 760;
            Montar();
        }

        void Montar()
        {
            Children.Clear(); _chaves.Clear(); _tamanhos.Clear();
            if (!LimpezaService.Pronto) { MontarInstalar(); return; }

            var topo = new StackPanel();
            _status.SetResourceReference(StyleProperty, "Sub");
            _status.Text = "1º Analisar: mostra quanto dá para liberar, sem apagar nada.  2º Limpar: apaga o que estiver ligado. Feche os navegadores antes de limpar o cache deles.";
            topo.Children.Add(_status);
            var barra = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            _analisar = Botao("🔍  Analisar", "BtnPrimario", () => Rodar(false));
            _limpar = Botao("🧹  Limpar selecionados", "BtnSecundario", () => Rodar(true));
            _parar = Botao("Parar", "BtnTexto", () => _cts?.Cancel());
            _parar.Visibility = Visibility.Collapsed;
            barra.Children.Add(_analisar); barra.Children.Add(_limpar); barra.Children.Add(_parar);
            topo.Children.Add(barra);
            Children.Add(Cartao(topo));

            var salvas = ConfigService.Atual.LimpezaOpcoes;
            foreach (var grupo in LimpezaService.Opcoes.GroupBy(o => o.Grupo))
            {
                Children.Add(Com(new TextBlock { Text = grupo.Key.ToUpperInvariant() }, "Rotulo"));
                var lista = new StackPanel();
                foreach (var o in grupo)
                {
                    var linha = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
                    var tam = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0) };
                    DockPanel.SetDock(tam, Dock.Right);
                    linha.Children.Add(tam);
                    var texto = new StackPanel();
                    texto.Children.Add(new TextBlock { Text = o.Nome, TextWrapping = TextWrapping.Wrap });
                    if (o.Aviso.Length > 0) texto.Children.Add(Com(new TextBlock { Text = "⚠ " + o.Aviso, TextWrapping = TextWrapping.Wrap }, "Sub"));
                    var c = new CheckBox { Content = texto, IsChecked = salvas.TryGetValue(o.Id, out var v) ? v : o.Padrao };
                    c.SetResourceReference(StyleProperty, "Interruptor");
                    System.Windows.Automation.AutomationProperties.SetName(c, o.Nome);
                    var id = o.Id;
                    c.Click += (s, e) => { ConfigService.Atual.LimpezaOpcoes[id] = c.IsChecked == true; ConfigService.Salvar(); };
                    linha.Children.Add(c);
                    lista.Children.Add(linha);
                    _chaves[o.Id] = c; _tamanhos[o.Id] = tam;
                }
                Children.Add(Cartao(lista));
            }
        }

        void MontarInstalar()
        {
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = "Falta baixar o BleachBit", FontSize = 16, FontWeight = FontWeights.SemiBold });
            p.Children.Add(Com(new TextBlock
            {
                Text = $"Programa de limpeza de código aberto (licença GPL-3.0). O GameModeHub baixa a versão portátil oficial {LimpezaService.Versao} do GitHub (cerca de {LimpezaService.TamanhoMB} MB), confere o arquivo e usa por dentro, sem instalar outro programa no PC.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 12)
            }, "Sub"));
            var andamento = Com(new TextBlock { TextWrapping = TextWrapping.Wrap }, "Sub");
            Button baixar = null;
            baixar = Botao("⬇  Baixar e usar", "BtnPrimario", async () =>
            {
                baixar.IsEnabled = false;
                andamento.Text = "Baixando…";
                try
                {
                    await LimpezaService.BaixarAsync(new Progress<int>(pc => andamento.Text = $"Baixando… {pc}%"), CancellationToken.None);
                    Montar();
                }
                catch (Exception ex) { andamento.Text = "Não deu certo: " + ex.Message; baixar.IsEnabled = true; }
            });
            baixar.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(baixar);
            p.Children.Add(andamento);
            Children.Add(Cartao(p));
        }

        async void Rodar(bool limpar)
        {
            if (_cts != null) return;
            var escolhidas = LimpezaService.Opcoes.Where(o => _chaves[o.Id].IsChecked == true).ToList();
            if (escolhidas.Count == 0) { ToastWindow.Mostrar("Nada marcado", "Ligue a chavinha do que você quer limpar.", "ℹ"); return; }
            if (limpar)
            {
                var avisos = escolhidas.Where(o => o.Aviso.Length > 0).Select(o => "• " + o.Nome + ": " + o.Aviso).ToList();
                var texto = $"Apagar os arquivos de {escolhidas.Count} item(ns) marcados?\n\nIsso não pode ser desfeito."
                    + (avisos.Count > 0 ? "\n\nATENÇÃO:\n" + string.Join("\n", avisos) : "");
                if (MessageBox.Show(_dono, texto, "GameModeHub — Limpeza", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            }

            _cts = new CancellationTokenSource();
            _analisar.IsEnabled = _limpar.IsEnabled = false;
            _parar.Visibility = Visibility.Visible;
            foreach (var t in _tamanhos.Values) t.Text = "";
            long total = 0; int falhas = 0, n = 0;
            try
            {
                foreach (var o in escolhidas)
                {
                    _status.Text = $"{(limpar ? "Limpando" : "Analisando")} {++n} de {escolhidas.Count}: {o.Nome}…";
                    try
                    {
                        var bytes = await LimpezaService.ExecutarAsync(o.Id, limpar, _cts.Token);
                        total += bytes;
                        _tamanhos[o.Id].Text = LimpezaService.Tamanho(bytes);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { falhas++; _tamanhos[o.Id].Text = "erro"; Log.Warn("Limpeza " + o.Id + ": " + ex.Message); }
                }
                _status.Text = (limpar ? "✔ Pronto: " + LimpezaService.Tamanho(total) + " liberados." : "Dá para liberar " + LimpezaService.Tamanho(total) + ". Nada foi apagado ainda.")
                    + (falhas > 0 ? $"  {falhas} item(ns) com erro." : "");
                if (limpar) ToastWindow.Mostrar("Limpeza concluída", LimpezaService.Tamanho(total) + " liberados", "🧹");
            }
            catch (OperationCanceledException) { _status.Text = "Parado."; }
            finally
            {
                _cts.Dispose(); _cts = null;
                _analisar.IsEnabled = _limpar.IsEnabled = true;
                _parar.Visibility = Visibility.Collapsed;
            }
        }

        static T Com<T>(T el, string estilo) where T : FrameworkElement { el.SetResourceReference(StyleProperty, estilo); return el; }

        static Border Cartao(UIElement conteudo) => Com(new Border { Child = conteudo }, "Card");

        static Button Botao(string texto, string estilo, Action acao)
        {
            var b = Com(new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) }, estilo);
            b.Click += (s, e) => acao();
            return b;
        }
    }
}
