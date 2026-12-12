// ======================================================================================================
//  ARQUIVO: Services/CemuPadService.cs
//  Addon "GamePad do Cemu" (gmh.cemupad): vigia o Cemu; quando um jogo abre, PAUSA o Cemu, silencia o PC e mostra a tela de escolha (Views/CemuPadWindow.cs): Pro Controller ou GamePad.
//  GamePad = acende a tela escolhida, espera o Switch (Moonlight), troca o perfil de controle, reabre o Cemu com a segunda tela ligada e poe essa segunda tela em tela cheia no monitor escolhido.
//  O Cemu so le controles e "segunda tela" quando abre; por isso, quando algo precisa mudar, o jogo (que acabou de abrir) e fechado e aberto de novo com o mesmo comando.
//  TUDO e desfeito quando o Cemu fecha (settings.xml, controller0.xml e telas). O que falta desfazer fica em <dados>\gamepad-cemu\estado.json: se o app cair, desfaz ao abrir de novo.
//  Teste sem tocar no Cemu de verdade: GMH_CEMU_TESTE=<pasta> (so olha Cemu.exe dentro dessa pasta).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    public enum EscolhaCemu { SemMudar, Pro, Gamepad }

    public sealed record PerfilCemu(string Nome, string Tipo, string Api)
    {
        public bool EhGamepad => Tipo.Contains("GamePad", StringComparison.OrdinalIgnoreCase);
        public bool EhPro => Tipo.Contains("Pro Controller", StringComparison.OrdinalIgnoreCase);
    }

    public static class CemuPadService
    {
        public const string IdAddon = "gmh.cemupad";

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
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        const uint PROCESS_SUSPEND_RESUME = 0x0800;
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
        #endregion

        static CemuPadConfig Cfg => ConfigService.Atual.CemuPad ??= new CemuPadConfig();
        public static string Pasta => Path.Combine(Paths.DataDir, "gamepad-cemu");
        static string ArqEstado => Path.Combine(Pasta, "estado.json");
        static string PastaTeste => Environment.GetEnvironmentVariable("GMH_CEMU_TESTE") ?? "";

        // ---------- o que precisa ser desfeito ----------
        sealed class Estado
        {
            public int PidPausado { get; set; }
            public DateTime InicioPausado { get; set; }
            public List<string> Mudos { get; set; } = new();
            public string Settings { get; set; } = "";
            /// <summary>trechos do settings.xml como estavam (nó → xml).</summary>
            public Dictionary<string, string> SettingsAntes { get; set; } = new();
            public string Controle { get; set; } = "";
            public bool ControleExistia { get; set; }
            public string ControleNosso { get; set; } = "";
            public List<string> TelasAntes { get; set; } = new();
            public List<string> TelasDepois { get; set; } = new();
            public string PrincipalAntes { get; set; } = "";
        }
        static Estado _est = new();
        static readonly object _travaEstado = new(), _travaPausa = new();
        static bool NadaADesfazer => _est.PidPausado == 0 && _est.Mudos.Count == 0 && _est.Settings == "" && _est.Controle == "" && _est.TelasAntes.Count == 0;

        static void Guardar()
        {
            lock (_travaEstado)
                try
                {
                    if (NadaADesfazer) { if (File.Exists(ArqEstado)) File.Delete(ArqEstado); return; }
                    Directory.CreateDirectory(Pasta);
                    File.WriteAllText(ArqEstado, JsonSerializer.Serialize(_est));
                }
                catch (Exception ex) { Log.Warn("GamePad do Cemu: guardar estado: " + ex.Message); }
        }

        // ---------- vigia ----------
        static Thread _vigia;
        static volatile bool _parar;
        static CemuPadWindow _janela, _janelaPad;
        static string _jogoTratado = "";   // "pid|código do jogo": já perguntamos para este
        static bool _primeiraOlhada = true;

        public static string Situacao { get; private set; } = "";
        public static event Action Mudou;
        static void Dizer(string s) { if (Situacao == s) return; Situacao = s; Mudou?.Invoke(); }

        public static bool Instalado => AddonService.Achar(IdAddon)?.Oficial == true;

        public static void Iniciar()
        {
            AddonService.Mudou -= Ajustar; AddonService.Mudou += Ajustar;
            SilencioService.AoMudar = l => { _est.Mudos = l; Guardar(); };
            Ajustar();
        }

        /// <summary>Liga a vigia se o addon estiver instalado e ligado (ou se sobrou algo para desfazer).</summary>
        public static void Ajustar()
        {
            if (_vigia != null || !((Instalado && Cfg.Ativo) || File.Exists(ArqEstado))) return;
            _parar = false; _primeiraOlhada = true;
            _vigia = new Thread(Rodar) { IsBackground = true, Name = "GMH-CemuPad" };
            _vigia.SetApartmentState(ApartmentState.MTA);
            _vigia.Start();
        }

        public static void DefinirAtivo(bool v) { Cfg.Ativo = v; ConfigService.Salvar(true); Ajustar(); Mudou?.Invoke(); }

        /// <summary>Ao fechar o app: solta o jogo e o som na hora. Arquivos do Cemu e telas: só se o Cemu já fechou (senão ficam anotados).</summary>
        public static void Parar()
        {
            _parar = true;
            Soltar();
            if (!NadaADesfazer && PidsCemu().Count == 0) DesfazerTudo();
        }

        static void Rodar()
        {
            try { Recuperar(); } catch (Exception ex) { Log.Error("GamePad do Cemu: recuperar", ex); }
            while (!_parar)
            {
                try { Olhar(); } catch (Exception ex) { if (_parar) break; Log.Error("GamePad do Cemu", ex); Soltar(); }
                if (!(Instalado && Cfg.Ativo) && NadaADesfazer) break;
                Thread.Sleep(_jogoTratado == "" ? 400 : 1200);
            }
            _vigia = null;
            Dizer("");
        }

        static void Recuperar()
        {
            if (!File.Exists(ArqEstado)) return;
            try { _est = JsonSerializer.Deserialize<Estado>(File.ReadAllText(ArqEstado)) ?? new(); } catch { _est = new(); }
            Log.Info("GamePad do Cemu: desfazendo o que sobrou da última vez");
            if (_est.PidPausado != 0)
                try { using var p = Process.GetProcessById(_est.PidPausado); if (Math.Abs((p.StartTime - _est.InicioPausado).TotalSeconds) < 2) Pausar(_est.PidPausado, false); } catch { }
            if (_est.Mudos.Count > 0) SilencioService.Recuperar(_est.Mudos);
            _est.PidPausado = 0; _est.Mudos = new(); Guardar();
        }

        static List<int> PidsCemu()
        {
            var l = new List<int>();
            foreach (var p in Process.GetProcessesByName("Cemu"))
                using (p)
                    if (PastaTeste.Length == 0 || ProcessService.CaminhoDoProcesso(p.Id).StartsWith(PastaTeste, StringComparison.OrdinalIgnoreCase)) l.Add(p.Id);
            return l;
        }

        sealed record JanelaWin(IntPtr H, string Titulo);
        static List<JanelaWin> Janelas(int pid)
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

        static readonly Regex RxJogo = new(@"\[TitleId:\s*([0-9a-fA-F]{8})-([0-9a-fA-F]{8})\]\s*(.*)$", RegexOptions.Compiled);

        /// <summary>Janela principal com um jogo rodando: o título do Cemu ganha "[TitleId: 00050000-10144f00] Nome do jogo [US v304]".</summary>
        static (IntPtr janela, string id, string nome)? JogoAberto(int pid)
        {
            foreach (var j in Janelas(pid))
            {
                var m = RxJogo.Match(j.Titulo);
                if (m.Success) return (j.H, (m.Groups[1].Value + m.Groups[2].Value).ToLowerInvariant(), Regex.Replace(m.Groups[3].Value, @"\s*\[[^\]]*\]", "").Trim());
            }
            return null;
        }

        /// <summary>A segunda tela do Cemu. O título muda com o idioma ("GamePad View", "Tela do GamePad"…), mas sempre tem "- FPS:" e nunca o código do jogo.</summary>
        static JanelaWin JanelaPad(int pid) => Janelas(pid).FirstOrDefault(j => !j.Titulo.Contains("[TitleId") && !j.Titulo.StartsWith("Cemu ") && (j.Titulo.Contains("- FPS:") || j.Titulo.StartsWith("GamePad View")));

        static void Olhar()
        {
            var pids = PidsCemu();
            if (pids.Count == 0)
            {
                _primeiraOlhada = false; _jogoTratado = "";
                if (!NadaADesfazer) DesfazerTudo();
                Dizer("Esperando você abrir um jogo no Cemu.");
                return;
            }
            foreach (var pid in pids)
            {
                var jogo = JogoAberto(pid);
                if (jogo == null) { if (_jogoTratado.StartsWith(pid + "|")) _jogoTratado = ""; continue; }
                var chave = pid + "|" + jogo.Value.id;
                if (_jogoTratado == chave) return;
                _jogoTratado = chave;
                // o GameModeHub abriu com o jogo já rodando: não interrompe quem está jogando
                if (_primeiraOlhada) { _primeiraOlhada = false; return; }
                if (!Instalado || !Cfg.Ativo) return;
                Perguntar(pid, jogo.Value.janela, jogo.Value.id, jogo.Value.nome);
                return;
            }
            _primeiraOlhada = false;
            if (_jogoTratado == "") Dizer("Cemu aberto. A escolha aparece quando um jogo começar.");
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
                _est.PidPausado = pid; _est.InicioPausado = inicio; Guardar();   // anota ANTES: se o app cair, sabe quem soltar
                if (Pausar(pid, true)) return;
                _est.PidPausado = 0; Guardar();
                Log.Warn("GamePad do Cemu: não consegui pausar (o Cemu está como administrador?)");
            }
        }

        static void SoltarJogo()
        {
            lock (_travaPausa)
            {
                if (_est.PidPausado == 0) return;
                Pausar(_est.PidPausado, false);
                _est.PidPausado = 0; Guardar();
            }
        }

        /// <summary>Solta o jogo, devolve o som e fecha as telas. Seguro chamar a qualquer momento.</summary>
        static void Soltar()
        {
            try { SoltarJogo(); } catch { }
            try { SilencioService.Desligar(); _est.Mudos = new(); Guardar(); } catch { }
            try
            {
                var a = _janela; var b = _janelaPad; _janela = _janelaPad = null;
                if (a != null || b != null) Application.Current?.Dispatcher.BeginInvoke(new Action(() => { b?.Encerrar(); a?.Encerrar(); }));
            }
            catch { }
        }

        // ---------- a pergunta ----------
        static void Perguntar(int pid, IntPtr janelaCemu, string id, string nome)
        {
            Log.Info("GamePad do Cemu: jogo aberto: " + nome);
            Dizer("Escolhendo o controle: " + nome);
            var exe = ProcessService.CaminhoDoProcesso(pid);
            if (exe.Length > 0 && Cfg.CemuExe != exe) { Cfg.CemuExe = exe; ConfigService.Salvar(); }
            try
            {
                SilencioService.Ligar();
                // a janela abre ANTES de pausar: com o Cemu já pausado o Windows poderia demorar para passar o foco
                NaTela(() => { _janela = new CemuPadWindow(nome, RetanguloDaJanela(janelaCemu), true); _janela.Abrir(); });
                Thread.Sleep(120);
                PausarJogo(pid);

                var escolha = _janela.EsperarEscolha().GetAwaiter().GetResult();
                if (_parar) return;
                Log.Info("GamePad do Cemu: escolha = " + escolha);
                if (escolha != EscolhaCemu.SemMudar) Aplicar(escolha, pid, exe, id);
            }
            finally
            {
                // foco para o jogo enquanto a nossa janela ainda está na frente (o pid muda se o Cemu foi reaberto)
                SoltarJogo();
                foreach (var p in PidsCemu())
                    if (JogoAberto(p) is { } j) { _jogoTratado = p + "|" + j.id; Native.SetForegroundWindow(j.janela); }
                Soltar();
                Dizer("Jogando: " + nome);
            }
        }

        static void Aplicar(EscolhaCemu escolha, int pid, string exe, string id)
        {
            bool gamepad = escolha == EscolhaCemu.Gamepad;
            int slot = -1;
            string monitor = "";
            if (gamepad)
            {
                monitor = MonitorAlvo();
                if (monitor == "") { Avisar("Não achei um segundo monitor ligado ao PC. O jogo vai seguir numa tela só."); return; }
                NaTela(() => _janela.Carregar("Ligando a tela do GamePad…"));
                var r = AcenderMonitor(monitor);
                if (!r.ok) { Log.Warn("GamePad do Cemu: " + r.msg); Avisar("Não consegui ligar o segundo monitor: " + r.msg); return; }
                // acender uma tela pode ter movido tudo de lugar: a tela de escolha volta para a principal
                var principal = DisplayService.Listar().FirstOrDefault(t => t.Principal)?.Path ?? "";
                var rPrincipal = DisplayService.Retangulo(principal); var rPad = DisplayService.Retangulo(monitor);
                NaTela(() =>
                {
                    _janela.Posicionar(rPrincipal);
                    if (rPad == null || principal == monitor) return;
                    _janelaPad = new CemuPadWindow("", rPad, false); _janelaPad.Abrir(); _janela.TrazerParaFrente();
                });
                if (Cfg.EsperarSwitch)
                {
                    NaTela(() => _janelaPad?.MostrarPronto());
                    var e = _janela.EsperarControle(StatusDoSwitch).GetAwaiter().GetResult();
                    if (_parar || !e.ok) return;   // B: desistiu; segue sem mudar (a tela acesa apaga quando o jogo fechar)
                    slot = e.slot;
                }
                NaTela(() => { _janela.Carregar("Preparando o GamePad…"); _janelaPad?.Carregar("Começando…"); });
            }
            else NaTela(() => _janela.Carregar("Preparando o Pro Controller…"));

            // precisa reabrir? só se o controle ou a segunda tela estiverem diferentes do que foi escolhido
            var pasta = PastaDoCemu(exe);
            var novoControle = MontarControle(pasta, gamepad, slot);
            var arqControle = Path.Combine(pasta, "controllerProfiles", "controller0.xml");
            bool mudaControle = novoControle != null && (!File.Exists(arqControle) || Igualar(File.ReadAllText(arqControle)) != Igualar(novoControle));
            bool padAberto = JanelaPad(pid) != null;
            bool mudaPad = gamepad ? !padAberto : padAberto && _est.Settings != "";
            if (mudaControle || mudaPad)
            {
                if (!Reabrir(pid, exe, id, pasta, arqControle, mudaControle ? novoControle : null, gamepad, monitor)) return;
            }
            else SoltarJogo();

            if (gamepad) PorPadEmTelaCheia(monitor);
        }

        static void Avisar(string texto) { NaTela(() => _janela.Avisar(texto)); Thread.Sleep(4500); }
        static string Igualar(string s) => Regex.Replace(s, @"\s+", "");

        // ---------- reabrir o Cemu ----------
        static bool Reabrir(int pid, string exe, string id, string pasta, string arqControle, string controle, bool gamepad, string monitor)
        {
            if (exe.Length == 0) { Log.Warn("GamePad do Cemu: não descobri onde está o Cemu.exe"); return false; }
            var args = ArgumentosParaReabrir(pid, id);
            SilencioService.Liberar(pid);
            try { using var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(8000); }
            catch (Exception ex) { Log.Warn("GamePad do Cemu: fechar: " + ex.Message); return false; }
            lock (_travaPausa) { _est.PidPausado = 0; Guardar(); }

            DesfazerArquivos();   // começa sempre dos arquivos originais
            try
            {
                var settings = Path.Combine(pasta, "settings.xml");
                if (gamepad && File.Exists(settings)) LigarSegundaTela(settings, monitor);
                if (controle != null)
                {
                    Directory.CreateDirectory(Pasta);
                    bool existia = File.Exists(arqControle);
                    if (existia) File.Copy(arqControle, Path.Combine(Pasta, "controller0-antes.xml"), true);
                    _est.Controle = arqControle; _est.ControleExistia = existia; _est.ControleNosso = controle; Guardar();
                    File.WriteAllText(arqControle, controle);
                }
            }
            catch (Exception ex) { Log.Error("GamePad do Cemu: preparar arquivos", ex); DesfazerArquivos(); }

            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var novo = Process.Start(psi);
            Log.Info("GamePad do Cemu: Cemu reaberto");
            _jogoTratado = novo.Id + "|" + id;

            // espera o jogo aparecer (jogos grandes demoram para carregar)
            for (int i = 0; i < 180 && !_parar; i++)
            {
                if (novo.HasExited)
                {
                    Log.Warn("GamePad do Cemu: o Cemu fechou ao reabrir");
                    ToastWindow.Mostrar("O Cemu fechou", "Abra o jogo de novo. Os controles do Cemu voltaram a ser os de antes.", "⚠");
                    return false;
                }
                if (JogoAberto(novo.Id) != null) return true;
                Thread.Sleep(250);
            }
            return !_parar;
        }

        /// <summary>Mesmo comando de antes se o jogo veio no comando (-g); senão, abre pelo código do jogo (-t). Sempre em tela cheia (-f).</summary>
        static List<string> ArgumentosParaReabrir(int pid, string id)
        {
            var antes = LinhaDeComando(pid).Skip(1).ToList();
            bool temJogo = antes.Any(a => a == "-g" || a == "--game" || a.StartsWith("--game=") || a == "-t" || a == "--title-id" || a.StartsWith("--title-id="));
            if (!temJogo) { antes.Add("-t"); antes.Add(id); }
            if (!antes.Contains("-f") && !antes.Contains("--fullscreen")) antes.Add("-f");
            return antes;
        }

        static List<string> LinhaDeComando(int pid)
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

        // ---------- arquivos do Cemu ----------
        /// <summary>Onde o Cemu guarda as configurações: pasta "portable" ao lado do .exe, ao lado do .exe (versões antigas) ou %APPDATA%\Cemu.</summary>
        public static string PastaDoCemu(string exe = null)
        {
            exe ??= Cfg.CemuExe;
            var dir = string.IsNullOrEmpty(exe) ? "" : Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "portable"))) return Path.Combine(dir, "portable");
                if (File.Exists(Path.Combine(dir, "settings.xml"))) return dir;
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cemu");
        }

        public static List<PerfilCemu> Perfis(string pasta = null)
        {
            var l = new List<PerfilCemu>();
            var dir = Path.Combine(pasta ?? PastaDoCemu(), "controllerProfiles");
            if (!Directory.Exists(dir)) return l;
            foreach (var f in Directory.GetFiles(dir, "*.xml"))
            {
                var nome = Path.GetFileNameWithoutExtension(f);
                if (Regex.IsMatch(nome, @"^controller\d$", RegexOptions.IgnoreCase)) continue;   // os controles em uso, não são perfis
                try
                {
                    var x = File.ReadAllText(f);
                    l.Add(new PerfilCemu(nome, Regex.Match(x, "<type>(.*?)</type>").Groups[1].Value, Regex.Match(x, "<api>(.*?)</api>").Groups[1].Value));
                }
                catch { }
            }
            return l.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>O perfil que será usado. null = não trocar o controle.</summary>
        public static PerfilCemu PerfilEscolhido(bool gamepad, string pasta = null)
        {
            var quer = gamepad ? Cfg.PerfilGamepad : Cfg.PerfilPro;
            if (quer == "-") return null;
            var todos = Perfis(pasta);
            var p = todos.FirstOrDefault(x => x.Nome.Equals(quer, StringComparison.OrdinalIgnoreCase));
            if (p != null) return p;
            // sozinho: para o GamePad prefere XInput (é o controle que o Sunshine cria quando o Switch conecta)
            return todos.Where(x => gamepad ? x.EhGamepad : x.EhPro).OrderBy(x => x.Api == "XInput" ? 0 : x.Api == "Keyboard" ? 2 : 1).FirstOrDefault();
        }

        static string MontarControle(string pasta, bool gamepad, int slot)
        {
            var p = PerfilEscolhido(gamepad, pasta);
            if (p == null) return null;
            var x = File.ReadAllText(Path.Combine(pasta, "controllerProfiles", p.Nome + ".xml"));
            // o controle do Switch pode não ser o "Controller 1": usa o número do controle que apertou A
            if (gamepad && slot >= 0 && p.Api == "XInput" && Regex.Matches(x, "<controller>").Count == 1)
            {
                x = Regex.Replace(x, @"<uuid>\d</uuid>", "<uuid>" + slot + "</uuid>");
                x = Regex.Replace(x, @"<display_name>Controller \d</display_name>", "<display_name>Controller " + (slot + 1) + "</display_name>");
            }
            return x;
        }

        static readonly string[] NosDaTela = { "open_pad", "pad_position", "pad_size", "pad_maximized" };
        static string No(string xml, string nome) => Regex.Match(xml, $"<{nome}>.*?</{nome}>", RegexOptions.Singleline).Value;

        static void LigarSegundaTela(string arq, string monitor)
        {
            var x = File.ReadAllText(arq);
            var antes = NosDaTela.Select(n => (n, v: No(x, n))).Where(t => t.v != "").ToDictionary(t => t.n, t => t.v);
            if (!antes.ContainsKey("open_pad")) { Log.Warn("GamePad do Cemu: settings.xml sem open_pad"); return; }
            Directory.CreateDirectory(Pasta);
            File.Copy(arq, Path.Combine(Pasta, "settings-antes.xml"), true);
            _est.Settings = arq; _est.SettingsAntes = antes; Guardar();
            var r = DisplayService.Retangulo(monitor) ?? (0, 0, 1280, 720);
            void Por(string no, string dentro) { if (antes.TryGetValue(no, out var v)) x = x.Replace(v, $"<{no}>{dentro}</{no}>"); }
            Por("open_pad", "true");
            Por("pad_position", $"<x>{r.x + 40}</x><y>{r.y + 40}</y>");
            Por("pad_size", $"<x>{Math.Min(1280, r.w - 80)}</x><y>{Math.Min(720, r.h - 80)}</y>");
            Por("pad_maximized", "false");
            File.WriteAllText(arq, x);
        }

        /// <summary>Devolve settings.xml (só o que trocamos) e controller0.xml. Só com o Cemu fechado: ele regrava o settings.xml ao sair.</summary>
        static void DesfazerArquivos()
        {
            try
            {
                if (_est.Settings != "" && File.Exists(_est.Settings))
                {
                    var x = File.ReadAllText(_est.Settings);
                    foreach (var kv in _est.SettingsAntes) { var agora = No(x, kv.Key); if (agora != "") x = x.Replace(agora, kv.Value); }
                    File.WriteAllText(_est.Settings, x);
                }
                _est.Settings = ""; _est.SettingsAntes = new();
                if (_est.Controle != "")
                {
                    // se a pessoa mexeu nos controles dentro do Cemu durante o jogo, o que ela fez fica
                    bool nosso = File.Exists(_est.Controle) && Igualar(File.ReadAllText(_est.Controle)) == Igualar(_est.ControleNosso);
                    var antes = Path.Combine(Pasta, "controller0-antes.xml");
                    if (nosso && _est.ControleExistia && File.Exists(antes)) File.Copy(antes, _est.Controle, true);
                    else if (nosso && !_est.ControleExistia) File.Delete(_est.Controle);
                }
                _est.Controle = ""; _est.ControleNosso = "";
                Guardar();
            }
            catch (Exception ex) { Log.Error("GamePad do Cemu: devolver arquivos", ex); }
        }

        static void DesfazerTudo()
        {
            DesfazerArquivos();
            if (_est.TelasAntes.Count > 0)
            {
                // só mexe se as telas ainda estão como nós deixamos (se a pessoa trocou de modo, vale o que ela fez)
                var agora = DisplayService.Listar().Where(t => t.Ativa).Select(t => t.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (Cfg.ApagarMonitorDepois && agora.SetEquals(_est.TelasDepois))
                {
                    var r = DisplayService.AplicarLayout(new LayoutTelas { Nome = "Antes do GamePad", TelasAtivas = _est.TelasAntes });
                    if (r.ok && _est.PrincipalAntes != "") DisplayService.TornarPrincipal(_est.PrincipalAntes);
                    Log.Info("GamePad do Cemu: telas devolvidas: " + r.msg);
                }
                _est.TelasAntes = new(); _est.TelasDepois = new(); _est.PrincipalAntes = "";
            }
            Guardar();
        }

        // ---------- telas ----------
        /// <summary>Tela que vira o GamePad: a escolhida; senão a que o Sunshine transmite; senão a primeira que não é a principal. "" = nenhuma.</summary>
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
            _est.TelasAntes = ativas; _est.TelasDepois = depois; _est.PrincipalAntes = principal; Guardar();
            var r = DisplayService.AplicarLayout(new LayoutTelas { Nome = "GamePad do Cemu", TelasAtivas = depois });
            if (!r.ok) { _est.TelasAntes = new(); _est.TelasDepois = new(); Guardar(); return r; }
            if (principal != "") DisplayService.TornarPrincipal(principal);   // a TV continua sendo a tela do jogo
            return r;
        }

        static (int x, int y, int w, int h)? RetanguloDaJanela(IntPtr h)
        {
            try { var b = System.Windows.Forms.Screen.FromHandle(h).Bounds; return (b.X, b.Y, b.Width, b.Height); } catch { return null; }
        }

        /// <summary>Espera a janela "GamePad View" e deixa sem bordas, do tamanho do monitor.</summary>
        static void PorPadEmTelaCheia(string monitor)
        {
            for (int i = 0; i < 80 && !_parar; i++, Thread.Sleep(250))
                foreach (var pid in PidsCemu())
                {
                    var pad = JanelaPad(pid);
                    var r = DisplayService.Retangulo(monitor);
                    if (pad == null || r == null) continue;
                    var (x, y, w, h) = r.Value;
                    Native.ShowWindow(pad.H, Native.SW_RESTORE);
                    Native.SetWindowLong(pad.H, GWL_STYLE, Native.GetWindowLong(pad.H, GWL_STYLE) & ~(WS_CAPTION | WS_THICKFRAME));
                    for (int k = 0; k < 3; k++)   // repete: ao trocar de monitor o Cemu pode se redimensionar sozinho
                    {
                        SetWindowPos(pad.H, IntPtr.Zero, x, y, w, h, 0x0020 | 0x0040);   // FRAMECHANGED | SHOWWINDOW
                        Thread.Sleep(300);
                        if (GetWindowRect(pad.H, out var f) && f.L == x && f.T == y && f.R - f.L == w && f.B - f.T == h) break;
                    }
                    Log.Info($"GamePad do Cemu: segunda tela em {x},{y} {w}x{h}");
                    return;
                }
            Log.Warn("GamePad do Cemu: a janela GamePad View não apareceu");
        }

        // ---------- situação do Switch / Sunshine ----------
        static string StatusDoSwitch()
        {
            var s = SunshineInfo.Ler();
            if (!s.Aberto) return "⚠  O Sunshine não está aberto no PC";
            return s.Conectado ? "✔  Switch conectado pelo Moonlight" : "Esperando o Switch conectar pelo Moonlight…";
        }
    }

    /// <summary>O que dá para saber do Sunshine sem senha: se está aberto, qual tela transmite e se alguém está conectado (pelo log dele). Só leitura.</summary>
    public sealed class SunshineInfo
    {
        public bool Instalado { get; private set; }
        public bool Aberto { get; private set; }
        public string Monitor { get; private set; } = "";
        public bool Conectado { get; private set; }

        public static SunshineInfo Ler()
        {
            var i = new SunshineInfo();
            try
            {
                var ps = Process.GetProcessesByName("sunshine"); i.Aberto = ps.Length > 0; foreach (var p in ps) p.Dispose();
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sunshine", "config");
                i.Instalado = i.Aberto || Directory.Exists(dir);
                var conf = Path.Combine(dir, "sunshine.conf"); var log = Path.Combine(dir, "sunshine.log");
                if (!File.Exists(log)) return i;
                string texto;
                using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs)) texto = r.ReadToEnd();
                var id = File.Exists(conf) ? Regex.Match(File.ReadAllText(conf), @"^\s*output_name\s*=\s*(\S+)", RegexOptions.Multiline).Groups[1].Value : "";
                if (id != "")
                {
                    int p = texto.LastIndexOf("\"device_id\": \"" + id, StringComparison.OrdinalIgnoreCase);
                    if (p >= 0) i.Monitor = Regex.Match(texto.Substring(p, Math.Min(600, texto.Length - p)), "\"friendly_name\": \"(.*?)\"").Groups[1].Value;
                }
                i.Conectado = i.Aberto && texto.LastIndexOf("CLIENT CONNECTED", StringComparison.Ordinal) > texto.LastIndexOf("CLIENT DISCONNECTED", StringComparison.Ordinal);
            }
            catch (Exception ex) { Log.Warn("Sunshine: " + ex.Message); }
            return i;
        }
    }
}
