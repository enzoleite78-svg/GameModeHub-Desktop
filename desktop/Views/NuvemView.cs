// ======================================================================================================
//  ARQUIVO: Views/NuvemView.cs
//  Tela "Sincronizar na nuvem" da lateral (3.4.27): junta num lugar so tudo o que e de saves:
//    Jogos (NuvemJogosView, lista nativa do EmuSync) · Emuladores (EmuladoresView) · Saude (SaudeSavesView) ·
//    RetroArch (RetroArchView, 3.4.30) · Saves do Switch (SavesSwitchView, 3.4.41) · Saves do 3DS (Saves3dsView) · Saves do R4 (SavesR4View, 3.4.42, cartão do R4 pelo leitor do PC) · EmuSync (a pagina original dele, para login na nuvem e opcoes avancadas).
//  3.4.34: o motor (EmuSync) e instalado AQUI (Views/InstalarMotorView.cs), nao mais pela loja de addons: as abas que precisam dele mostram o cartao de instalar.
//  A tela toda some quando "Sincronizacoes" esta desligada em Geral -> Opcoes de instalacao (Services/RecursosService.cs).
//  Montada em codigo, dentro de PgNuvem (MainWindow.xaml). IrPara("nuvem:<aba>") abre direto numa aba. So na edicao Padrao.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed class NuvemView : Grid
    {
        private readonly Window _dono;
        private readonly Action<string> _irPara;
        private readonly Func<AddonPageView> _motor;
        private readonly ContentControl _conteudo = new() { Focusable = false };
        private readonly Dictionary<string, RadioButton> _abas = new();
        private readonly Dictionary<string, FrameworkElement> _telas = new();
        private readonly Explicacao _explica;
        private string _aba = "jogos";
        private bool _trocando;

        private static readonly (string id, string texto, string dica)[] Abas =
        {
            ("jogos", "☁  Jogos", "Os jogos que o EmuSync sincroniza: estado, sincronizar agora e automático"),
            ("emuladores", "🕹  Emuladores", "Acha as pastas de save dos emuladores deste PC e liga ao EmuSync"),
            ("saude", "🚦  Saúde", "Quais saves estão com pasta sumida, vazia ou em branco"),
            ("retroarch", "👾  RetroArch", "Saves do RetroArch do Switch (e do Deck ou de outro PC) guardados neste PC pela rede de casa"),
            ("savesswitch", "🔴  Saves do Switch", "Recebe os saves dos jogos do seu Switch pela rede de casa, guarda e coloca no Eden"),
            ("saves3ds", "🎮  Saves do 3DS", "Leva os backups do Checkpoint do 3DS para o emulador do PC e de volta"),
            ("savesr4", "💾  Saves do R4", "Copia os saves de DS e GBA do cartão R4 (pelo leitor de cartão do PC) e devolve quando precisar"),
            ("emusync", "🔄  EmuSync", "A tela original do EmuSync: conta da nuvem e opções avançadas"),
        };

        public NuvemView(Window dono, Action<string> irPara, Func<AddonPageView> motor)
        {
            _dono = dono; _irPara = irPara; _motor = motor;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topo = new StackPanel { Margin = new Thickness(34, 28, 34, 6) };
            var titulo = new TextBlock { Text = "Sincronizar dados na nuvem" }; titulo.SetResourceReference(StyleProperty, "Titulo");
            topo.Children.Add(titulo);
            var sub = new TextBlock { Text = "Seus saves de emuladores, do Switch, do 3DS e do R4 num lugar só, indo junto para o Steam Deck, o celular e os outros PCs.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) };
            sub.SetResourceReference(StyleProperty, "Sub");
            topo.Children.Add(sub);
            topo.Children.Add(_explica = new Explicacao("nuvem", "O que esta aba faz",
                "Ela guarda os saves dos seus jogos na sua nuvem (Google Drive, Dropbox ou OneDrive) e leva para os outros aparelhos. Você joga no PC, continua no Steam Deck, no celular ou no Switch.",
                "Quem faz o envio é o EmuSync, um programa livre que roda escondido aqui dentro. Cada aba cuida de uma parte: Jogos (a lista e o estado), Emuladores (achar as pastas), Saúde (avisos), RetroArch (Switch e Deck), Saves do Switch, Saves do 3DS, Saves do R4 (o cartão do R4 no leitor do PC) e EmuSync (a conta da nuvem).",
                "Para começar: instale o EmuSync, entre na sua conta na aba EmuSync e ligue os emuladores na aba Emuladores."));
            var barra = new WrapPanel();
            foreach (var (id, texto, dica) in Abas)
            {
                var rb = new RadioButton { Content = texto, GroupName = "abaNuvem", ToolTip = dica, Tag = id };
                rb.SetResourceReference(StyleProperty, "Segmento");
                rb.Checked += (s, e) => { if (!_trocando) Mostrar((string)((RadioButton)s).Tag); };
                _abas[id] = rb;
                barra.Children.Add(rb);
            }
            topo.Children.Add(barra);
            Children.Add(topo);

            SetRow(_conteudo, 1);
            Children.Add(_conteudo);
        }

        /// <summary>Chamado toda vez que a tela é aberta: atualiza a aba que está aberta.</summary>
        public void Atualizar() => Mostrar(_aba);

        /// <summary>Abre uma aba pelo nome (jogos, emuladores, saude, retroarch, savesswitch, saves3ds, savesr4, emusync).</summary>
        public void Abrir(string aba)
        {
            if (!_abas.ContainsKey(aba)) aba = "jogos";
            Mostrar(aba);
        }

        /// <summary>O addon EmuSync foi instalado, atualizado ou removido: a aba dele precisa ser montada de novo.</summary>
        public void AoMudarMotor()
        {
            if (InstalarMotorView.Baixando) return;   // o próprio cartão de instalar avisa quando terminar
            _telas.Remove("emusync");
            if (_aba == "emusync" && IsVisible) Mostrar("emusync");
        }

        private void Mostrar(string aba)
        {
            _aba = aba;
            _trocando = true;
            try { _abas[aba].IsChecked = true; } finally { _trocando = false; }

            _explica.Encolher(aba == "emusync" && RecursosService.MotorPronto);   // a página do EmuSync precisa do espaço

            // abas que não funcionam sem o motor: mostra o cartão de instalar (a não ser que outro EmuSync já esteja respondendo)
            if (aba is "jogos" or "emuladores" or "saude" or "emusync" && !RecursosService.MotorPronto && !_outroMotor)
            {
                _conteudo.Content = TelaInstalar();
                _ = ProcurarOutroMotor(aba);
                return;
            }
            if (aba == "emusync") { _conteudo.Content = (FrameworkElement)_motor?.Invoke() ?? TelaInstalar(); return; }

            if (!_telas.TryGetValue(aba, out var tela))
            {
                FrameworkElement v = aba switch
                {
                    "emuladores" => new EmuladoresView(_dono, _irPara),
                    "saude" => new SaudeSavesView(_irPara),
                    "savesswitch" => new SavesSwitchView(_dono),
                    "saves3ds" => new Saves3dsView(_dono, _irPara),
                    "savesr4" => new SavesR4View(_dono),
                    "retroarch" => new RetroArchView(_dono, _irPara),
                    _ => new NuvemJogosView(_dono, _irPara),
                };
                var pilha = new StackPanel { MaxWidth = 780, HorizontalAlignment = HorizontalAlignment.Left };
                pilha.Children.Add(v);
                tela = new ScrollViewer { Focusable = false, Content = pilha, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(34, 0, 34, 28), Tag = v };
                _telas[aba] = tela;
            }
            _conteudo.Content = tela;
            switch (tela.Tag)
            {
                case NuvemJogosView j: j.Atualizar(); break;
                case EmuladoresView e: e.Atualizar(); break;
                case SaudeSavesView s: s.Atualizar(); break;
                case SavesSwitchView w: w.Atualizar(); break;
                case Saves3dsView t: t.Atualizar(); break;
                case SavesR4View q: q.Atualizar(); break;
                case RetroArchView r: r.Atualizar(); break;
            }
        }

        private bool _outroMotor;
        private FrameworkElement _instalar;   // um só para todas as abas: trocar de aba não perde o progresso do download

        private FrameworkElement TelaInstalar()
        {
            if (_instalar != null) return _instalar;
            var v = new InstalarMotorView(() => { _instalar = null; Mostrar(_aba); }) { MaxWidth = 780, HorizontalAlignment = HorizontalAlignment.Left };
            return _instalar = new ScrollViewer { Focusable = false, Content = v, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(34, 6, 34, 28) };
        }

        /// <summary>O EmuSync original pode estar instalado no Windows: aí as abas funcionam sem baixar nada.</summary>
        private async Task ProcurarOutroMotor(string aba)
        {
            var porta = new Uri(NuvemService.Api).Port;
            if (!await Task.Run(() => ComponenteService.PortaAberta(porta))) return;
            _outroMotor = true;
            if (_aba == aba && aba != "emusync") Mostrar(aba);
        }
    }
}
