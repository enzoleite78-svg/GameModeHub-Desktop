// ======================================================================================================
//  ARQUIVO: Views/SegundaTelaView.cs
//  Tela "Segunda Tela" da lateral (3.4.34; na 3.4.33 era o addon "GamePad do Cemu"). Abas: Switch e monitor (situacao, teste, monitor, Moonlight) · Wii U (Cemu) · 3DS (Azahar) · Aparencia e musica.
//  As imagens e a musica sao COPIADAS para <dados>\gamepad-cemu: apagar ou mover o original nao estraga nada. O motor fica em Services/SegundaTelaService.cs.
//  Botoes no estilo dos menus da Nintendo: Views/EstiloNintendo.xaml (vale so nesta tela).
//  Aparece so com a chave "Segunda Tela" ligada em Geral -> Opcoes de instalacao. IrPara("segundatela") abre esta tela.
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
using static GameModeHub.Views.Peca;

namespace GameModeHub.Views
{
    public sealed class SegundaTelaView : Grid
    {
        readonly Window _dono;
        readonly ContentControl _conteudo = new() { Focusable = false };
        readonly Dictionary<string, (RadioButton botao, FrameworkElement tela)> _abas = new();
        string _aba = "conexao";
        bool _montando, _trocando;
        static SegundaTelaConfig Cfg => ConfigService.Atual.SegundaTela;
        sealed record Op(string Valor, string Texto) { public override string ToString() => Texto; }

        // partes que mudam sozinhas
        readonly TextBlock _agora = Sub("", new Thickness(0, 10, 0, 0)), _dicaMonitor = Sub("", new Thickness(0, 6, 0, 0)), _dicaPerfis = Sub("", new Thickness(0, 6, 0, 0)), _resultado = Sub("", new Thickness(0, 4, 0, 0));
        readonly StackPanel _sitConexao = new(), _sitWiiu = new(), _sit3ds = new(), _lembradosWiiu = new(), _lembrados3ds = new();
        readonly ComboBox _cbPro = Lista("Perfil do Pro Controller"), _cbPad = Lista("Perfil do GamePad"), _cbMonitor = Lista("Monitor da segunda tela"), _cbLayout = Lista("Telas na TV");

        public SegundaTelaView(Window dono)
        {
            _dono = dono;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Views/EstiloNintendo.xaml") });   // botões brancos e azuis só aqui
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var topo = new StackPanel { Margin = new Thickness(34, 28, 34, 6) };
            topo.Children.Add(Estilo(new TextBlock { Text = "Segunda Tela" }, "Titulo"));
            topo.Children.Add(Sub("Jogue Wii U e 3DS com duas telas: uma na TV e a outra no Switch.", new Thickness(0, 4, 0, 10)));
            topo.Children.Add(new Explicacao("segundatela", "O que esta aba faz",
                "O Wii U e o 3DS têm duas telas. Aqui a tela principal fica na TV e a segunda vai para o Switch (pelo Moonlight) ou para outro monitor.",
                "Quando um jogo abre no Cemu (Wii U) ou no Azahar (3DS), o app pausa o jogo e pergunta: jogar com uma tela ou com duas? Depois ele arruma o controle e as telas sozinho, e devolve tudo quando o jogo fecha.",
                "Para começar: confira a aba “Switch e monitor” e clique em “Testar conexão com o Switch”. O Nintendo DS vem numa próxima versão."));
            var barra = new WrapPanel();
            topo.Children.Add(barra);
            Children.Add(topo);
            SetRow(_conteudo, 1); Children.Add(_conteudo);

            void Aba(string id, string texto, StackPanel tela)
            {
                tela.MaxWidth = 780; tela.HorizontalAlignment = HorizontalAlignment.Left;
                var rolar = new ScrollViewer { Focusable = false, Content = tela, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(34, 6, 34, 28) };
                var rb = Estilo(new RadioButton { Content = texto, GroupName = "abaSegundaTela" }, "Segmento");
                rb.Checked += (s, e) => { if (!_trocando) Mostrar(id); };
                _abas[id] = (rb, rolar); barra.Children.Add(rb);
            }
            Aba("conexao", "📡  Switch e monitor", TelaConexao());
            Aba("wiiu", "🎮  Wii U", TelaWiiu());
            Aba("3ds", "🎮  3DS", Tela3ds());
            Aba("aparencia", "🎨  Aparência e música", TelaAparencia());

            _abas["3ds"].botao.Margin = new Thickness(3, 4, 9, 8); Vermelho(_abas["3ds"].botao); Vermelho((FrameworkElement)((ScrollViewer)_abas["3ds"].tela).Content);

            Action mudou = () => Dispatcher.BeginInvoke(new Action(() => { _agora.Text = Agora(); MontarLembrados(); }));
            Loaded += (s, e) => { SegundaTelaService.Mudou -= mudou; SegundaTelaService.Mudou += mudou; };
            Unloaded += (s, e) => SegundaTelaService.Mudou -= mudou;
        }

