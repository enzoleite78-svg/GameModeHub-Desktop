// ======================================================================================================
//  ARQUIVO: Views/CemuPadPainel.cs
//  Configuracao do addon "GamePad do Cemu": situacao (Cemu, Sunshine, monitor), controles, monitor do GamePad, papel de fundo, musica (MP3), icones, passo a passo do Moonlight e previa da tela.
//  As imagens e a musica sao COPIADAS para <dados>\gamepad-cemu: apagar ou mover o original nao estraga nada. O motor fica em Services/CemuPadService.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed class CemuPadPainel : StackPanel
    {
        readonly Window _dono;
        readonly StackPanel _situacao = new();
        readonly TextBlock _agora = Sub("", new Thickness(0, 10, 0, 0)), _dicaMonitor = Sub("", new Thickness(0, 6, 0, 0)), _dicaPerfis = Sub("", new Thickness(0, 6, 0, 0));
        readonly ComboBox _cbPro = Lista("Perfil do Pro Controller"), _cbPad = Lista("Perfil do GamePad"), _cbMonitor = Lista("Monitor do GamePad");
        bool _montando;
        static CemuPadConfig Cfg => ConfigService.Atual.CemuPad;
        sealed record Op(string Valor, string Texto) { public override string ToString() => Texto; }

        public CemuPadPainel(Window dono)
        {
            _dono = dono;
            MaxWidth = 780; HorizontalAlignment = HorizontalAlignment.Left;

            // ---- ligar + situação ----
            var c1 = new StackPanel();
            c1.Children.Add(Chave("Perguntar o controle quando um jogo abrir no Cemu", Cfg.Ativo, v => CemuPadService.DefinirAtivo(v), true));
            c1.Children.Add(Sub("O jogo fica pausado e todo o som do PC fica mudo (menos a sua música) até você escolher.", new Thickness(0, 6, 0, 10)));
            c1.Children.Add(_situacao);
            c1.Children.Add(_agora);
            var bts = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            bts.Children.Add(Botao("▶  Ver como fica", "BtnPrimario", Previa));
            bts.Children.Add(Botao("🔄  Conferir de novo", "BtnSecundario", Atualizar));
            c1.Children.Add(bts);
            Children.Add(Cartao(c1));

            // ---- controles ----
            Rotulo("CONTROLES DO CEMU");
            var c2 = new StackPanel();
            c2.Children.Add(Sub("São os perfis que você salvou no Cemu (Options → Input settings). O escolhido vale só durante o jogo; quando o Cemu fecha, o controle de antes volta.", new Thickness(0, 0, 0, 10)));
            c2.Children.Add(Linha("Pro Controller", _cbPro));
            c2.Children.Add(Linha("GamePad (Switch)", _cbPad));
            c2.Children.Add(_dicaPerfis);
            c2.Children.Add(Sub("O Cemu só troca de controle quando abre. Por isso, se precisar mudar algo, o jogo reabre sozinho logo depois da escolha (a tela de carregando cobre isso).", new Thickness(0, 6, 0, 0)));
            _cbPro.SelectionChanged += (s, e) => Salvar(() => Cfg.PerfilPro = Valor(_cbPro));
            _cbPad.SelectionChanged += (s, e) => Salvar(() => Cfg.PerfilGamepad = Valor(_cbPad));
            Children.Add(Cartao(c2));

            // ---- monitor ----
            Rotulo("MONITOR DO GAMEPAD");
            var c3 = new StackPanel();
            c3.Children.Add(Sub("A segunda tela do Cemu aparece neste monitor, em tela cheia, e o Moonlight leva essa imagem para o Switch. Se o modo TV apagou esse monitor, o app acende. Ele só precisa estar ligado no botão: muitos monitores somem do Windows quando desligados.", new Thickness(0, 0, 0, 10)));
            c3.Children.Add(Linha("Monitor", _cbMonitor));
            c3.Children.Add(_dicaMonitor);
            c3.Children.Add(Chave("Apagar de novo quando o jogo fechar (se estava apagado)", Cfg.ApagarMonitorDepois, v => Cfg.ApagarMonitorDepois = v));
            c3.Children.Add(Chave("Esperar eu apertar A no Switch antes de começar", Cfg.EsperarSwitch, v => Cfg.EsperarSwitch = v));
            c3.Children.Add(Sub("Deixe ligado: é assim que o app descobre qual controle é o Switch, mesmo com outro controle ligado no PC.", new Thickness(0, 2, 0, 0)));
            _cbMonitor.SelectionChanged += (s, e) => { if (_montando) return; Salvar(() => Cfg.Monitor = Valor(_cbMonitor)); Atualizar(); };
            Children.Add(Cartao(c3));

            // ---- aparência ----
            Rotulo("APARÊNCIA E MÚSICA");
            var c4 = new StackPanel();
            const string imagens = "Imagens (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg";
            c4.Children.Add(Arquivo("🖼  Papel de fundo", "Padrão (claro com bolhas)", imagens, "fundo", () => Cfg.Fundo, v => Cfg.Fundo = v));
            c4.Children.Add(Arquivo("🎵  Música (MP3)", "Sem música", "Música (*.mp3;*.wav;*.m4a)|*.mp3;*.wav;*.m4a", "musica", () => Cfg.Musica, v => Cfg.Musica = v));
            var vol = new Slider { Minimum = 0, Maximum = 100, Value = Cfg.Volume, Width = 260, VerticalAlignment = VerticalAlignment.Center, IsSnapToTickEnabled = true, TickFrequency = 5 };
            AutomationProperties.SetName(vol, "Volume da música");
            var volTxt = new TextBlock { Text = Cfg.Volume + "%", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            vol.ValueChanged += (s, e) => { Cfg.Volume = (int)vol.Value; volTxt.Text = Cfg.Volume + "%"; ConfigService.Salvar(); };
            var lv = new StackPanel { Orientation = Orientation.Horizontal }; lv.Children.Add(vol); lv.Children.Add(volTxt);
            c4.Children.Add(Linha("Volume da música", lv));
            c4.Children.Add(Arquivo("🎮  Ícone do Pro Controller", "Desenho do app", imagens, "icone-pro", () => Cfg.IconePro, v => Cfg.IconePro = v));
            c4.Children.Add(Arquivo("🎮  Ícone do GamePad", "Desenho do app", imagens, "icone-gamepad", () => Cfg.IconeGamepad, v => Cfg.IconeGamepad = v));
            c4.Children.Add(Sub("Para os ícones, um PNG com fundo transparente fica melhor.", new Thickness(0, 6, 0, 0)));
            Children.Add(Cartao(c4));

            // ---- moonlight ----
            Rotulo("MOONLIGHT E SUNSHINE (UMA VEZ SÓ)");
            var c5 = new StackPanel();
            foreach (var t in new[]
            {
                "1.  No PC, abra o Sunshine e entre em Configuration → Audio/Video. Em “Display Device Id”, coloque o monitor escolhido acima. A situação lá em cima mostra se está certo.",
                "2.  No Switch, abra o Moonlight e pareie com este PC (ele mostra um código; digite no Sunshine, em PIN).",
                "3.  No Moonlight, use o aplicativo “Desktop”. O “Steam Big Picture” abriria a Steam por cima do jogo.",
                "4.  No Cemu, em Options → Input settings, salve um perfil “Wii U GamePad” com o controle do Switch conectado (API XInput) e outro “Wii U Pro Controller”.",
            }) c5.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) });
            c5.Children.Add(Sub("Na hora de jogar: escolha GamePad, conecte o Moonlight no Switch e aperte A nele. Com o toque ligado no Moonlight, tocar na tela do Switch vale como tocar no GamePad.", new Thickness(0, 8, 0, 8)));
            var b5 = new WrapPanel();
            b5.Children.Add(Botao("Abrir o Sunshine no navegador  ↗", "BtnSecundario", () => ProcessService.Abrir("https://localhost:47990")));
            c5.Children.Add(b5);
            Children.Add(Cartao(c5));

            Children.Add(Sub("Desenhos feitos pelo GameModeHub. Wii U é marca da Nintendo, que não tem ligação com este app.", new Thickness(2, 0, 0, 10)));

            Action mudou = () => Dispatcher.BeginInvoke(new Action(() => _agora.Text = Agora()));
            Loaded += (s, e) => { CemuPadService.Mudou -= mudou; CemuPadService.Mudou += mudou; Atualizar(); };
            Unloaded += (s, e) => CemuPadService.Mudou -= mudou;
        }

        static string Agora() => !Cfg.Ativo ? "Desligado." : CemuPadService.Situacao.Length > 0 ? "Agora: " + CemuPadService.Situacao : "";

        async void Atualizar()
        {
            _agora.Text = Agora();
            var d = await Task.Run(() =>
            {
                var pasta = CemuPadService.PastaDoCemu();
                return (telas: DisplayService.Listar(), sun: SunshineInfo.Ler(), pasta, temCemu: File.Exists(Path.Combine(pasta, "settings.xml")),
                        perfis: CemuPadService.Perfis(), pro: CemuPadService.PerfilEscolhido(false), pad: CemuPadService.PerfilEscolhido(true), alvo: CemuPadService.MonitorAlvo());
            });
            _montando = true;
            try
            {
                var ops = new List<Op> { new("", "Achar sozinho") };
                ops.AddRange(d.perfis.Select(p => new Op(p.Nome, p.Nome + "   (" + (p.Tipo.Length > 0 ? p.Tipo : "?") + ")")));
                ops.Add(new("-", "Não trocar o controle"));
                Encher(_cbPro, ops, Cfg.PerfilPro); Encher(_cbPad, ops, Cfg.PerfilGamepad);
                var mon = new List<Op> { new("", "Achar sozinho (o que o Sunshine transmite)") };
                mon.AddRange(d.telas.Select(t => new Op(t.Path, t.Nome + (t.Principal ? " (principal)" : t.Ativa ? " (aceso)" : " (apagado)"))));
                if (Cfg.Monitor != "" && d.telas.All(t => t.Path != Cfg.Monitor)) mon.Add(new(Cfg.Monitor, "Monitor escolhido antes (desconectado agora)"));
                Encher(_cbMonitor, mon, Cfg.Monitor);
            }
            finally { _montando = false; }

            string Vai(PerfilCemu p, string quer) => quer == "-" ? "não troca" : p?.Nome ?? "nenhum perfil achado";
            _dicaPerfis.Text = "Vai usar:  Pro Controller → " + Vai(d.pro, Cfg.PerfilPro) + "   ·   GamePad → " + Vai(d.pad, Cfg.PerfilGamepad) + ".";
            var alvo = d.telas.FirstOrDefault(t => t.Path == d.alvo);
            _dicaMonitor.Text = alvo == null ? "⚠ Não achei um segundo monitor. Ligue um no PC." : "Vai usar: " + alvo.Nome + "." + (alvo.Principal ? "  ⚠ É a tela principal: o jogo e o GamePad ficariam na mesma tela." : "");

            _situacao.Children.Clear();
            Estado(d.temCemu, d.temCemu ? "Cemu encontrado" : "Cemu não encontrado: abra o Cemu uma vez com o GameModeHub ligado");
            Estado(d.sun.Aberto, d.sun.Aberto ? "Sunshine aberto" : d.sun.Instalado ? "Sunshine instalado, mas fechado" : "Sunshine não encontrado neste PC");
            if (d.sun.Monitor != "" && alvo != null)
                Estado(d.sun.Monitor == alvo.Nome, d.sun.Monitor == alvo.Nome ? "O Sunshine transmite o monitor certo (" + alvo.Nome + ")" : "O Sunshine transmite “" + d.sun.Monitor + "”, mas o GamePad vai para “" + alvo.Nome + "”. Deixe os dois iguais.");
            if (d.pro == null && Cfg.PerfilPro != "-") Estado(false, "Nenhum perfil de Pro Controller salvo no Cemu");
            if (d.pad == null && Cfg.PerfilGamepad != "-") Estado(false, "Nenhum perfil de GamePad salvo no Cemu");
        }

        void Estado(bool ok, string texto) => _situacao.Children.Add(new TextBlock { Text = (ok ? "✔  " : "⚠  ") + texto, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });

        /// <summary>Mostra a tela de verdade (com música e silêncio), sem mexer no Cemu nem nas telas.</summary>
        async void Previa()
        {
            var b = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(_dono).Handle).Bounds;
            var w = new CemuPadWindow("Prévia (nenhum jogo é pausado)", (b.X, b.Y, b.Width, b.Height), true);
            await Task.Run(SilencioService.Ligar);
            try
            {
                w.Abrir();
                var e = await w.EsperarEscolha();
                if (e == EscolhaCemu.Gamepad && Cfg.EsperarSwitch) await w.EsperarControle(() => "Prévia: aperte A ou Enter para terminar");
                else if (e != EscolhaCemu.SemMudar) { w.Carregar(e == EscolhaCemu.Pro ? "Preparando o Pro Controller…" : "Preparando o GamePad…"); await Task.Delay(1600); }
            }
            finally { w.Encerrar(); await Task.Run(SilencioService.Desligar); }
        }

        // ---------- peças ----------
        void Rotulo(string t) => Children.Add(Com(new TextBlock { Text = t }, "Rotulo"));
        void Salvar(Action a) { if (_montando) return; a(); ConfigService.Salvar(true); Atualizar(); }
        static string Valor(ComboBox c) => (c.SelectedItem as Op)?.Valor ?? "";
        static void Encher(ComboBox c, List<Op> ops, string atual) { c.ItemsSource = ops; c.SelectedItem = ops.FirstOrDefault(o => o.Valor == atual) ?? ops[0]; }
        static ComboBox Lista(string nome) { var c = new ComboBox { Width = 400, HorizontalAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(c, nome); return c; }

        static FrameworkElement Linha(string rotulo, FrameworkElement el)
        {
            var d = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            d.Children.Add(new TextBlock { Text = rotulo, Width = 190, VerticalAlignment = VerticalAlignment.Center });
            d.Children.Add(el);
            return d;
        }

        static CheckBox Chave(string texto, bool valor, Action<bool> aoMudar, bool forte = false)
        {
            var c = new CheckBox { Content = texto, IsChecked = valor, Margin = new Thickness(0, forte ? 0 : 10, 0, 0), FontWeight = forte ? FontWeights.SemiBold : FontWeights.Normal };
            c.SetResourceReference(StyleProperty, "Interruptor");
            AutomationProperties.SetName(c, texto);
            c.Click += (s, e) => { aoMudar(c.IsChecked == true); ConfigService.Salvar(true); };
            return c;
        }

        /// <summary>Linha com o nome do arquivo em uso e os botões Escolher / Voltar ao padrão.</summary>
        FrameworkElement Arquivo(string rotulo, string padrao, string filtro, string nomeInterno, Func<string> ler, Action<string> gravar)
        {
            var txt = Sub("", new Thickness(0)); txt.VerticalAlignment = VerticalAlignment.Center; txt.Width = 190; txt.TextTrimming = TextTrimming.CharacterEllipsis; txt.TextWrapping = TextWrapping.NoWrap;
            Button tirar = null;
            void Mostrar()
            {
                bool tem = ler() != "" && File.Exists(ler());
                txt.Text = tem ? "✔ Seu arquivo" : padrao;
                tirar.Visibility = tem ? Visibility.Visible : Visibility.Collapsed;
            }
            void Apagar() { try { foreach (var f in Directory.Exists(CemuPadService.Pasta) ? Directory.GetFiles(CemuPadService.Pasta, nomeInterno + "-*.*") : Array.Empty<string>()) File.Delete(f); } catch { } }
            var por = Botao("Escolher…", "BtnSecundario", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filtro, Title = rotulo };
                if (dlg.ShowDialog(_dono) != true) return;
                try
                {
                    Directory.CreateDirectory(CemuPadService.Pasta);
                    var destino = Path.Combine(CemuPadService.Pasta, nomeInterno + "-" + DateTime.Now.ToString("yyyyMMddHHmmss") + Path.GetExtension(dlg.FileName).ToLowerInvariant());
                    var tmp = Path.Combine(CemuPadService.Pasta, "novo.tmp");   // copia primeiro: se falhar, o antigo continua
                    File.Copy(dlg.FileName, tmp, true);
                    Apagar();
                    File.Move(tmp, destino, true);
                    gravar(destino); ConfigService.Salvar(true); Mostrar();
                }
                catch (Exception ex) { MessageBox.Show(_dono, "Não consegui usar esse arquivo:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning); }
            });
            AutomationProperties.SetName(por, "Escolher: " + rotulo);
            tirar = Botao("Voltar ao padrão", "BtnTexto", () => { gravar(""); Apagar(); ConfigService.Salvar(true); Mostrar(); });
            Mostrar();
            var l = new WrapPanel(); l.Children.Add(txt); l.Children.Add(por); l.Children.Add(tirar);
            return Linha(rotulo, l);
        }

        static T Com<T>(T el, string estilo) where T : FrameworkElement { el.SetResourceReference(StyleProperty, estilo); return el; }
        static Border Cartao(UIElement conteudo) => Com(new Border { Child = conteudo }, "Card");
        static TextBlock Sub(string texto, Thickness margem) => Com(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = margem }, "Sub");
        static Button Botao(string texto, string estilo, Action acao)
        {
            var b = Com(new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) }, estilo);
            b.Click += (s, e) => acao();
            return b;
        }
    }
}
