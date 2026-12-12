// ======================================================================================================
//  ARQUIVO: Views/OpcoesInstalacaoView.cs
//  Bloco "OPCOES DE INSTALACAO" da tela Geral (3.4.34, so na Padrao): chaves para ligar/desligar as Sincronizacoes e a Segunda Tela, com o espaco que cada uma ocupa.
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
        readonly CheckBox _nuvem = Interruptor("Sincronizações"), _tela = Interruptor("Segunda Tela");
        readonly TextBlock _nuvemTam = Peca.Sub("", new Thickness(0, 4, 0, 0)), _telaTam = Peca.Sub("", new Thickness(0, 4, 0, 0));
        bool _ocupado;

        static CheckBox Interruptor(string nome) { var c = Peca.Estilo(new CheckBox { Content = nome, FontWeight = FontWeights.SemiBold }, "Interruptor"); AutomationProperties.SetName(c, nome); return c; }

        public OpcoesInstalacaoView(Window dono, Action<string> irPara)
        {
            _dono = dono; _irPara = irPara;
            SetResourceReference(StyleProperty, "Card");
            var p = new StackPanel();
            p.Children.Add(Peca.Sub("Deixe ligado só o que você usa. O que está desligado some da lateral e não gasta memória.", new Thickness(0, 0, 0, 14)));
            p.Children.Add(_nuvem);
            p.Children.Add(Peca.Sub("☁  Leva os saves dos emuladores, do RetroArch e do 3DS para a nuvem e para os outros aparelhos.", new Thickness(0, 6, 0, 0)));
            p.Children.Add(_nuvemTam);
            var div = new Border { Height = 1, Margin = new Thickness(0, 14, 0, 14) }; div.SetResourceReference(BackgroundProperty, "Surface2Brush");
            p.Children.Add(div);
            p.Children.Add(_tela);
            p.Children.Add(Peca.Sub("📺  Jogos de Wii U e 3DS com duas telas: uma na TV e a outra no Switch (ou em outro monitor).", new Thickness(0, 6, 0, 0)));
            p.Children.Add(_telaTam);
            Child = p;
            _nuvem.Click += async (s, e) => await Trocar(_nuvem, LigarNuvem, DesligarNuvem);
            _tela.Click += async (s, e) => await Trocar(_tela, LigarTela, DesligarTela);
        }

        public async void Atualizar()
        {
            _nuvem.IsChecked = RecursosService.NuvemLigada; _tela.IsChecked = RecursosService.SegundaTelaLigada;
            var (motor, extra) = await Task.Run(() => (RecursosService.LiberaNuvem(), RecursosService.TamanhoPersonalizacao()));
            _nuvemTam.Text = !RecursosService.NuvemLigada ? $"Desligada. Para usar de novo, o app baixa o motor (EmuSync): cerca de {RecursosService.MotorBaixarMB} MB."
                : motor > 0 ? $"Ocupa {RecursosService.Texto(motor)} no PC e cerca de {RecursosService.MotorMemoriaMB} MB de memória enquanto o app está aberto."
                : $"Ligada, mas o motor (EmuSync) ainda não foi baixado: cerca de {RecursosService.MotorBaixarMB} MB, dentro da aba.";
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

        void LigarNuvem() { RecursosService.LigarNuvem(); _irPara("nuvem:jogos"); }
        void LigarTela() { RecursosService.LigarSegundaTela(); _irPara("segundatela"); }

        async Task DesligarNuvem()
        {
            var r = await RecursosService.LerNuvem();
            var agora = new List<string>();
            if (r.Jogos > 0) agora.Add($"•  {r.Jogos} {(r.Jogos == 1 ? "jogo" : "jogos")} no EmuSync, {r.Automaticos} no automático");
            if (r.RetroArch) agora.Add("•  Servidor do RetroArch ligado" + (r.SavesRetroArch > 0 ? $" ({r.SavesRetroArch} arquivos guardados)" : ""));
            if (agora.Count == 0) agora.Add("•  Nada configurado no momento.");
            var acontece = new List<string> { "•  A tela “Sincronizar na nuvem” sai da lateral e os saves deste PC param de ir para a nuvem e de receber novidades.", "•  O Switch e o 3DS não conseguem mais enviar saves para este PC." };
            acontece.Add(r.Libera > 0 ? $"•  O motor baixado é apagado e libera {RecursosService.Texto(r.Libera)}. Para voltar, baixa de novo (cerca de {RecursosService.MotorBaixarMB} MB)." : "•  Não libera espaço: o motor do EmuSync não está baixado.");
            if (r.OutroEmuSync) acontece.Add("•  Existe outro EmuSync rodando neste PC. O app não mexe nele: ele continua sincronizando sozinho.");
            var (sim, login) = AvisoWindow.Perguntar(_dono, "Desligar as Sincronizações?", "", new[]
            {
                ("Configurado agora", agora.ToArray()),
                ("O que vai acontecer", acontece.ToArray()),
                ("O que NÃO é apagado", new[] { "•  Seus saves neste PC, os saves na nuvem, a lista de jogos e as cópias de segurança. Ao ligar de novo, tudo volta como estava." }),
            }, r.TemLogin ? "Apagar também o login da nuvem neste PC" : null, "Só marque se não for mais usar neste PC. Ao voltar, será preciso entrar na conta e escolher as pastas dos jogos de novo. Nenhum save é apagado.", "Desligar");
            if (!sim) return;
            var livre = await RecursosService.DesligarNuvem(login);
            ToastWindow.Mostrar("Sincronizações desligadas", livre > 0 ? "Liberou " + RecursosService.Texto(livre) + "." : "Ligue de novo quando quiser.", "☁");
        }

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