        /// <summary>O que é do 3DS fica vermelho, como o console.</summary>
        void Vermelho(FrameworkElement el) { foreach (var k in new[] { "NinAzul", "NinBaseAzul", "NinAnel", "AccentBrush" }) el.Resources[k] = Resources["Nin3ds" + k]; }

        /// <summary>Chamado toda vez que a tela é aberta.</summary>
        public void Atualizar() => Mostrar(_aba);

        void Mostrar(string aba)
        {
            _aba = aba;
            _trocando = true; try { _abas[aba].botao.IsChecked = true; } finally { _trocando = false; }
            _conteudo.Content = _abas[aba].tela;
            Conferir();
        }

        // ---------- abas ----------
        StackPanel TelaConexao()
        {
            var tela = new StackPanel();
            var c1 = new StackPanel();
            c1.Children.Add(Forte("Situação"));
            c1.Children.Add(_sitConexao);
            c1.Children.Add(_agora);
            var bts = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            Button testar = null;
            testar = Botao("📡  Testar conexão com o Switch", "BtnPrimario", async () =>
            {
                testar.IsEnabled = false; _resultado.Text = "Testando… siga o que aparece na tela.";
                try { _resultado.Text = await SegundaTelaService.TestarConexao(); }
                catch (Exception ex) { Log.Error("Testar conexão", ex); _resultado.Text = "Não deu certo: " + ex.Message; }
                finally { testar.IsEnabled = true; }
            });
            bts.Children.Add(testar);
            bts.Children.Add(Botao("🔄  Conferir de novo", "BtnSecundario", Conferir));
            c1.Children.Add(bts);
            c1.Children.Add(_resultado);
            c1.Children.Add(Sub("O teste acende o monitor e espera você apertar A no Switch. Não abre nem pausa nenhum jogo.", new Thickness(0, 4, 0, 0)));
            tela.Children.Add(Cartao(c1));

            tela.Children.Add(Rotulo("MONITOR DA SEGUNDA TELA"));
            var c3 = new StackPanel();
            c3.Children.Add(Sub("A segunda tela do jogo aparece neste monitor, em tela cheia, e o Moonlight leva essa imagem para o Switch. Se o modo TV apagou esse monitor, o app acende. Ele só precisa estar ligado no botão: muitos monitores somem do Windows quando desligados.", new Thickness(0, 0, 0, 10)));
            c3.Children.Add(Linha("Monitor", _cbMonitor));
            c3.Children.Add(_dicaMonitor);
            c3.Children.Add(Chave("Apagar de novo quando o jogo fechar (se estava apagado)", Cfg.ApagarMonitorDepois, v => Cfg.ApagarMonitorDepois = v));
            c3.Children.Add(Chave("Esperar eu apertar A no Switch antes de começar", Cfg.EsperarSwitch, v => Cfg.EsperarSwitch = v));
            c3.Children.Add(Sub("Deixe ligado se usa o Switch: é assim que o app descobre qual controle é o dele. Desligue se a segunda tela for só um monitor na mesa.", new Thickness(0, 2, 0, 0)));
            _cbMonitor.SelectionChanged += (s, e) => Salvar(() => Cfg.Monitor = Valor(_cbMonitor));
            tela.Children.Add(Cartao(c3));

            tela.Children.Add(Rotulo("BOTÃO HOME"));
            var c4 = new StackPanel();
            c4.Children.Add(Sub("Durante um jogo, aperte o HOME (ou Guia) do controle: o jogo pausa e aparece na TV um menu com “Continuar”, “Fechar o jogo” e “Botões extras”, e a bateria do controle no alto.", new Thickness(0, 0, 0, 10)));
            var cbHome = Lista("Como apertar o HOME");
            Encher(cbHome, new List<Op> { new(HomeControle.Menos, "HOME do controle, ou segurar o − por 1 segundo"), new(HomeControle.Analogicos, "HOME do controle, ou segurar os dois analógicos"), new(HomeControle.SoHome, "Só o HOME do controle"), new("", "Desligado") }, Cfg.Home);
            cbHome.SelectionChanged += (s, e) => Salvar(() => Cfg.Home = Valor(cbHome));
            c4.Children.Add(Linha("Como apertar", cbHome));
            c4.Children.Add(Sub("O segundo jeito é para quando o HOME não chega ao PC: o do Switch, por exemplo, sempre abre o menu do próprio Switch. Se você abre os jogos pelo Boxshelf, o GameModeHub reabre o jogo sozinho no começo, para este menu abrir no lugar do menu dele.", new Thickness(0, 6, 0, 0)));
            var bh = Botao("▶  Ver o menu HOME", "BtnSecundario", () => Previa(SegundaTelaService.Cemu, true)); bh.HorizontalAlignment = HorizontalAlignment.Left; bh.Margin = new Thickness(0, 12, 0, 0);
            c4.Children.Add(bh);
            tela.Children.Add(Cartao(c4));

            tela.Children.Add(Rotulo("BOTÕES EXTRAS DO CONTROLE"));
            var c6 = new StackPanel();
            c6.Children.Add(Sub("Programe os dois botões de trás e os dois pequenos ao lado do LB e do RB, como no Switch 2: escolha o botão e aperte o que ele deve imitar. Vale só nos emuladores: quando você fecha o emulador, o controle volta sozinho ao que está no programa da GameSir ou da 8BitDo. Pelo menu HOME dá para mudar só num jogo.", new Thickness(0, 0, 0, 4)));
            c6.Children.Add(Sub("Funciona com o GameSir G7 Pro 8K e o 8BitDo Ultimate 2 ligados neste PC (receptor ou cabo). Com um emulador aberto, não mexa nos botões extras pelo programa do fabricante: a mudança se perde quando o emulador fechar.", new Thickness(0, 0, 0, 0)));
            var be = Botao("🎮  Programar os botões extras", "BtnPrimario", () => Previa(SegundaTelaService.Cemu, true, true)); be.HorizontalAlignment = HorizontalAlignment.Left; be.Margin = new Thickness(0, 12, 0, 0);
            c6.Children.Add(be);
            tela.Children.Add(Cartao(c6));

            tela.Children.Add(Rotulo("MOONLIGHT E SUNSHINE (UMA VEZ SÓ)"));
            var c5 = new StackPanel();
            foreach (var t in new[]
            {
                "1.  No PC, abra o Sunshine e entre em Configuration → Audio/Video. Em “Display Device Id”, coloque o monitor escolhido acima. A situação lá em cima mostra se está certo.",
                "2.  No Switch, abra o Moonlight e pareie com este PC (ele mostra um código; digite no Sunshine, em PIN).",
                "3.  No Moonlight, use o aplicativo “Desktop”. O “Steam Big Picture” abriria a Steam por cima do jogo.",
            }) c5.Children.Add(Texto(t, new Thickness(0, 4, 0, 4)));
            c5.Children.Add(Sub("Com o toque ligado no Moonlight, tocar na tela do Switch vale como tocar na tela do GamePad ou do 3DS.", new Thickness(0, 8, 0, 8)));
            c5.Children.Add(Botao("Abrir o Sunshine no navegador  ↗", "BtnSecundario", () => ProcessService.Abrir("https://localhost:47990")));
            ((Button)c5.Children[^1]).HorizontalAlignment = HorizontalAlignment.Left;
            tela.Children.Add(Cartao(c5));
            return tela;
        }

