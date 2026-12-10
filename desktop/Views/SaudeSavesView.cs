// ======================================================================================================
//  ARQUIVO: Views/SaudeSavesView.cs
//  Tela "Saude dos saves" da lateral (3.4.25): um semaforo por jogo do EmuSync (vermelho = problema, amarelo = atencao,
//  verde = tudo certo, cinza = nao esta neste PC). Montada em codigo; 3.4.27: e a aba Saude de Views/NuvemView.cs.
//  So mostra: a conferencia fica em Services/SaudeSavesService.cs e nada e alterado. So na edicao Padrao.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GameModeHub.Core;
using GameModeHub.Services;
using Nivel = GameModeHub.Services.SaudeSavesService.Nivel;

namespace GameModeHub.Views
{
    public sealed class SaudeSavesView : StackPanel
    {
        private readonly Action<string> _irPara;
        private bool _verificando;

        public SaudeSavesView(Action<string> irPara) => _irPara = irPara;

        /// <summary>Chamado toda vez que a tela é aberta e pelo botão "Verificar de novo".</summary>
        public async void Atualizar()
        {
            if (_verificando) return;
            _verificando = true;
            try
            {
                Children.Clear();
                Children.Add(Sub("Conferindo seus saves…", new Thickness(0, 16, 0, 0)));
                var jogos = await SaudeSavesService.VerificarAsync();
                Children.Clear();
                if (jogos == null) { MontarDesligado(); return; }

                int Quantos(Nivel n) => jogos.Count(j => j.Nivel == n);
                var resumo = new StackPanel();
                var problemas = Quantos(Nivel.Problema);
                resumo.Children.Add(new TextBlock
                {
                    Text = jogos.Count == 0 ? "Nenhum jogo cadastrado no EmuSync ainda."
                        : problemas == 0 ? "Nenhum problema encontrado."
                        : problemas == 1 ? "1 jogo precisa da sua atenção." : $"{problemas} jogos precisam da sua atenção.",
                    FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
                });
                resumo.Children.Add(Sub($"{Quantos(Nivel.Ok)} tudo certo · {Quantos(Nivel.Atencao)} para olhar · {problemas} com problema · {Quantos(Nivel.ForaDestePc)} fora deste PC", new Thickness(0, 4, 0, 10)));
                var botoes = new WrapPanel();
                botoes.Children.Add(Botao("↻  Verificar de novo", "BtnSecundario", Atualizar));
                resumo.Children.Add(botoes);
                resumo.Children.Add(Sub("Esta tela só olha. Ela não envia, não baixa e não apaga nada.", new Thickness(0, 4, 0, 0)));
                var cartaoResumo = Cartao(resumo); cartaoResumo.Margin = new Thickness(0, 16, 0, 0);
                Children.Add(cartaoResumo);

                if (jogos.Count == 0) return;
                var p = new StackPanel();
                foreach (var j in jogos) p.Children.Add(Linha(j));
                Children.Add(Rotulo("SEUS JOGOS"));
                Children.Add(Cartao(p));
            }
            catch (Exception ex)
            {
                Log.Error("Tela Saúde dos saves", ex);
                Children.Clear();
                Children.Add(Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0)));
            }
            finally { _verificando = false; }
        }

        private void MontarDesligado()
        {
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = "O EmuSync não está ligado.", FontWeight = FontWeights.SemiBold });
            p.Children.Add(Sub("Esta tela usa a lista de jogos do EmuSync. Instale o addon EmuSync (ou abra a aba dele) e volte aqui.", new Thickness(0, 4, 0, 10)));
            var botoes = new WrapPanel();
            botoes.Children.Add(Botao("🛒  Ir para Addons", "BtnSecundario", () => _irPara?.Invoke("addons")));
            botoes.Children.Add(Botao("↻  Tentar de novo", "BtnSecundario", Atualizar));
            p.Children.Add(botoes);
            var c = Cartao(p); c.Margin = new Thickness(0, 16, 0, 0);
            Children.Add(c);
        }

        private static UIElement Linha(SaudeSavesService.Jogo j)
        {
            var linha = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };

            var bolinha = new Ellipse
            {
                Width = 12, Height = 12, Margin = new Thickness(0, 4, 12, 0), VerticalAlignment = VerticalAlignment.Top,
                Fill = new SolidColorBrush(j.Nivel switch
                {
                    Nivel.Problema => Color.FromRgb(0xE5, 0x48, 0x4D),
                    Nivel.Atencao => Color.FromRgb(0xF5, 0xB3, 0x01),
                    Nivel.Ok => Color.FromRgb(0x30, 0xB8, 0x6A),
                    _ => Color.FromRgb(0x8B, 0x92, 0x9C)
                })
            };
            DockPanel.SetDock(bolinha, Dock.Left);
            linha.Children.Add(bolinha);

            if (!string.IsNullOrWhiteSpace(j.Pasta) && Directory.Exists(j.Pasta))
            {
                var abrir = Botao("📂", "BtnIcone", () =>
                {
                    try { Process.Start(new ProcessStartInfo(j.Pasta) { UseShellExecute = true }); }
                    catch (Exception ex) { Log.Warn("Não abriu a pasta: " + ex.Message); }
                });
                abrir.ToolTip = "Abrir a pasta do save"; abrir.Margin = new Thickness(8, 0, 0, 0); abrir.VerticalAlignment = VerticalAlignment.Top;
                DockPanel.SetDock(abrir, Dock.Right);
                linha.Children.Add(abrir);
            }

            var txt = new StackPanel();
            txt.Children.Add(new TextBlock { Text = j.Nome, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            txt.Children.Add(new TextBlock { Text = j.Situacao, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (j.Aviso.Length > 0)
                txt.Children.Add(new TextBlock { Text = "⚠ " + j.Aviso, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), FontWeight = FontWeights.SemiBold });
            if (j.Nivel != Nivel.ForaDestePc)
            {
                var det = (j.BytesNuvem > 0 ? $"na nuvem: {Tamanho(j.BytesNuvem)}" : "nada na nuvem")
                    + (j.UltimaSync is { } u ? $" · última sincronização em {u:dd/MM/yyyy HH:mm}" : "");
                txt.Children.Add(Sub(det, new Thickness(0, 2, 0, 0)));
                txt.Children.Add(Sub(j.Pasta, new Thickness(0, 2, 0, 0)));
            }
            linha.Children.Add(txt);
            return linha;
        }

        private static string Tamanho(long b) => b >= 1024 * 1024 ? $"{b / (1024.0 * 1024):0.#} MB" : b >= 1024 ? $"{b / 1024.0:0.#} KB" : $"{b} bytes";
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
