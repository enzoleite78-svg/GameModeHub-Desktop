// ======================================================================================================
//  ARQUIVO: App.xaml.cs
//  INICIO DO APP: instancia unica (mutex; GMH_INSTANCIA_TESTE cria 2a copia de teste), argumentos de linha de comando (--minimizado, --modo <id>, --aplicar-atualizacao, --reaberto),
//  inicia servidor do celular (ControlServer), Beacon, controle (GamepadService), atalhos globais, bandeja (icone ao lado do relogio) e verificacao automatica de atualizacao. Sair() encerra tudo.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Server;
using GameModeHub.Services;
using GameModeHub.Views;
using Hardcodet.Wpf.TaskbarNotification;

namespace GameModeHub
{
    public partial class App : Application
    {
        public static ControlServer Servidor { get; private set; }
        public static Beacon Farol { get; private set; }
        public static GamepadService Controle { get; private set; }
        public static HotkeyService Atalhos { get; private set; }
        public static MainWindow Principal { get; private set; }
        public static TvWindow Tv { get; private set; }
        /// <summary>Atalhos que o Windows recusou (já usados por outro programa) no último registro.</summary>
        public static List<string> UltimasFalhasAtalhos { get; private set; } = new();
        public static event Action CelularPareou;

        private Mutex _unica;
        private bool _donoDoMutex;
        private EventWaitHandle _mostrar;
        private static TaskbarIcon _bandeja;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // NOVO 3.4.14: este .exe é a versão nova baixada pelo botão Atualizar: só troca o arquivo e sai
            if (e.Args.Contains("--aplicar-atualizacao"))
            {
                var erro = UpdateService.AplicarTroca(e.Args);
                if (erro != null) MessageBox.Show("A atualização não foi concluída: " + erro + "\n\nO " + AppInfo.Nome + " antigo foi mantido. Baixe a versão nova pela página de releases.", "" + AppInfo.Nome + "", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown();
                return;
            }

            // só uma cópia: se já tem uma aberta, só traz ela para frente (ou repassa o comando do atalho)
            _unica = new Mutex(true, "GameModeHub.Unica" + (Environment.GetEnvironmentVariable("GMH_INSTANCIA_TESTE") ?? ""), out bool primeira);
            _mostrar = new EventWaitHandle(false, EventResetMode.AutoReset, "GameModeHub.Mostrar" + (Environment.GetEnvironmentVariable("GMH_INSTANCIA_TESTE") ?? ""));
            if (!primeira && e.Args.Contains("--reaberto"))
            {
                // CORREÇÃO 4.1: "Reabrir como administrador" abria a cópia nova enquanto a antiga ainda estava aberta,
                // e a nova se fechava achando que era duplicada. Agora espera a antiga sair.
                try { primeira = _unica.WaitOne(10000); } catch (AbandonedMutexException) { primeira = true; }
            }
            if (!primeira) { RepassarParaAberto(e.Args); Shutdown(); return; }
            _donoDoMutex = true;
            new Thread(() => { while (_mostrar.WaitOne()) Dispatcher.BeginInvoke(new Action(MostrarPrincipal)); }) { IsBackground = true, Name = "GMH-Mostrar" }.Start();

            DispatcherUnhandledException += (s, a) => { Log.Error("Erro não tratado (UI)", a.Exception); a.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Log.Error("Erro fatal", a.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (s, a) => { Log.Error("Erro em tarefa", a.Exception); a.SetObserved(); };

            ConfigService.Carregar();
            var c = ConfigService.Atual;
            UpdateService.LimparTemporarios();   // NOVO 3.4.14: apaga o .exe baixado numa atualização anterior
            Log.Info($"Iniciado v{AppInfo.Versao} | portátil={Paths.Portable} | admin={SystemService.EhAdmin()} | dados={Paths.DataDir}");
#if !LITE
            AddonService.Carregar();          // NOVO 4.3: antes do tema (o tema pode vir de um addon)
            TemaPacoteService.Carregar();     // NOVO 4.4: pacotes de tema baixados
            RecursosService.Preparar();       // 3.4.34: opções de instalação (e o addon do Cemu que virou parte do app)
            ComponenteService.IniciarAutomatico();   // NOVO 4.4: liga o que pede para rodar junto (ex.: sincronização do EmuSync)
#endif
            ThemeService.AplicarTema(c.Tema);
            ThemeService.AplicarAccent(AppInfo.Lite ? "#3DDC84" : c.Accent);
            ModeService.Inicializar();
            SystemService.SincronizarIniciarComWindows();
            HdrJogosService.Iniciar();   // NOVO 4.8: HDR automático quando um jogo abre (3.4.29: também na Lite)
#if !LITE
            SegundaTelaService.Iniciar();   // 3.4.34: só vigia os emuladores se a Segunda Tela estiver ligada
#endif

            // serviços
            IniciarServidor();
            Farol = new Beacon(); Farol.Iniciar();
            Controle = new GamepadService { VibracaoAtiva = c.VibrarControle };
            _ = AtalhosControle.Lista;                 // cria os atalhos de fábrica na primeira vez
            ModoMouseService.CarregarJogos();
            Controle.Atalho += a => Task.Run(() => AtalhosControle.Executar(a));   // NOVO 3.4.19: atalhos configuráveis
            Controle.Iniciar();
            Atalhos = new HotkeyService(); Atalhos.Iniciar();

            ModeService.Aviso += (t, m) => { if (ConfigService.Atual.MostrarAvisos) ToastWindow.Mostrar(t, m); };
            ModeService.ModoAtivoMudou += _ =>
            {
                Controle?.Vibrar(220);
                Dispatcher.BeginInvoke(new Action(MontarMenuBandeja));
            };
            ConfigService.PerfilMudou += () => Dispatcher.BeginInvoke(new Action(() => { RegistrarAtalhos(); MontarMenuBandeja(); }));

            Principal = new MainWindow();
            CriarBandeja();
            var falhas = RegistrarAtalhos();

            bool minimizado = (e.Args.Contains("--minimizado") || e.Args.Contains("--minimized")) && c.IniciarMinimizado;
            if (!minimizado) Principal.Show();
            if (falhas.Count > 0)
                ToastWindow.Mostrar("Alguns atalhos de teclado não funcionaram", "Já usados por outro programa: " + string.Join(", ", falhas), "⚠");

            ExecutarArgumentos(e.Args);
            VerificarAtualizacaoAutomatica();
        }

        // ================= LINHA DE COMANDO (atalhos da área de trabalho) =================
        private static string RotaDosArgumentos(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--modo" && i + 1 < args.Length) return "/modo/" + Uri.EscapeDataString(args[i + 1]);
                if (args[i] == "--restaurar") return "/restaurar";
                if (args[i] == "--tv") return "/tv";
            }
            return null;
        }

        /// <summary>NOVO 4.1: o atalho "GameModeHub - Jogar na TV" da área de trabalho manda o comando para o app já aberto.</summary>
        private void RepassarParaAberto(string[] args)
        {
            var rota = RotaDosArgumentos(args);
            if (rota == null) { _mostrar.Set(); return; }
            try
            {
                ConfigService.Carregar();   // só para ler a porta e o token deste PC
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
                var req = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{ConfigService.Atual.Porta}{rota}");
                req.Headers.Add("X-GMH-Token", ConfigService.Atual.Token);
                var t = Task.Run(() => http.SendAsync(req));
                if (!t.Wait(5000) || !t.Result.IsSuccessStatusCode) _mostrar.Set();
            }
            catch { _mostrar.Set(); }
        }

        private void ExecutarArgumentos(string[] args)
        {
            var rota = RotaDosArgumentos(args);
            if (rota == null) return;
            Task.Run(async () =>
            {
                await Task.Delay(1500);   // deixa o app terminar de abrir
                if (rota == "/tv") { _ = Dispatcher.BeginInvoke(new Action(AbrirTv)); return; }
                if (rota == "/restaurar") { ModeService.Restaurar(); return; }
                var id = Uri.UnescapeDataString(rota.Substring(6));
                var m = ConfigService.Perfil.Modos.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                if (m != null) ModeService.Ativar(m.Id);
                else ToastWindow.Mostrar("Modo não encontrado", "O atalho aponta para um modo que não existe mais neste perfil.", "⚠");
            });
        }

        // ================= SERVIDOR =================
        private static void IniciarServidor()
        {
            Servidor = new ControlServer();
            Servidor.CelularPareado += n => { ToastWindow.Mostrar("Celular pareado", n, "📱"); CelularPareou?.Invoke(); };
            Servidor.PedirModoTv += () => Current.Dispatcher.BeginInvoke(new Action(AbrirTv));
            Servidor.Iniciar();
        }

        public static void ReiniciarServidor()
        {
            try { Servidor?.Dispose(); } catch { }
            IniciarServidor();
        }

        // ================= ATALHOS / COMBOS =================
        /// <summary>Registra todos os atalhos globais. Retorna os que o Windows recusou (em uso por outro programa).</summary>
        public static List<string> RegistrarAtalhos()
        {
            var falhas = new List<string>();
            if (Atalhos == null) return falhas;
            Atalhos.LimparTudo();
            var c = ConfigService.Atual;
            void Reg(string tecla, string desc, Action acao)
            {
                if (string.IsNullOrWhiteSpace(tecla)) return;
                if (!Atalhos.Registrar(tecla, acao)) falhas.Add($"{tecla} ({desc})");
            }
            foreach (var m in ConfigService.Perfil.Modos.ToList())
            {
                var id = m.Id;
                Reg(m.TeclaAtalho, m.Nome, () => ModeService.Ativar(id));
            }
            Reg(c.TeclaRestaurar, "Restaurar", () => ModeService.Restaurar());
            Reg(c.TeclaFecharJogo, "Fechar jogo", FecharJogoTravado);
            Reg(c.TeclaModoTv, "Modo TV", () => Current.Dispatcher.BeginInvoke(new Action(AbrirTv)));
            UltimasFalhasAtalhos = falhas;
            return falhas;
        }

        public static void FecharJogoTravado()
        {
            var n = ProcessService.FecharJanelaAtiva();
            ToastWindow.Mostrar(n != null ? "Fechado: " + n : "Nada para fechar", n != null ? "O mouse foi destravado." : "A janela em foco é do sistema ou do próprio " + AppInfo.Nome + ".", n != null ? "🛑" : "ℹ");
        }

        // ================= JANELAS =================
        public static void MostrarPrincipal()
        {
            if (Principal == null) return;
            Principal.Show();
            if (Principal.WindowState == WindowState.Minimized) Principal.WindowState = WindowState.Normal;
            Principal.Activate();
            Principal.Topmost = true; Principal.Topmost = false;   // garante que aparece na frente
        }

        public static void AbrirTv()
        {
            if (Tv != null && Tv.IsVisible) { Tv.Activate(); return; }
            Tv = new TvWindow();
            Tv.Show();
            Tv.Activate();
        }

        // ================= BANDEJA =================
        private void CriarBandeja()
        {
            try
            {
                var info = GetResourceStream(new Uri("pack://application:,,,/icone.ico"));
                _bandeja = new TaskbarIcon
                {
                    Icon = new Icon(info.Stream),
                    ToolTipText = "" + AppInfo.Nome + "",
                    ContextMenu = new ContextMenu()
                };
                _bandeja.TrayMouseDoubleClick += (s, a) => MostrarPrincipal();
                _bandeja.TrayLeftMouseUp += (s, a) => MostrarPrincipal();     // MELHORIA 4.1: um clique já abre
                MontarMenuBandeja();
            }
            catch (Exception ex) { Log.Error("Bandeja", ex); }
        }

        /// <summary>MELHORIA 4.1: o menu da bandeja agora lista os modos (ativar com 1 clique) e mostra o modo atual.</summary>
        private static void MontarMenuBandeja()
        {
            if (_bandeja?.ContextMenu == null) return;
            var menu = _bandeja.ContextMenu;
            menu.Items.Clear();
            var perfil = ConfigService.Perfil;
            var ativo = perfil.Modos.FirstOrDefault(m => m.Id == ModeService.ModoAtivoId);
            _bandeja.ToolTipText = "" + AppInfo.Nome + " · " + (ativo != null ? "Modo: " + ativo.Nome : "Desktop normal");

            menu.Items.Add(new MenuItem { Header = ativo != null ? "● " + ativo.Nome : "Desktop normal", IsEnabled = false });
            menu.Items.Add(new Separator());

            var modos = new MenuItem { Header = "🎮   Ativar modo" };
            foreach (var m in perfil.Modos)
            {
                var id = m.Id;
                var mi = new MenuItem { Header = m.Nome + (string.IsNullOrWhiteSpace(m.TeclaAtalho) ? "" : "   (" + m.TeclaAtalho + ")"), IsChecked = m.Id == ModeService.ModoAtivoId };
                mi.Click += (s, a) => Task.Run(() => ModeService.Ativar(id));
                modos.Items.Add(mi);
            }
            if (perfil.Modos.Count == 0) modos.Items.Add(new MenuItem { Header = "Nenhum modo neste perfil", IsEnabled = false });
            menu.Items.Add(modos);

            if (ConfigService.Atual.Perfis.Count > 1)
            {
                var perfis = new MenuItem { Header = "👤   Perfil: " + perfil.Nome };
                foreach (var kv in ConfigService.Atual.Perfis)
                {
                    var chave = kv.Key;
                    var mi = new MenuItem { Header = kv.Value.Nome, IsChecked = chave == ConfigService.Atual.PerfilAtivo };
                    mi.Click += (s, a) => ConfigService.TrocarPerfil(chave);
                    perfis.Items.Add(mi);
                }
                menu.Items.Add(perfis);
            }

            void Item(string texto, Action acao) { var mi = new MenuItem { Header = texto }; mi.Click += (s, a) => acao(); menu.Items.Add(mi); }
            Item("↩   Restaurar desktop", () => Task.Run(() => ModeService.Restaurar()));
            Item("🔊   Trocar áudio (A ⇄ B)", () => Task.Run(() =>
            {
                var n = AudioService.Alternar();
                ToastWindow.Mostrar("Áudio", n ?? "Saída não encontrada — configure em Geral → Saídas de áudio", n != null ? "🔊" : "⚠");
            }));
            Item("📺   Modo TV (tela cheia)", AbrirTv);
            Item("💡   Acender todas as telas", () => Task.Run(() => { var r = DisplayService.AcenderTodas(); ToastWindow.Mostrar(r.ok ? "Todas as telas acesas" : "Não consegui", r.msg, r.ok ? "💡" : "⚠"); }));
            menu.Items.Add(new Separator());
            Item("Abrir " + AppInfo.Nome + "", MostrarPrincipal);
            Item("Sair", Sair);
        }

        public static void Sair()
        {
            try { ConfigService.SalvarAgora(); } catch { }
            Principal?.PermitirFechar();
            Current.Shutdown();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
#if !LITE
                if (_donoDoMutex) SegundaTelaService.Parar();   // 3.4.33: nunca deixa o jogo pausado nem o som mudo
                ComponenteService.Parar();      // NOVO 4.4: desliga programas integrados (ex.: motor do EmuSync)
#endif
                if (_donoDoMutex) HdrJogosService.Parar();   // NOVO 4.8: não deixa o HDR ligado
                Servidor?.Dispose(); Farol?.Dispose(); Controle?.Dispose(); Atalhos?.Dispose();
                _bandeja?.Dispose();
                if (_donoDoMutex) _unica?.ReleaseMutex();
            }
            catch { }
            base.OnExit(e);
        }

        // ================= ATUALIZAÇÕES =================
        private void VerificarAtualizacaoAutomatica()
        {
            var c = ConfigService.Atual;
            if (!c.VerificarAtualizacoes || (DateTime.Now - c.UltimaVerificacaoUpdate).TotalHours < 20) return;
            Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(12));
                var r = await UpdateService.Verificar();
                if (!r.Ok) return;
                ConfigService.Atual.UltimaVerificacaoUpdate = DateTime.Now; ConfigService.Salvar();
                if (!r.TemNova) return;
                Log.Info("Nova versão disponível: " + r.Versao);
                _ = Current.Dispatcher.BeginInvoke(new Action(() => Principal?.MostrarResultadoUpdate(r, false)));
                ToastWindow.Mostrar("Nova versão " + r.Versao + " disponível", "Veja em Geral → Atualizações.", "🎉");
            });
        }
    }
}