        StackPanel TelaWiiu()
        {
            var tela = new StackPanel();
            tela.Children.Add(CartaoDoEmulador(SegundaTelaService.Cemu, "Perguntar como jogar quando um jogo abrir no Cemu", _sitWiiu));
            tela.Children.Add(Rotulo("CONTROLES DO CEMU"));
            var c2 = new StackPanel();
            c2.Children.Add(Sub("São os perfis que você salvou no Cemu (Options → Input settings): um “Wii U Pro Controller” e um “Wii U GamePad” com o controle do Switch conectado (API XInput). O escolhido vale só durante o jogo; quando o Cemu fecha, o controle de antes volta.", new Thickness(0, 0, 0, 10)));
            c2.Children.Add(Linha("Pro Controller", _cbPro));
            c2.Children.Add(Linha("GamePad (Switch)", _cbPad));
            c2.Children.Add(_dicaPerfis);
            c2.Children.Add(Sub("O Cemu só troca de controle quando abre. Por isso, se precisar mudar algo, o jogo reabre sozinho logo depois da escolha (a tela de carregando cobre isso).", new Thickness(0, 6, 0, 0)));
            _cbPro.SelectionChanged += (s, e) => Salvar(() => Cfg.PerfilPro = Valor(_cbPro));
            _cbPad.SelectionChanged += (s, e) => Salvar(() => Cfg.PerfilGamepad = Valor(_cbPad));
            tela.Children.Add(Cartao(c2));
            tela.Children.Add(_lembradosWiiu);
            tela.Children.Add(Sub("Desenhos feitos pelo GameModeHub. Wii U é marca da Nintendo, que não tem ligação com este app.", new Thickness(2, 0, 0, 10)));
            return tela;
        }

