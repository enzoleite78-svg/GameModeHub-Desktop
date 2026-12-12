// ======================================================================================================
//  ARQUIVO: Services/SegundaTelaService.cs
//  SEGUNDA TELA (3.4.34; nasceu na 3.4.33 como addon "GamePad do Cemu"): vigia os emuladores de consoles com duas telas. Quando um jogo abre, PAUSA o emulador (so ele fica mudo) e
//  mostra a tela de escolha (Views/SegundaTelaWindow.cs): uma tela so, ou a segunda tela no monitor que o Moonlight leva ao Switch.
//  Este arquivo e a parte comum: vigia, pausa, monitor, reabrir, teste de conexao e o que precisa ser DESFEITO. Cada emulador e uma classe que herda de EmuDuasTelas:
//    SegundaTelaCemu.cs (Wii U) e SegundaTelaAzahar.cs (3DS). Para por o DS (melonDS): criar outra classe e somar em Emuladores.
//  Os emuladores so leem controles e telas quando abrem; por isso, quando algo precisa mudar, o jogo (que acabou de abrir) e fechado e aberto de novo com o mesmo comando.
//  Depois de reabrir, SegurarNaFrente mantem o jogo em tela cheia na TV por uns segundos: lancadores (Boxshelf, Playnite...) acham que o jogo fechou e voltam para a frente.
//  MENU HOME (3.4.37): HomeControle.cs le os controles durante o jogo; MenuHome pausa e mostra Continuar / Fechar o jogo.
//  TUDO e desfeito quando o emulador fecha. O que falta desfazer fica em <dados>\gamepad-cemu\estado.json: se o app cair, desfaz ao abrir de novo.
//  Teste sem tocar nos emuladores de verdade: GMH_CEMU_TESTE=<pasta> e GMH_AZAHAR_TESTE=<pasta> (so olham o .exe dentro dessas pastas). Renomeie o .exe para teste-cemu.exe ou teste-azahar.exe: assim o app de verdade, se estiver aberto, nao pausa o emulador de teste.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    public enum EscolhaTela { SemMudar, Uma, Duas, Fechar, Extras }

    /// <summary>Um jogo rodando num emulador. Id = código que não muda (serve para lembrar a escolha).</summary>
    public sealed record JogoAberto(IntPtr Janela, string Id, string Nome);
    public sealed record JanelaWin(IntPtr H, string Titulo);
    /// <summary>Um cartão da tela de escolha.</summary>
    public sealed record CartaoTela(string Nome, string Sub, string ImagemPropria, Func<ImageSource> Desenho, string Preparando);
    /// <summary>O que precisa mudar. Preparar roda com o emulador FECHADO; plano null = não precisa reabrir.</summary>
    public sealed record PlanoTela(Action Preparar, List<string> Args);

    /// <summary>O que precisa ser desfeito (vai para estado.json).</summary>
    public sealed class EstadoTela
    {
        /// <summary>"wiiu", "3ds" ou "" (teste de conexão).</summary>
        public string Emulador { get; set; } = "wiiu";
        public int PidPausado { get; set; }
        public DateTime InicioPausado { get; set; }
        /// <summary>Sessões de som do EMULADOR que nós deixamos mudas durante a escolha (só ele; o resto do PC continua tocando).</summary>
        public List<string> Mudos { get; set; } = new();
        // Cemu
        public string Settings { get; set; } = "";
        /// <summary>trechos do settings.xml como estavam (nó → xml).</summary>
        public Dictionary<string, string> SettingsAntes { get; set; } = new();
        public string Controle { get; set; } = "";
        public bool ControleExistia { get; set; }
        public string ControleNosso { get; set; } = "";
        // Azahar: "seção|chave" → linha inteira ("" = a linha não existia)
        public string Ini { get; set; } = "";
        public Dictionary<string, string> IniAntes { get; set; } = new();
        public Dictionary<string, string> IniNosso { get; set; } = new();
        // telas
        public List<string> TelasAntes { get; set; } = new();
        public List<string> TelasDepois { get; set; } = new();
        public string PrincipalAntes { get; set; } = "";

        internal bool Vazio => PidPausado == 0 && Mudos.Count == 0 && Settings == "" && Controle == "" && Ini == "" && TelasAntes.Count == 0;
    }

    /// <summary>Cores da tela de escolha: Wii U azul, 3DS vermelho.</summary>
    public sealed record TemaTela(Color Cor, Color Clara, Color Sombra, Color Papel, Func<ImageSource> Fundo);

    /// <summary>Um emulador de console com duas telas.</summary>
    public abstract class EmuDuasTelas
    {
        protected static SegundaTelaConfig Cfg => ConfigService.Atual.SegundaTela;
        protected static EstadoTela Est => SegundaTelaService.Estado;

        public abstract string Id { get; }
        /// <summary>"Cemu", "Azahar"…</summary>
        public abstract string Nome { get; }
        public abstract bool Ativo { get; set; }
        /// <summary>Nomes dos processos (minúsculas, sem .exe).</summary>
        public abstract string[] Processos { get; }
        public abstract string PastaTeste { get; }
        public abstract JogoAberto Jogo(int pid);
        public abstract JanelaWin JanelaDois(int pid);
        public abstract CartaoTela Uma { get; }
        public abstract CartaoTela Duas { get; }
        /// <summary>Como a segunda tela se chama: "a tela do GamePad", "a tela de baixo do 3DS".</summary>
        public abstract string NomeSegunda { get; }
        /// <summary>Visual e som da tela de escolha deste console. Arquivo "" = o padrão do app.</summary>
        public abstract string Fundo { get; set; }
        public abstract string Musica { get; set; }
        public abstract int Volume { get; set; }
        public abstract TemaTela Tema { get; }
        public abstract void GuardarExe(string exe);
        /// <summary>Reabrir sem mudar nada, só para o jogo deixar de ser "da estante" (veja EraDaEstante). null = não deu para descobrir o jogo.</summary>
        public abstract PlanoTela ReabrirIgual(int pid, string exe, JogoAberto jogo);
        /// <summary>Compara o que está valendo com o que foi escolhido. null = já está tudo certo. InvalidOperationException = aviso para a pessoa.</summary>
        public abstract PlanoTela Planejar(int pid, string exe, JogoAberto jogo, bool duas, int slot, string monitor);
        /// <summary>Devolve os arquivos do emulador. Só com ele fechado (ele regrava as configurações ao sair).</summary>
        public abstract void DesfazerArquivos();

        internal string Tratado = "";          // "pid|jogo": já perguntamos para este
        internal bool PrimeiraOlhada = true;
        internal bool Aberto;
    }

    public static class SegundaTelaService
    {
        #region Windows
        [DllImport("ntdll.dll")] static extern int NtSuspendProcess(IntPtr h);
        [DllImport("ntdll.dll")] static extern int NtResumeProcess(IntPtr h);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int classe, IntPtr buf, int tam, out int usado);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CommandLineToArgvW(string s, out int n);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int a, uint flags);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("kernel32.dll")] static extern bool DuplicateHandle(IntPtr pDe, IntPtr h, IntPtr pPara, out IntPtr novo, uint acesso, bool herda, uint op);
        [DllImport("kernel32.dll")] static extern int GetFileType(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetFinalPathNameByHandle(IntPtr h, StringBuilder s, int n, int flags);
        const uint PROCESS_SUSPEND_RESUME = 0x0800;
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
        #endregion

        static SegundaTelaConfig Cfg => ConfigService.Atual.SegundaTela;
        public static EmuCemu Cemu { get; } = new();
        public static EmuAzahar Azahar { get; } = new();
        public static readonly EmuDuasTelas[] Emuladores = { Cemu, Azahar };

        /// <summary>Imagens, música, cópias dos arquivos dos emuladores e o estado.json. O nome da pasta é o da 3.4.33 (não mudar: já tem arquivos das pessoas).</summary>
        public static string Pasta => Path.Combine(Paths.DataDir, "gamepad-cemu");
        static string ArqEstado => Path.Combine(Pasta, "estado.json");

        internal static EstadoTela Estado { get; private set; } = new();
        static readonly object _travaEstado = new(), _travaPausa = new();

        internal static void Guardar()
        {
            lock (_travaEstado)
                try
                {
                    if (Estado.Vazio) { if (File.Exists(ArqEstado)) File.Delete(ArqEstado); return; }
                    Directory.CreateDirectory(Pasta);
                    File.WriteAllText(ArqEstado, JsonSerializer.Serialize(Estado));
                }
                catch (Exception ex) { Log.Warn("Segunda Tela: guardar estado: " + ex.Message); }
        }

        // ---------- vigia ----------
        static Thread _vigia;
        static volatile bool _parar, _testando;
        static SegundaTelaWindow _janela, _janelaPad;

        public static string Situacao { get; private set; } = "";
        public static event Action Mudou;
        static void Dizer(string s) { if (Situacao == s) return; Situacao = s; Mudou?.Invoke(); }

        static bool Vigiar => RecursosService.SegundaTelaLigada && (Emuladores.Any(e => e.Ativo) || Cfg.BotoesExtras.Count > 0);
        /// <summary>Tem um jogo usando a segunda tela agora (ou algo ainda por desfazer).</summary>
        public static bool EmUso => !Estado.Vazio || _janela != null;

        public static void Iniciar()
        {
            Ajustar();
        }

        /// <summary>Liga a vigia se a Segunda Tela estiver ligada (ou se sobrou algo para desfazer).</summary>
        public static void Ajustar()
        {
            if (_vigia != null || !(Vigiar || File.Exists(ArqEstado))) return;
            _parar = false;
            foreach (var e in Emuladores) { e.PrimeiraOlhada = true; e.Tratado = ""; }
            _vigia = new Thread(Rodar) { IsBackground = true, Name = "GMH-SegundaTela" };
            _vigia.SetApartmentState(ApartmentState.MTA);
            _vigia.Start();
        }

        public static void DefinirAtivo(EmuDuasTelas e, bool v) { e.Ativo = v; ConfigService.Salvar(true); Ajustar(); Mudou?.Invoke(); }

        /// <summary>Ao fechar o app: solta o jogo na hora. Arquivos e telas: só se o emulador já fechou (senão ficam anotados).</summary>
        public static void Parar()
        {
            _parar = true;
            Soltar();
            if (Estado.Vazio) return;
            var e = Emuladores.FirstOrDefault(x => x.Id == Estado.Emulador);
            if (e == null || Pids(e, Abertos()).Count == 0) DesfazerTudo();
        }

        static void Rodar()
        {
            try { Recuperar(); } catch (Exception ex) { Log.Error("Segunda Tela: recuperar", ex); }
            while (!_parar)
            {
                try { Olhar(); } catch (Exception ex) { if (_parar) break; Log.Error("Segunda Tela", ex); Soltar(); }
                if (!_testando) try { ControlesExtras.Acompanhar(JogoAtual()); } catch (Exception ex) { Log.Warn("Controles: " + ex.Message); }
                if (!Vigiar && Estado.Vazio) { ControlesExtras.Acompanhar(""); break; }
                // emulador aberto esperando um jogo: olha rápido (o jogo pausa logo no começo); sem emulador: devagar
                var jogando = HomeControle.Ligado && RecursosService.SegundaTelaLigada ? Emuladores.FirstOrDefault(e => e.Aberto && e.Ativo && e.Tratado != "") : null;
                if (jogando == null) Thread.Sleep(Emuladores.Any(e => e.Aberto && e.Tratado == "") ? 300 : 900);
                else if (HomeControle.Esperar(900) && !_parar && !_testando)
                    try { MenuHome(jogando); } catch (Exception ex) { if (_parar) break; Log.Error("Segunda Tela: menu HOME", ex); Soltar(); }
            }
            _vigia = null;
            Dizer("");
        }

        /// <summary>"cemu:00050000…" do jogo aberto agora, "*" = outro emulador aberto, "" = nenhum. É a chave das escolhas e dos botões extras por jogo.</summary>
        static string JogoAtual() => Emuladores.FirstOrDefault(e => e.Aberto && e.Ativo && e.Tratado.Contains('|')) is { } e ? e.Id + ":" + e.Tratado.Split('|', 2)[1] : _algumEmulador ? ControlesExtras.Emuladores : "";
        static bool _algumEmulador;   // qualquer um da lista do ControlesExtras, não só os da Segunda Tela

        static void Recuperar()
        {
            if (!File.Exists(ArqEstado)) return;
            try { Estado = JsonSerializer.Deserialize<EstadoTela>(File.ReadAllText(ArqEstado)) ?? new(); } catch { Estado = new(); }
            Log.Info("Segunda Tela: desfazendo o que sobrou da última vez");
            if (Estado.PidPausado != 0)
                try { using var p = Process.GetProcessById(Estado.PidPausado); if (Math.Abs((p.StartTime - Estado.InicioPausado).TotalSeconds) < 2) Pausar(Estado.PidPausado, false); } catch { }
            if (Estado.Mudos.Count > 0)
            {
                SilencioService.Recuperar(Estado.Mudos);
                NaTela(() => Cfg.SomDevolvido.Clear());   // o emulador pode ter fechado ainda mudo: confere de novo no próximo jogo
            }
            Estado.PidPausado = 0; Estado.Mudos = new(); Guardar();
        }

        /// <summary>Todos os programas abertos (nome em minúsculas, pid): uma leitura só por passada.</summary>
        static List<(string nome, int pid)> Abertos()
        {
            var l = new List<(string, int)>();
            foreach (var p in Process.GetProcesses()) using (p) try { l.Add((p.ProcessName.ToLowerInvariant(), p.Id)); } catch { }
            return l;
        }

        static List<int> Pids(EmuDuasTelas e, List<(string nome, int pid)> abertos) =>
            abertos.Where(a => e.Processos.Contains(e.PastaTeste.Length > 0 && a.nome.StartsWith("teste-") ? a.nome.Substring(6) : a.nome) && (e.PastaTeste.Length == 0 || ProcessService.CaminhoDoProcesso(a.pid).StartsWith(e.PastaTeste, StringComparison.OrdinalIgnoreCase))).Select(a => a.pid).ToList();

        internal static List<JanelaWin> Janelas(int pid)
        {
            var l = new List<JanelaWin>();
            EnumWindows((h, _) =>
            {
                Native.GetWindowThreadProcessId(h, out uint dono);
                if (dono == pid && IsWindowVisible(h)) { var sb = new StringBuilder(512); GetWindowText(h, sb, 512); l.Add(new JanelaWin(h, sb.ToString())); }
                return true;
            }, IntPtr.Zero);
            return l;
        }

        static void Olhar()
        {
            if (_testando) return;
            var abertos = Abertos();
            // numa cópia de teste só valem os emuladores de teste ("teste-…")
            bool teste = Emuladores.Any(e => e.PastaTeste.Length > 0);
            _algumEmulador = abertos.Any(a => teste ? a.nome.StartsWith("teste-") && ControlesExtras.EhEmulador(a.nome.Substring(6)) : ControlesExtras.EhEmulador(a.nome));
            if (!Estado.Vazio && Emuladores.All(e => e.Id != Estado.Emulador)) DesfazerTudo();   // sobrou de um teste de conexão
            string dizer = "";
            foreach (var e in Emuladores)
            {
                var pids = Pids(e, abertos);
                e.Aberto = pids.Count > 0;
                if (!e.Aberto)
                {
                    e.PrimeiraOlhada = false; e.Tratado = "";
                    if (!Estado.Vazio && Estado.Emulador == e.Id) DesfazerTudo();
                    continue;
                }
                foreach (var pid in pids)
                {
                    var jogo = e.Jogo(pid);
                    if (jogo == null) { if (e.Tratado.StartsWith(pid + "|")) e.Tratado = ""; continue; }
                    var chave = pid + "|" + jogo.Id;
                    if (e.Tratado == chave) { dizer = "Jogando: " + jogo.Nome; break; }
                    e.Tratado = chave;
                    // o GameModeHub abriu com o jogo já rodando: não interrompe quem está jogando
                    if (e.PrimeiraOlhada) break;
                    if (!RecursosService.SegundaTelaLigada || !e.Ativo) break;
                    // outro emulador ainda tem coisas para desfazer: não mistura os dois
                    if (!Estado.Vazio && Estado.Emulador != e.Id) break;
                    Perguntar(e, pid, jogo);
                    return;
                }
                e.PrimeiraOlhada = false;
                if (dizer == "" && e.Tratado == "") dizer = e.Nome + " aberto. A escolha aparece quando um jogo começar.";
            }
            Dizer(dizer != "" ? dizer : "Esperando você abrir um jogo no " + string.Join(" ou no ", Emuladores.Where(e => e.Ativo).Select(e => e.Nome)) + ".");
        }

        // ---------- pausar ----------
        static T NaTela<T>(Func<T> f) => Application.Current.Dispatcher.Invoke(f);
        static void NaTela(Action f) => Application.Current.Dispatcher.Invoke(f);

        static bool Pausar(int pid, bool pausar)
        {
            var h = Native.OpenProcess(PROCESS_SUSPEND_RESUME, false, (uint)pid);
            if (h == IntPtr.Zero) return false;
            try { return (pausar ? NtSuspendProcess(h) : NtResumeProcess(h)) == 0; }
            finally { Native.CloseHandle(h); }
        }

        static void PausarJogo(int pid)
        {
            lock (_travaPausa)
            {
                if (_parar) return;
                DateTime inicio; try { using var p = Process.GetProcessById(pid); inicio = p.StartTime; } catch { return; }
                Estado.PidPausado = pid; Estado.InicioPausado = inicio; Guardar();   // anota ANTES: se o app cair, sabe quem soltar
                if (Pausar(pid, true)) return;
                Estado.PidPausado = 0; Guardar();
                Log.Warn("Segunda Tela: não consegui pausar (o emulador está como administrador?)");
            }
        }

        static void SoltarJogo()
        {
            lock (_travaPausa)
            {
                if (Estado.PidPausado == 0) return;
                Pausar(Estado.PidPausado, false);
                Estado.PidPausado = 0; Guardar();
            }
        }

        /// <summary>Só o emulador (o jogo toca dentro dele) fica mudo. O emulador que reabre depois da escolha já nasce com som.</summary>
        static void MutarJogo(int pid)
        {
            if (_parar) return;
            Estado.Mudos = SilencioService.Mutar(pid); Guardar();
        }

        /// <summary>Sempre antes de fechar o emulador: o Windows lembra do mudo de um programa que fecha mudo.</summary>
        static void SomDeVolta()
        {
            if (Estado.Mudos.Count == 0) return;
            SilencioService.Recuperar(Estado.Mudos);
            Estado.Mudos = new(); Guardar();
        }

        /// <summary>Solta o jogo, devolve o som dele e fecha as telas. Seguro chamar a qualquer momento.</summary>
        static void Soltar()
        {
            try { SomDeVolta(); } catch { }
            try { SoltarJogo(); } catch { }
            FecharJanelas();
        }

        static void FecharJanelas()
        {
            try
            {
                var a = _janela; var b = _janelaPad; _janela = _janelaPad = null;
                if (a != null || b != null) Application.Current?.Dispatcher.BeginInvoke(new Action(() => { b?.Encerrar(); a?.Encerrar(); }));
            }
            catch { }
        }

        // ---------- a pergunta ----------
        static void Perguntar(EmuDuasTelas emu, int pid, JogoAberto jogo)
        {
            Log.Info($"Segunda Tela: jogo aberto no {emu.Nome}: {jogo.Nome}");
            Dizer("Escolhendo: " + jogo.Nome);
            Estado.Emulador = emu.Id; _quemAbriu = IntPtr.Zero; _reabriu = false; _daEstante = EraDaEstante(pid);
            var exe = ProcessService.CaminhoDoProcesso(pid);
            if (exe.Length > 0) emu.GuardarExe(exe);
            var chave = emu.Id + ":" + jogo.Id;
            var lembrada = NaTela(() => Cfg.Escolhas.TryGetValue(chave, out var l) ? l : null);
            try
            {
                // a janela abre ANTES de pausar: com o emulador já pausado o Windows poderia demorar para passar o foco
                NaTela(() =>
                {
                    _janela = new SegundaTelaWindow(emu, jogo.Nome, RetanguloDaJanela(jogo.Janela), true, lembrada == null);
                    _janela.Abrir(lembrada == null || lembrada.Duas);
                });
                Thread.Sleep(120);
                MutarJogo(pid);
                PausarJogo(pid);

                EscolhaTela escolha;
                if (lembrada != null) { escolha = lembrada.Duas ? EscolhaTela.Duas : EscolhaTela.Uma; Thread.Sleep(400); }
                else
                {
                    escolha = _janela.EsperarEscolha().GetAwaiter().GetResult();
                    if (_parar) return;
                    if (escolha != EscolhaTela.SemMudar)
                        NaTela(() =>
                        {
                            if (!_janela.LembrarEscolha) return;
                            Cfg.Escolhas[chave] = new EscolhaDeJogo { Nome = jogo.Nome, Duas = escolha == EscolhaTela.Duas };
                            ConfigService.Salvar(true); Mudou?.Invoke();
                        });
                }
                Log.Info("Segunda Tela: escolha = " + escolha + (lembrada != null ? " (lembrada)" : ""));
                if (escolha != EscolhaTela.SemMudar) Aplicar(emu, escolha == EscolhaTela.Duas, pid, exe, jogo);
                if (!_parar && !_reabriu && _daEstante && emu.ReabrirIgual(pid, exe, jogo) is { } igual) { NaTela(() => _janela.Carregar("Abrindo…")); Reabrir(emu, pid, exe, jogo, igual); }
            }
            finally
            {
                // foco para o jogo enquanto a nossa janela ainda está na frente (o pid muda se o emulador foi reaberto)
                SomDeVolta();
                SoltarJogo();
                foreach (var p in Pids(emu, Abertos()))
                    if (emu.Jogo(p) is { } j) { emu.Tratado = p + "|" + j.Id; Anotar(Native.GetForegroundWindow(), p); Frente(j.Janela); if (_reabriu) SegurarNaFrente(emu, p); }
                Soltar();
                HomeControle.Reiniciar();
                DevolverSom(emu);
                Dizer("Jogando: " + jogo.Nome);
            }
        }

        /// <summary>
        /// Uma vez só por emulador (e de novo se o app cair no meio de uma escolha): o Windows LEMBRA do mudo de um programa que fecha mudo, e a 3.4.33/34 deixava isso acontecer.
        /// O mixer só mostra o emulador depois que ele toca algo, por isso confere por uns segundos. Depois disso, o som é só da pessoa.
        /// </summary>
        static void DevolverSom(EmuDuasTelas emu)
        {
            if (NaTela(() => Cfg.SomDevolvido.Contains(emu.Id))) return;
            Task.Run(() =>
            {
                try
                {
                    for (int i = 0; i < 20 && !_parar; i++, Thread.Sleep(1000))
                    {
                        var r = SilencioService.Conferir(Pids(emu, Abertos()));
                        if (!r.achou) continue;
                        if (r.estavaMudo) Log.Info($"Segunda Tela: o {emu.Nome} tinha ficado mudo de uma outra vez; som devolvido");
                        NaTela(() => { if (!Cfg.SomDevolvido.Contains(emu.Id)) Cfg.SomDevolvido.Add(emu.Id); ConfigService.Salvar(true); });
                        return;
                    }
                }
                catch (Exception ex) { Log.Warn("Segunda Tela: devolver som: " + ex.Message); }
            });
        }

        static void Aplicar(EmuDuasTelas emu, bool duas, int pid, string exe, JogoAberto jogo)
        {
            int slot = -1;
            string monitor = "";
            if (duas)
            {
                monitor = MonitorAlvo();
                if (monitor == "") { Avisar("Não achei um segundo monitor ligado ao PC. O jogo vai seguir como estava."); return; }
                NaTela(() => _janela.Carregar("Ligando a segunda tela…"));
                var r = AcenderMonitor(monitor);
                if (!r.ok) { Log.Warn("Segunda Tela: " + r.msg); Avisar("Não consegui ligar o segundo monitor: " + r.msg); return; }
                MostrarNoMonitor(emu, monitor);
                if (Cfg.EsperarSwitch)
                {
                    var e = _janela.EsperarControle(StatusDoSwitch).GetAwaiter().GetResult();
                    if (_parar || !e.ok) return;   // B: desistiu; segue sem mudar (a tela acesa apaga quando o jogo fechar)
                    slot = e.slot;
                }
                NaTela(() => { _janela.Carregar(emu.Duas.Preparando); _janelaPad?.Carregar("Começando…"); });
            }
            else NaTela(() => _janela.Carregar(emu.Uma.Preparando));

            PlanoTela plano;
            try { plano = emu.Planejar(pid, exe, jogo, duas, slot, monitor); }
            catch (InvalidOperationException ex) { Log.Warn("Segunda Tela: " + ex.Message); Avisar(ex.Message); return; }
            if (_daEstante) plano ??= emu.ReabrirIgual(pid, exe, jogo);
            if (plano != null) { if (!Reabrir(emu, pid, exe, jogo, plano)) return; }
            else SoltarJogo();

            if (duas) PorEmTelaCheia(emu, monitor);
        }

        static void Avisar(string texto) { NaTela(() => _janela.Avisar(texto)); Thread.Sleep(4500); }

        /// <summary>Acender uma tela pode ter movido tudo de lugar: a tela de escolha volta para a principal e o monitor da segunda tela ganha o aviso dele.</summary>
        static void MostrarNoMonitor(EmuDuasTelas emu, string monitor)
        {
            var principal = DisplayService.Listar().FirstOrDefault(t => t.Principal)?.Path ?? "";
            var rPrincipal = DisplayService.Retangulo(principal); var rPad = DisplayService.Retangulo(monitor);
            NaTela(() =>
            {
                _janela.Posicionar(rPrincipal);
                if (rPad == null || principal == monitor) return;
                _janelaPad = new SegundaTelaWindow(emu, "", rPad, false); _janelaPad.Abrir(); _janela.TrazerParaFrente();
            });
        }

        // ---------- reabrir o emulador ----------
        static bool Reabrir(EmuDuasTelas emu, int pid, string exe, JogoAberto jogo, PlanoTela plano)
        {
            if (exe.Length == 0) { Log.Warn("Segunda Tela: não descobri onde está o programa do " + emu.Nome); return false; }
            SomDeVolta();
            try { using var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(8000); }
            catch (Exception ex) { Log.Warn("Segunda Tela: fechar: " + ex.Message); return false; }
            lock (_travaPausa) { Estado.PidPausado = 0; Guardar(); }

            emu.DesfazerArquivos();   // começa sempre dos arquivos originais
            try { plano.Preparar(); }
            catch (Exception ex) { Log.Error("Segunda Tela: preparar arquivos", ex); emu.DesfazerArquivos(); }

            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) };
            foreach (var a in plano.Args) psi.ArgumentList.Add(a);
            using var novo = Process.Start(psi);
            Log.Info($"Segunda Tela: {emu.Nome} reaberto");
            emu.Tratado = novo.Id + "|" + jogo.Id; _reabriu = true;

            // espera o jogo aparecer (jogos grandes demoram para carregar)
            for (int i = 0; i < 180 && !_parar; i++)
            {
                if (novo.HasExited)
                {
                    Log.Warn($"Segunda Tela: o {emu.Nome} fechou ao reabrir");
                    ToastWindow.Mostrar($"O {emu.Nome} fechou", "Abra o jogo de novo. As configurações dele voltaram a ser as de antes.", "⚠");
                    return false;
                }
                if (emu.Jogo(novo.Id) != null) return true;
                Thread.Sleep(250);
            }
            return !_parar;
        }

        /// <summary>O comando com que o programa foi aberto, já separado em partes ([0] = o próprio programa).</summary>
        internal static List<string> LinhaDeComando(int pid)
        {
            var l = new List<string>();
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (h == IntPtr.Zero) return l;
            IntPtr buf = Marshal.AllocHGlobal(70000);
            try
            {
                if (NtQueryInformationProcess(h, 60, buf, 70000, out _) != 0) return l;   // 60 = ProcessCommandLineInformation (UNICODE_STRING)
                var linha = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buf, 8), (ushort)Marshal.ReadInt16(buf) / 2);
                if (string.IsNullOrWhiteSpace(linha)) return l;
                var v = CommandLineToArgvW(linha, out int n);
                if (v == IntPtr.Zero) return l;
                for (int i = 0; i < n; i++) l.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(v, i * IntPtr.Size)));
                Native.LocalFree(v);
            }
            finally { Marshal.FreeHGlobal(buf); Native.CloseHandle(h); }
            return l;
        }

        /// <summary>Arquivo com uma destas extensões que o programa tem aberto (é como descobrimos o jogo quando ele foi aberto pela lista do emulador). "" = não achou.</summary>
        internal static string ArquivoEmUso(int pid, string[] extensoes)
        {
            string achado = "";
            // numa tarefa à parte: perguntar o tipo de alguns identificadores pode travar; aí desistimos em 3 s
            var t = Task.Run(() =>
            {
                var h = Native.OpenProcess(0x0400 | 0x0040, false, (uint)pid);   // QUERY_INFORMATION | DUP_HANDLE
                if (h == IntPtr.Zero) return;
                const int tam = 1 << 20; var buf = Marshal.AllocHGlobal(tam);
                try
                {
                    if (NtQueryInformationProcess(h, 51, buf, tam, out _) != 0) return;   // 51 = ProcessHandleInformation
                    long n = Marshal.ReadInt64(buf);
                    for (int i = 0; i < n && 16 + (i + 1) * 40 <= tam; i++)
                    {
                        var item = buf + 16 + i * 40;
                        uint acesso = (uint)Marshal.ReadInt32(item, 24);
                        if ((acesso & 0x00100001) != 0x00100001) continue;   // só o que foi aberto para leitura (e com espera)
                        if (!DuplicateHandle(h, Marshal.ReadIntPtr(item), GetCurrentProcess(), out var copia, 0, false, 2)) continue;
                        try
                        {
                            if (GetFileType(copia) != 1) continue;   // 1 = arquivo em disco
                            var sb = new StringBuilder(1024);
                            if (GetFinalPathNameByHandle(copia, sb, 1024, 0) <= 0) continue;
                            var arq = sb.ToString();
                            arq = arq.StartsWith(@"\\?\UNC\") ? @"\\" + arq.Substring(8) : arq.StartsWith(@"\\?\") ? arq.Substring(4) : arq;
                            if (extensoes.Contains(Path.GetExtension(arq).ToLowerInvariant())) { achado = arq; return; }
                        }
                        finally { Native.CloseHandle(copia); }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); Native.CloseHandle(h); }
            });
            try { t.Wait(3000); } catch (Exception ex) { Log.Warn("Segunda Tela: arquivo do jogo: " + ex.Message); }
            return achado;
        }

        // ---------- desfazer ----------
        static void DesfazerTudo()
        {
            Emuladores.FirstOrDefault(e => e.Id == Estado.Emulador)?.DesfazerArquivos();
            DesfazerTelas();
            Guardar();
        }

        static void DesfazerTelas()
        {
            if (Estado.TelasAntes.Count == 0) return;
            // só mexe se as telas ainda estão como nós deixamos (se a pessoa trocou de modo, vale o que ela fez)
            var agora = DisplayService.Listar().Where(t => t.Ativa).Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (Cfg.ApagarMonitorDepois && agora.SetEquals(Estado.TelasDepois))
            {
                var som = AudioService.LerPadroes();
                var r = DisplayService.AplicarLayout(new LayoutTelas { Nome = "Antes da Segunda Tela", TelasAtivas = Estado.TelasAntes });
                if (r.ok && Estado.PrincipalAntes != "") DisplayService.TornarPrincipal(Estado.PrincipalAntes);
                AudioService.ManterPadroes(som);
                Log.Info("Segunda Tela: telas devolvidas: " + r.msg);
            }
            Estado.TelasAntes = new(); Estado.TelasDepois = new(); Estado.PrincipalAntes = "";
        }

        // ---------- telas ----------
        /// <summary>Monitor da segunda tela: o escolhido; senão o que o Sunshine transmite; senão o primeiro que não é o principal. "" = nenhum.</summary>
        public static string MonitorAlvo()
        {
            var telas = DisplayService.Listar();
            var t = telas.FirstOrDefault(x => Cfg.Monitor != "" && x.Path.Equals(Cfg.Monitor, StringComparison.OrdinalIgnoreCase));
            if (t != null) return t.Path;
            var sun = SunshineInfo.Ler();
            t = telas.FirstOrDefault(x => sun.Monitor != "" && x.Nome == sun.Monitor && !x.Principal);
            return (t ?? telas.FirstOrDefault(x => !x.Principal && x.Ativa) ?? telas.FirstOrDefault(x => !x.Principal))?.Path ?? "";
        }

        static (bool ok, string msg) AcenderMonitor(string path)
        {
            var telas = DisplayService.Listar();
            if (telas.Any(t => t.Ativa && t.Path == path)) return (true, "já estava acesa");
            var ativas = telas.Where(t => t.Ativa).Select(t => t.Path).ToList();
            var principal = telas.FirstOrDefault(t => t.Principal)?.Path ?? "";
            var depois = ativas.Append(path).ToList();
            Estado.TelasAntes = ativas; Estado.TelasDepois = depois; Estado.PrincipalAntes = principal; Guardar();
            var som = AudioService.LerPadroes();
            var r = DisplayService.AplicarLayout(new LayoutTelas { Nome = "Segunda Tela", TelasAtivas = depois });
            if (!r.ok) { Estado.TelasAntes = new(); Estado.TelasDepois = new(); Guardar(); return r; }
            if (principal != "") DisplayService.TornarPrincipal(principal);   // a TV continua sendo a tela do jogo
            AudioService.ManterPadroes(som);
            return r;
        }

        static (int x, int y, int w, int h)? RetanguloDaJanela(IntPtr h)
        {
            try { var b = System.Windows.Forms.Screen.FromHandle(h).Bounds; return (b.X, b.Y, b.Width, b.Height); } catch { return null; }
        }

        /// <summary>Espera a segunda janela do emulador e deixa sem bordas, do tamanho do monitor.</summary>
        static void PorEmTelaCheia(EmuDuasTelas emu, string monitor)
        {
            for (int i = 0; i < 80 && !_parar; i++, Thread.Sleep(250))
                foreach (var pid in Pids(emu, Abertos()))
                {
                    var dois = emu.JanelaDois(pid);
                    var r = DisplayService.Retangulo(monitor);
                    if (dois == null || r == null) continue;
                    var (x, y, w, h) = r.Value;
                    Native.ShowWindow(dois.H, Native.SW_RESTORE);
                    for (int k = 0; k < 5; k++)   // repete: ao trocar de monitor o emulador pode se redimensionar sozinho
                    {
                        Native.SetWindowLong(dois.H, GWL_STYLE, Native.GetWindowLong(dois.H, GWL_STYLE) & ~(WS_CAPTION | WS_THICKFRAME));
                        SetWindowPos(dois.H, IntPtr.Zero, x, y, w, h, 0x0020 | 0x0040);   // FRAMECHANGED | SHOWWINDOW, na frente do que estava no monitor
                        Thread.Sleep(300);
                        if (k > 0 && GetWindowRect(dois.H, out var f) && f.L == x && f.T == y && f.R - f.L == w && f.B - f.T == h) break;
                    }
                    Log.Info($"Segunda Tela: em {x},{y} {w}x{h}");
                    return;
                }
            if (_parar) return;
            Log.Warn("Segunda Tela: a segunda janela do " + emu.Nome + " não apareceu");
            ToastWindow.Mostrar("A segunda tela não abriu", $"O {emu.Nome} não abriu a segunda janela neste jogo.", "⚠");
        }

        // ---------- o jogo na frente, na TV ----------
        static volatile bool _reabriu;
        static int _guarda;
        static IntPtr _quemAbriu;   // a estante de jogos que ficou atrás (Boxshelf, Playnite…): volta para a frente quando o jogo é fechado pelo menu HOME

        static bool Cobre(IntPtr h, (int x, int y, int w, int h) t) => GetWindowRect(h, out var r) && r.L <= t.x && r.T <= t.y && r.R >= t.x + t.w && r.B >= t.y + t.h;

        /// <summary>Lembra de uma janela de outro programa que ocupa a tela toda.</summary>
        static void Anotar(IntPtr h, int pidJogo)
        {
            if (h == IntPtr.Zero) return;
            Native.GetWindowThreadProcessId(h, out uint dono);
            if (dono == pidJogo || dono == Environment.ProcessId) return;
            if (RetanguloDaJanela(h) is { } t && Cobre(h, t)) { try { using var p = Process.GetProcessById((int)dono); if (!p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) _quemAbriu = h; } catch { } }
        }

        /// <summary>Passa o foco. O Windows recusa o pedido de um programa que está atrás, a não ser que ele tenha mandado a última tecla: por isso o "toque" vazio antes.</summary>
        static bool Frente(IntPtr h)
        {
            if (h == IntPtr.Zero || !IsWindow(h)) return false;
            if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
            for (int i = 0; i < 3; i++)
            {
                keybd_event(0, 0, 0, IntPtr.Zero); keybd_event(0, 0, 2, IntPtr.Zero);
                Native.SetForegroundWindow(h);
                Thread.Sleep(30);
                if (Native.GetForegroundWindow() == h) return true;
            }
            // sem o foco, pelo menos por cima das outras: sobe e sai do "sempre na frente"   (NOSIZE | NOMOVE | NOACTIVATE)
            SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0013); SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x0013);
            return false;
        }

        /// <summary>
        /// Depois de reabrir: por até 20 s, o jogo volta para a frente se outro programa tomar a tela, e fica em tela cheia.
        /// Para quando ele passa 4 s seguidos na frente (e nunca antes de 6 s: a estante pode demorar para reagir). Depois disso a pessoa manda: Alt+Tab funciona normal.
        /// </summary>
        static void SegurarNaFrente(EmuDuasTelas emu, int pid)
        {
            int vez = Interlocked.Increment(ref _guarda);
            Task.Run(() =>
            {
                try
                {
                    var telas = DisplayService.Listar();
                    var principal = DisplayService.Retangulo(telas.FirstOrDefault(t => t.Principal)?.Path ?? "");
                    DateTime inicio = DateTime.UtcNow, bom = inicio; int puxou = 0, fora = 0, ajustou = 0;
                    while (!_parar && vez == _guarda && (DateTime.UtcNow - inicio).TotalSeconds < 20)
                    {
                        Thread.Sleep(150);
                        if (emu.Jogo(pid) is not { } j) { try { using var p = Process.GetProcessById(pid); if (p.HasExited) return; } catch { return; } bom = DateTime.UtcNow; continue; }
                        if (_janela != null) { bom = DateTime.UtcNow; continue; }   // a nossa tela ainda está na frente
                        if (Native.IsIconic(j.Janela)) Native.ShowWindow(j.Janela, Native.SW_RESTORE);
                        // com duas telas o jogo é da tela principal; com uma, da tela onde ele já está
                        var alvo = emu.JanelaDois(pid) != null ? principal : RetanguloDaJanela(j.Janela);
                        fora = alvo == null || Cobre(j.Janela, alvo.Value) ? 0 : fora + 1;
                        if (fora >= 5 && ajustou < 4)   // deu tempo de o emulador fazer isso sozinho (-f)
                        {
                            var (x, y, w, h) = alvo.Value; fora = 0; ajustou++;
                            Native.SetWindowLong(j.Janela, GWL_STYLE, Native.GetWindowLong(j.Janela, GWL_STYLE) & ~(WS_CAPTION | WS_THICKFRAME));
                            SetWindowPos(j.Janela, IntPtr.Zero, x, y, w, h, 0x0020 | 0x0040);
                        }
                        var frente = Native.GetForegroundWindow();
                        Native.GetWindowThreadProcessId(frente, out uint dono);
                        if (dono == pid)
                        {
                            if ((DateTime.UtcNow - inicio).TotalSeconds > 6 && (DateTime.UtcNow - bom).TotalSeconds > 4) break;
                            continue;
                        }
                        bom = DateTime.UtcNow;
                        Anotar(frente, pid);
                        if (++puxou > 15) break;
                        Frente(j.Janela);
                    }
                    if (puxou + ajustou > 0) Log.Info($"Segunda Tela: jogo de volta para a frente {puxou}x, tela cheia arrumada {ajustou}x");
                }
                catch (Exception ex) { Log.Warn("Segunda Tela: manter na frente: " + ex.Message); }
            });
        }

        // ---------- menu HOME ----------
        /// <summary>O programa que abriu o emulador ("" = já fechou ou fomos nós).</summary>
        static string QuemAbriu(int pid)
        {
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (h == IntPtr.Zero) return "";
            var buf = Marshal.AllocHGlobal(48);
            try
            {
                if (NtQueryInformationProcess(h, 0, buf, 48, out _) != 0) return "";   // 0 = ProcessBasicInformation; o "pai" é o último campo
                using var pai = Process.GetProcessById((int)Marshal.ReadInt64(buf, 40));
                using var eu = Process.GetProcessById(pid);
                return pai.StartTime <= eu.StartTime ? pai.ProcessName.ToLowerInvariant() : "";   // número reaproveitado por outro programa não vale
            }
            catch { return ""; }
            finally { Marshal.FreeHGlobal(buf); Native.CloseHandle(h); }
        }

        static bool _daEstante;

        /// <summary>
        /// A estante Boxshelf tem um menu HOME próprio, no mesmo botão, e só larga o controle quando o jogo que ELA abriu termina (3.4.39). Com o nosso HOME ligado, o jogo é sempre reaberto por nós:
        /// assim abre o nosso menu, e não o dela. Antes isso só acontecia quando havia algo para mudar, e às vezes vinha um menu, às vezes o outro.
        /// </summary>
        static bool EraDaEstante(int pid) => HomeControle.Ligado && QuemAbriu(pid).StartsWith("boxshelf");

        static void MenuHome(EmuDuasTelas emu)
        {
            // só com o jogo na frente: segurar o − em outro programa não abre nada
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint dono);
            int pid = (int)dono;
            if (!Pids(emu, Abertos()).Contains(pid) || emu.Jogo(pid) is not { } jogo) return;
            // não deu para reabrir: quem atende é o menu da estante (dois menus lendo o mesmo controle seria pior)
            if (EraDaEstante(pid)) { Log.Info("Segunda Tela: HOME: este jogo ainda é do Boxshelf; vale o menu dele"); return; }
            Interlocked.Increment(ref _guarda);
            if (Estado.Vazio) Estado.Emulador = emu.Id;
            Log.Info("Segunda Tela: menu HOME");
            bool fechar = false;
            try
            {
                NaTela(() => { _janela = new SegundaTelaWindow(emu, jogo.Nome, RetanguloDaJanela(jogo.Janela), true, true, true, emu.Id + ":" + jogo.Id); _janela.Abrir(false); });
                Thread.Sleep(120);
                MutarJogo(pid);
                PausarJogo(pid);
                // o emulador pode ser fechado por fora com o menu aberto (pela estante, pelo Gerenciador de Tarefas): o menu sai junto
                var escolha = _janela.EsperarEscolha();
                using (var p = Process.GetProcessById(pid)) while (!escolha.Wait(400)) if (p.HasExited) { fechar = true; Log.Info("Segunda Tela: o jogo foi fechado com o menu HOME aberto"); return; }
                fechar = escolha.Result == EscolhaTela.Fechar && !_parar;
                if (!fechar) { HomeControle.EsperarSoltar(); return; }
                NaTela(() => _janela.Carregar("Fechando o jogo…"));
                SomDeVolta(); SoltarJogo();
                FecharEmulador(pid, jogo.Janela);
            }
            finally
            {
                SomDeVolta(); SoltarJogo();
                Frente(fechar ? _quemAbriu : jogo.Janela);
                Soltar();
                HomeControle.Reiniciar();
            }
        }

        /// <summary>Pede para fechar, como no X da janela; se em 8 s ele não fechou (uma pergunta na tela, por exemplo), encerra.</summary>
        static void FecharEmulador(int pid, IntPtr janela)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                // ele acabou de sair da pausa: ganha a frente (a nossa tela continua por cima) e um instante para voltar a responder
                Frente(janela); Thread.Sleep(500);
                Native.PostMessage(janela, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                if (p.WaitForExit(8000)) { Log.Info("Segunda Tela: jogo fechado pelo menu HOME"); return; }
                Log.Info("Segunda Tela: o emulador não fechou sozinho; encerrado pelo menu HOME");
                p.Kill(); p.WaitForExit(4000);
            }
            catch (Exception ex) { Log.Warn("Segunda Tela: fechar o jogo: " + ex.Message); }
        }

        // ---------- testar a conexão (sem jogo nenhum) ----------
        /// <summary>Acende o monitor, mostra a tela de conectar e diz se um controle respondeu. Não pausa nem silencia nada. Devolve a mensagem final.</summary>
        public static async Task<string> TestarConexao()
        {
            if (_testando || _janela != null) return "Já tem uma tela aberta. Termine ela primeiro.";
            if (!Estado.Vazio) return "Feche o jogo que está usando a Segunda Tela e tente de novo.";
            _testando = true;
            try
            {
                return await Task.Run(async () =>
                {
                    var monitor = MonitorAlvo();
                    if (monitor == "") return "Não achei um segundo monitor. Confira se ele está ligado no botão.";
                    Estado.Emulador = "";
                    var r = AcenderMonitor(monitor);
                    if (!r.ok) return "Não consegui ligar o segundo monitor: " + r.msg;
                    NaTela(() => { _janela = new SegundaTelaWindow(Cemu, "Teste de conexão (nenhum jogo é pausado)", null, true, false); _janela.Abrir(false); });
                    MostrarNoMonitor(Cemu, monitor);
                    var (ok, slot) = await _janela.EsperarControle(StatusDoSwitch);
                    if (!ok) return "Teste cancelado.";
                    var msg = slot >= 0 ? $"Funcionou! O controle que apertou é o número {slot + 1}." : "As telas funcionaram, mas o “A” veio do teclado do PC. Tente apertar no Switch.";
                    NaTela(() => { _janela.Avisar(msg); _janelaPad?.Avisar(msg); });
                    await Task.Delay(2600);
                    return msg;
                });
            }
            finally
            {
                FecharJanelas();
                await Task.Run(() => { DesfazerTelas(); Guardar(); });
                _testando = false;
            }
        }

        static string StatusDoSwitch()
        {
            var s = SunshineInfo.Ler();
            if (!s.Aberto) return "⚠  O Sunshine não está aberto no PC";
            return s.Conectado ? "✔  Switch conectado pelo Moonlight" : "Esperando o Switch conectar pelo Moonlight…";
        }
    }
}
