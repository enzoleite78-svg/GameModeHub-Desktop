// ======================================================================================================
//  ARQUIVO: Views/OpcoesInstalacaoView.cs
//  Bloco "OPCOES DE INSTALACAO" da tela Geral (3.4.34, so na Padrao): chave para ligar/desligar a Segunda Tela, com o espaco que ocupa. 3.4.45: no lugar das Sincronizacoes, um aviso de que elas foram para o app GameModeSync.
//  Antes de desligar mostra um aviso (AvisoWindow, em PecasTela.cs) com o que esta configurado, o que para, quanto espaco volta e o que NAO e apagado. O trabalho fica em Services/RecursosService.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed class OpcoesInstalacaoView : Border
    {
        readonly Window _dono;
        readonly Action<string> _irPara;
        readonly CheckBox _tela = Interruptor("Segunda Tela");
        readonly TextBlock _telaTam = Peca.Sub("", new Thickness(0, 4, 0, 0));
        bool _ocupado;

        static CheckBox Interruptor(string nome) { var c = Peca.Estilo(new CheckBox { Content = nome, FontWeight = FontWeights.SemiBold }, "Interruptor"); AutomationProperties.SetName(c, nome); return c; }

        public OpcoesInstalacaoView(Window dono, Action<string> irPara)
        {
            _dono = dono; _irPara = irPara;
            SetResourceReference(StyleProperty, "Card");
            var p = new StackPanel();
            p.Children.Add(Peca.Sub("Deixe ligado só o que você usa. O que está desligado some da lateral e não gasta memória.", new Thickness(0, 0, 0, 14)));
            p.Children.Add(_tela);
            p.Children.Add(Peca.Sub("📺  Jogos de Wii U e 3DS com duas telas: uma na TV e a outra no Switch (ou em outro monitor).", new Thickness(0, 6, 0, 0)));
            p.Children.Add(_telaTam);
            var div = new Border { Height = 1, Margin = new Thickness(0, 14, 0, 14) }; div.SetResourceReference(BackgroundProperty, "Surface2Brush");
            p.Children.Add(div);
            var sync = new TextBlock { Text = "☁  Saves e nuvem", FontWeight = FontWeights.SemiBold }; sync.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            p.Children.Add(sync);
            p.Children.Add(Peca.Sub("A sincronização de saves (3DS, Switch, RetroArch, cartão R4 e emuladores) agora é feita pelo GameModeSync, um app separado. O GameModeHub não mexe mais nos seus saves.", new Thickness(0, 6, 0, 0)));
            var link = new Button { Content = "Baixar o GameModeSync  ↗", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            link.SetResourceReference(StyleProperty, "BtnSecundario");
            link.Click += (s, e) => ProcessService.Abrir("https://github.com/enzoleite78-svg/GameModeSync/releases");
            p.Children.Add(link);
            Child = p;
            _tela.Click += async (s, e) => await Trocar(_tela, LigarTela, DesligarTela);
        }

        public async void Atualizar()
        {
            _tela.IsChecked = RecursosService.SegundaTelaLigada;
            var extra = await Task.Run(RecursosService.TamanhoPersonalizacao);
            _telaTam.Text = "Quase não ocupa espaço: 0,2 MB, que já fazem parte do programa" + (extra > 0 ? $", mais {RecursosService.Texto(extra)} da música e das imagens que você escolheu." : ".");
        }

        /// <summary>A chave só fica no lugar novo se a pessoa confirmar.</summary>
        async Task Trocar(CheckBox c, Action ligar, Func<Task> desligar)
        {
            if (_ocupado) { c.IsChecked = !(c.IsChecked == true); return; }
            _ocupado = true; c.IsEnabled = false;
            try { if (c.IsChecked == true) ligar(); else { c.IsChecked = true; await desligar(); } }
            catch (Exception ex) { Log.Error("Opções de instalação", ex); ToastWindow.Mostrar("Não deu certo", ex.Message, "⚠"); }
            finally { _ocupado = false; c.IsEnabled = true; Atualizar(); }
        }

        void LigarTela() { RecursosService.LigarSegundaTela(); _irPara("segundatela"); }

        async Task DesligarTela()
        {
            if (SegundaTelaService.EmUso) { ToastWindow.Mostrar("Feche o jogo primeiro", "A Segunda Tela está em uso agora.", "⚠"); return; }
            var c = ConfigService.Atual.SegundaTela;
            long extra = await Task.Run(RecursosService.TamanhoPersonalizacao);
            var agora = new List<string>();
            foreach (var e in SegundaTelaService.Emuladores.Where(e => e.Ativo)) agora.Add($"•  Pergunta quando um jogo abre no {e.Nome}");
            if (c.Escolhas.Count > 0) agora.Add($"•  {c.Escolhas.Count} {(c.Escolhas.Count == 1 ? "jogo com a escolha lembrada" : "jogos com a escolha lembrada")}");
            if (extra > 0) agora.Add($"•  Sua música e suas imagens ({RecursosService.Texto(extra)})");
            if (agora.Count == 0) agora.Add("•  Nada configurado no momento.");
            var (sim, apagar) = AvisoWindow.Perguntar(_dono, "Desligar a Segunda Tela?", "", new[]
            {
                ("Configurado agora", agora.ToArray()),
                ("O que vai acontecer", new[] { "•  A tela “Segunda Tela” sai da lateral e o app para de perguntar como jogar.", "•  Os jogos de Wii U e 3DS abrem direto, como sem o GameModeHub.", "•  Quase não libera espaço: esta parte tem só 0,2 MB e fica dentro do programa." }),
                ("O que NÃO é apagado", new[] { "•  Suas escolhas, os emuladores, os jogos e os saves. Ao ligar de novo, tudo volta como estava." }),
            }, extra > 0 ? $"Apagar também a música e as imagens que escolhi (libera {RecursosService.Texto(extra)})" : null, "", "Desligar");
            if (!sim) return;
            RecursosService.DesligarSegundaTela(apagar);
            ToastWindow.Mostrar("Segunda Tela desligada", "Ligue de novo em Geral → Opções de instalação.", "📺");
        }
    }
}