        StackPanel Tela3ds()
        {
            var tela = new StackPanel();
            tela.Children.Add(CartaoDoEmulador(SegundaTelaService.Azahar, "Perguntar como jogar quando um jogo abrir no Azahar", _sit3ds));
            tela.Children.Add(Rotulo("TELAS DO 3DS"));
            var c2 = new StackPanel();
            c2.Children.Add(Sub("“Segunda tela” põe a tela de cima na TV e a de baixo (a de toque) no monitor do Switch. “Só na TV” mostra as duas juntas, do jeito que você escolher aqui:", new Thickness(0, 0, 0, 10)));
            c2.Children.Add(Linha("Só na TV", _cbLayout));
            _cbLayout.SelectionChanged += (s, e) => Salvar(() => Cfg.Layout3ds = Valor(_cbLayout));
            c2.Children.Add(Chave("Aceitar o controle do Switch durante o jogo em duas telas", Cfg.Controle3ds, v => Cfg.Controle3ds = v));
            c2.Children.Add(Sub("Para o Azahar, o controle do Switch é outro aparelho. Ligado, qualquer controle funciona com os botões que você já configurou. Desligue se dois controles no PC atrapalharem.", new Thickness(0, 2, 0, 0)));
            c2.Children.Add(Sub("Se precisar mudar algo, o jogo reabre sozinho logo depois da escolha. Quando o Azahar fecha, a configuração dele volta a ser a de antes. Funciona também com Lime3DS e Citra.", new Thickness(0, 8, 0, 0)));
            tela.Children.Add(Cartao(c2));
            tela.Children.Add(_lembrados3ds);
            tela.Children.Add(Sub("Desenhos feitos pelo GameModeHub. Nintendo 3DS é marca da Nintendo, que não tem ligação com este app.", new Thickness(2, 0, 0, 10)));
            return tela;
        }

        Border CartaoDoEmulador(EmuDuasTelas emu, string pergunta, StackPanel situacao)
        {
            var p = new StackPanel();
            p.Children.Add(Chave(pergunta, emu.Ativo, v => SegundaTelaService.DefinirAtivo(emu, v), true));
            p.Children.Add(Sub("O jogo fica pausado e mudo até você escolher. O som do resto do PC continua normal.", new Thickness(0, 6, 0, 10)));
            p.Children.Add(situacao);
            var b = Botao("▶  Ver como fica", "BtnPrimario", () => Previa(emu)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
            p.Children.Add(b);
            return Cartao(p);
        }

        StackPanel TelaAparencia()
        {
            var tela = new StackPanel();
            tela.Children.Add(Sub("Cada console tem o seu fundo, a sua música e os seus desenhos. O app guarda uma cópia de cada arquivo: pode mover ou apagar o original. Para os desenhos, um PNG com fundo transparente fica melhor.", new Thickness(2, 0, 0, 10)));
            tela.Children.Add(Rotulo("WII U"));
            tela.Children.Add(CartaoAparencia(SegundaTelaService.Cemu, "", "Padrão (azul)", "▶  Ver no Wii U",
                ("Desenho do Pro Controller", "icone-pro", () => Cfg.IconePro, v => Cfg.IconePro = v),
                ("Desenho do GamePad", "icone-gamepad", () => Cfg.IconeGamepad, v => Cfg.IconeGamepad = v)));
            tela.Children.Add(Rotulo("NINTENDO 3DS"));
            var tres = CartaoAparencia(SegundaTelaService.Azahar, "3ds", "Padrão (vermelho)", "▶  Ver no 3DS",
                ("Desenho de “Só na TV”", "icone-3dstv", () => Cfg.Icone3dsUma, v => Cfg.Icone3dsUma = v),
                ("Desenho de “Segunda tela”", "icone-3dsduas", () => Cfg.Icone3dsDuas, v => Cfg.Icone3dsDuas = v));
            Vermelho(tres);
            tela.Children.Add(tres);
            return tela;
        }

        /// <param name="sufixo">Nome dos arquivos guardados: musica-… e fundo-… (Wii U), musica3ds-… e fundo3ds-… (3DS).</param>
        Border CartaoAparencia(EmuDuasTelas emu, string sufixo, string padrao, string ver, params (string rotulo, string interno, Func<string> ler, Action<string> gravar)[] desenhos)
        {
            const string imagens = "Imagens (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg";
            var nome = emu == SegundaTelaService.Cemu ? "Wii U" : "3DS";
            var c = new StackPanel();
            c.Children.Add(Arquivo("🖼  Papel de fundo", padrao, imagens, "fundo" + sufixo, () => emu.Fundo, v => emu.Fundo = v, nome));
            c.Children.Add(Arquivo("🎵  Música (MP3)", "Sem música", "Música (*.mp3;*.wav;*.m4a)|*.mp3;*.wav;*.m4a", "musica" + sufixo, () => emu.Musica, v => emu.Musica = v, nome));
            var vol = new Slider { Minimum = 0, Maximum = 100, Value = emu.Volume, Width = 260, VerticalAlignment = VerticalAlignment.Center, IsSnapToTickEnabled = true, TickFrequency = 5 };
            AutomationProperties.SetName(vol, "Volume da música do " + nome);
            var volTxt = new TextBlock { Text = emu.Volume + "%", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            vol.ValueChanged += (s, e) => { emu.Volume = (int)vol.Value; volTxt.Text = emu.Volume + "%"; ConfigService.Salvar(); };
            var lv = new StackPanel { Orientation = Orientation.Horizontal }; lv.Children.Add(vol); lv.Children.Add(volTxt);
            c.Children.Add(Linha("Volume da música", lv));
            foreach (var (rotulo, interno, ler, gravar) in desenhos) c.Children.Add(Arquivo(rotulo, "Desenho do app", imagens, interno, ler, gravar, nome));
            var b = Botao(ver, "BtnPrimario", () => Previa(emu)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 12, 0, 0);
            c.Children.Add(b);
            return Cartao(c);
        }

        // ---------- situação ----------
        static string Agora() => SegundaTelaService.Situacao.Length > 0 ? "Agora: " + SegundaTelaService.Situacao : !SegundaTelaService.Emuladores.Any(e => e.Ativo) ? "Nenhum emulador ligado: veja as abas Wii U e 3DS." : "";

        async void Conferir()
        {
            _agora.Text = Agora(); MontarLembrados();
            var d = await Task.Run(() => (telas: DisplayService.Listar(), sun: SunshineInfo.Ler(), temCemu: File.Exists(Path.Combine(EmuCemu.PastaDoCemu(), "settings.xml")), tem3ds: File.Exists(EmuAzahar.Config()), layout: EmuAzahar.LayoutAtual(),
                perfis: EmuCemu.Perfis(), pro: EmuCemu.PerfilEscolhido(false), pad: EmuCemu.PerfilEscolhido(true), alvo: SegundaTelaService.MonitorAlvo()));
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
                var nomes = new Dictionary<string, string> { ["0"] = "Uma em cima da outra", ["1"] = "Só uma tela", ["2"] = "Tela de cima grande", ["3"] = "Lado a lado", ["5"] = "Híbrido (grande e as duas)", ["6"] = "Personalizado" };
                var lay = new List<Op> { new("", "Como está no Azahar" + (nomes.TryGetValue(d.layout, out var n) ? $" ({n.ToLowerInvariant()})" : d.layout == "4" ? " (separadas: usa tela de cima grande)" : "")) };
                lay.AddRange(new[] { "2", "3", "0", "5", "1" }.Select(k => new Op(k, nomes[k])));
                Encher(_cbLayout, lay, Cfg.Layout3ds);
            }
            finally { _montando = false; }

            string Vai(PerfilCemu p, string quer) => quer == "-" ? "não troca" : p?.Nome ?? "nenhum perfil achado";
            _dicaPerfis.Text = "Vai usar:  Pro Controller → " + Vai(d.pro, Cfg.PerfilPro) + "   ·   GamePad → " + Vai(d.pad, Cfg.PerfilGamepad) + ".";
            var alvo = d.telas.FirstOrDefault(t => t.Path == d.alvo);
            _dicaMonitor.Text = alvo == null ? "⚠ Não achei um segundo monitor. Ligue um no PC." : "Vai usar: " + alvo.Nome + "." + (alvo.Principal ? "  ⚠ É a tela principal: o jogo e a segunda tela ficariam no mesmo lugar." : "");

            _sitConexao.Children.Clear(); _sitWiiu.Children.Clear(); _sit3ds.Children.Clear();
            Estado(_sitConexao, alvo != null && !alvo.Principal, alvo == null ? "Segundo monitor não encontrado" : "Segunda tela: " + alvo.Nome);
            Estado(_sitConexao, d.sun.Aberto, d.sun.Aberto ? "Sunshine aberto" : d.sun.Instalado ? "Sunshine instalado, mas fechado" : "Sunshine não encontrado neste PC (só é preciso para usar o Switch)");
            if (d.sun.Monitor != "" && alvo != null)
                Estado(_sitConexao, d.sun.Monitor == alvo.Nome, d.sun.Monitor == alvo.Nome ? "O Sunshine transmite o monitor certo (" + alvo.Nome + ")" : "O Sunshine transmite “" + d.sun.Monitor + "”, mas a segunda tela vai para “" + alvo.Nome + "”. Deixe os dois iguais.");
            Estado(_sitWiiu, d.temCemu, d.temCemu ? "Cemu encontrado" : "Cemu não encontrado: abra o Cemu uma vez com o GameModeHub ligado");
            if (d.pro == null && Cfg.PerfilPro != "-") Estado(_sitWiiu, false, "Nenhum perfil de Pro Controller salvo no Cemu");
            if (d.pad == null && Cfg.PerfilGamepad != "-") Estado(_sitWiiu, false, "Nenhum perfil de GamePad salvo no Cemu");
            Estado(_sit3ds, d.tem3ds, d.tem3ds ? "Azahar encontrado" : "Azahar não encontrado: abra o Azahar uma vez com o GameModeHub ligado");
        }

        static void Estado(StackPanel onde, bool ok, string texto) => onde.Children.Add(Texto((ok ? "✔  " : "⚠  ") + texto, new Thickness(0, 2, 0, 2)));

        // ---------- escolhas lembradas ----------
        void MontarLembrados() { MontarLembrados(_lembradosWiiu, SegundaTelaService.Cemu); MontarLembrados(_lembrados3ds, SegundaTelaService.Azahar); }
        void MontarLembrados(StackPanel onde, EmuDuasTelas emu)
        {
            onde.Children.Clear();
            onde.Children.Add(Rotulo("ESCOLHAS LEMBRADAS"));
            var p = new StackPanel();
            var lista = Cfg.Escolhas.Where(k => k.Key.StartsWith(emu.Id + ":")).OrderBy(k => k.Value.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (lista.Count == 0) p.Children.Add(Sub(AtalhosControle.Rotular("Nenhuma. Na hora da escolha, aperte {Y} para o app lembrar e não perguntar mais naquele jogo.")));
            foreach (var kv in lista)
            {
                var l = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var b = Botao("Perguntar de novo", "BtnSecundario", () => { Cfg.Escolhas.Remove(kv.Key); ConfigService.Salvar(true); MontarLembrados(); });
                b.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); l.Children.Add(b);
                l.Children.Add(new TextBlock { Text = kv.Value.Nome + "   →   " + (kv.Value.Duas ? emu.Duas.Nome : emu.Uma.Nome), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
                p.Children.Add(l);
            }
            onde.Children.Add(Cartao(p));
        }

        /// <summary>Mostra a tela de verdade (com a música, se houver), sem mexer no emulador nem nas telas.</summary>
        async void Previa(EmuDuasTelas emu, bool home = false, bool extras = false)
        {
            var b = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(_dono).Handle).Bounds;
            var w = new SegundaTelaWindow(emu, "Prévia (nenhum jogo é pausado)", (b.X, b.Y, b.Width, b.Height), true, true, home, "", extras);
            try
            {
                w.Abrir(!home);
                var e = await w.EsperarEscolha();
                if (home) return;
                if (e == EscolhaTela.Duas && Cfg.EsperarSwitch) await w.EsperarControle(() => "Prévia: aperte A ou Enter para terminar");
                else if (e != EscolhaTela.SemMudar) { w.Carregar((e == EscolhaTela.Uma ? emu.Uma : emu.Duas).Preparando); await Task.Delay(1600); }
            }
            finally { w.Encerrar(); }
        }

        // ---------- peças ----------
        void Salvar(Action a) { if (_montando) return; a(); ConfigService.Salvar(true); Conferir(); }
        static string Valor(ComboBox c) => (c.SelectedItem as Op)?.Valor ?? "";
        static void Encher(ComboBox c, List<Op> ops, string atual) { c.ItemsSource = ops; c.SelectedItem = ops.FirstOrDefault(o => o.Valor == atual) ?? ops[0]; }
        static ComboBox Lista(string nome) { var c = new ComboBox { Width = 400, HorizontalAlignment = HorizontalAlignment.Left }; AutomationProperties.SetName(c, nome); return c; }

        /// <summary>Linha com o nome do arquivo em uso e os botões Escolher / Voltar ao padrão.</summary>
        FrameworkElement Arquivo(string rotulo, string padrao, string filtro, string nomeInterno, Func<string> ler, Action<string> gravar, string console)
        {
            var txt = Sub(""); txt.VerticalAlignment = VerticalAlignment.Center; txt.Width = 190; txt.TextTrimming = TextTrimming.CharacterEllipsis; txt.TextWrapping = TextWrapping.NoWrap;
            Button tirar = null;
            void Mostrar()
            {
                bool tem = ler() != "" && File.Exists(ler());
                txt.Text = tem ? "✔ Seu arquivo" : padrao;
                tirar.Visibility = tem ? Visibility.Visible : Visibility.Collapsed;
            }
            void Apagar() { try { foreach (var f in Directory.Exists(SegundaTelaService.Pasta) ? Directory.GetFiles(SegundaTelaService.Pasta, nomeInterno + "-*.*") : Array.Empty<string>()) File.Delete(f); } catch { } }
            var por = Botao("Escolher…", "BtnSecundario", () =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filtro, Title = rotulo };
                if (dlg.ShowDialog(_dono) != true) return;
                try
                {
                    Directory.CreateDirectory(SegundaTelaService.Pasta);
                    var destino = Path.Combine(SegundaTelaService.Pasta, nomeInterno + "-" + DateTime.Now.ToString("yyyyMMddHHmmss") + Path.GetExtension(dlg.FileName).ToLowerInvariant());
                    var tmp = Path.Combine(SegundaTelaService.Pasta, "novo.tmp");   // copia primeiro: se falhar, o antigo continua
                    File.Copy(dlg.FileName, tmp, true);
                    Apagar();
                    File.Move(tmp, destino, true);
                    gravar(destino); ConfigService.Salvar(true); Mostrar();
                }
                catch (Exception ex) { MessageBox.Show(_dono, "Não consegui usar esse arquivo:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning); }
            });
            AutomationProperties.SetName(por, "Escolher (" + console + "): " + rotulo);
            tirar = Botao("Voltar ao padrão", "BtnTexto", () => { gravar(""); Apagar(); ConfigService.Salvar(true); Mostrar(); });
            tirar.VerticalAlignment = VerticalAlignment.Center;
            Mostrar();
            var l = new WrapPanel(); l.Children.Add(txt); l.Children.Add(por); l.Children.Add(tirar);
            return Linha(rotulo, l);
        }
    }
}
