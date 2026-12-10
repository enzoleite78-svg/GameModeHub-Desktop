// ======================================================================================================
//  ARQUIVO: Services/ModoMouseService.cs
//  Controle como mouse fora dos jogos: liga sozinho quando a janela da frente e um dialogo (#32770), a area de trabalho ou janela comum; desliga em tela cheia/jogo.
//  Select+Start forca ligado ate trocar de programa. Config: ModoMouse, MouseAutomatico, MouseVelocidade, MouseNunca.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    /// <summary>
    /// NOVO 3.4.19: o controle vira mouse fora dos jogos.
    /// Automático: liga quando a janela da frente é "coisa de mouse" (área de trabalho, janela comum, caixa de erro
    /// em cima do Big Picture…) e desliga em jogos, telas cheias, emuladores e interfaces feitas para controle.
    /// O atalho (Select + Start) força ligar/desligar até você trocar de programa.
    /// </summary>
    public static class ModoMouseService
    {
        #region janela da frente
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        #endregion

        // interfaces e emuladores que se usam com o controle, mesmo em janela
        private static readonly string[] FeitosParaControle =
        {
            "retroarch", "playnite.fullscreenapp", "bigbox", "es-de", "emulationstation", "kodi", "moonlight", "dolphin", "pcsx2", "pcsx2-qt",
            "rpcs3", "cemu", "yuzu", "ryujinx", "sudachi", "suyu", "citron", "eden", "azahar", "citra", "ppsspp", "duckstation", "xemu", "xenia",
            "xenia_canary", "melonds", "mgba", "snes9x", "vita3k", "shadps4", "flycast", "redream", "gamebar", "xboxpcapp"
        };

        private static bool? _forcado;          // atalho: true = ligado na marra, false = desligado na marra
        private static string _forcadoEm = "";  // programa que estava na frente quando forçou
        private static DateTime _proxAnalise = DateTime.MinValue;
        private static string _frente = "";
        private static bool _automatico;
        private static double _restoX, _restoY, _rolagemY, _rolagemX;
        private static bool _esqApertado, _dirApertado;
        private static DateTime _ultimoQuadro = DateTime.UtcNow;
        private static List<JogoInstalado> _jogos = new();

        /// <summary>O controle está funcionando como mouse agora?</summary>
        public static bool Ativo { get; private set; }
        /// <summary>Explicação para a tela ("ligado: janela comum", "desligado: jogo em tela cheia"…).</summary>
        public static string Motivo { get; private set; } = "aguardando o controle";

        private static AppConfig C => ConfigService.Atual;

        public static void Alternar()
        {
            if (!C.ModoMouse) { ToastWindow.Mostrar("Modo mouse desligado", "Ligue em Controle e atalhos → Modo mouse.", "🖱"); return; }
            _forcado = !Ativo;
            _forcadoEm = _frente;
            _proxAnalise = DateTime.MinValue;
            App.Controle?.Vibrar(_forcado == true ? 160 : 60);
            ToastWindow.Mostrar(_forcado == true ? "Modo mouse LIGADO" : "Modo mouse desligado",
                _forcado == true ? AtalhosControle.Rotular("{A} = clique · {X} = botão direito · analógicos movem e rolam") : "O controle volta ao normal neste programa.", "🖱");
        }

        /// <summary>Chamado ~60 vezes por segundo pelo leitor do controle.</summary>
        public static void Quadro(ushort botoes, short lx, short ly, short rx, short ry, byte lt, byte rt, bool atalhoEmUso)
        {
            var agora = DateTime.UtcNow;
            double dt = Math.Clamp((agora - _ultimoQuadro).TotalSeconds, 0.001, 0.05);
            _ultimoQuadro = agora;

            if (!C.ModoMouse) { Desativar("desligado nas opções"); return; }
            if (agora >= _proxAnalise)
            {
                _proxAnalise = agora.AddMilliseconds(250);
                Analisar();
            }
            if (!Ativo) return;

            Mover(lx, ly, lt, rt, dt);
            Rolar(rx, ry, dt);

            // enquanto um atalho está sendo feito (ex.: Select + X), os botões não clicam
            if (atalhoEmUso) { Soltar(); _anteriores = botoes; return; }
            Segurar(ref _esqApertado, (botoes & (ushort)Botao.A) != 0, "left");
            Segurar(ref _dirApertado, (botoes & (ushort)Botao.X) != 0, "right");
            ushort novos = (ushort)(botoes & ~_anteriores);
            if ((novos & (ushort)Botao.B) != 0) InputService.TeclaEspecial("esc");
            if ((novos & (ushort)Botao.Y) != 0) InputService.TeclaEspecial("enter");
            Setas(botoes, novos, agora);
            _anteriores = botoes;
        }

        private static ushort _anteriores;
        private static DateTime _proxSeta;

        private static void Setas(ushort botoes, ushort novos, DateTime agora)
        {
            foreach (var (b, tecla) in new[] { (Botao.Cima, "up"), (Botao.Baixo, "down"), (Botao.Esq, "left"), (Botao.Dir, "right") })
            {
                if ((novos & (ushort)b) != 0) { InputService.TeclaEspecial(tecla); _proxSeta = agora.AddMilliseconds(380); }
                else if ((botoes & (ushort)b) != 0 && agora >= _proxSeta) { InputService.TeclaEspecial(tecla); _proxSeta = agora.AddMilliseconds(90); }
            }
        }

        private static void Segurar(ref bool estado, bool apertado, string botao)
        {
            if (apertado == estado) return;
            estado = apertado;
            InputService.Botao(botao, apertado);
        }

        private static void Soltar()
        {
            Segurar(ref _esqApertado, false, "left");
            Segurar(ref _dirApertado, false, "right");
        }

        private static void Desativar(string motivo)
        {
            Soltar();
            Ativo = false; Motivo = motivo;
        }

        /// <summary>Analógico com zona morta e curva: pouco empurrão = precisão, empurrão total = rápido.</summary>
        private static (double x, double y) Analogico(short x, short y)
        {
            double nx = x / 32767.0, ny = y / 32767.0, m = Math.Sqrt(nx * nx + ny * ny);
            const double zona = 0.18;
            if (m <= zona) return (0, 0);
            double f = Math.Min(1, (m - zona) / (1 - zona));
            f = f * f * 0.75 + f * 0.25;
            return (nx / m * f, ny / m * f);
        }

        private static void Mover(short lx, short ly, byte lt, byte rt, double dt)
        {
            var (x, y) = Analogico(lx, ly);
            if (x == 0 && y == 0) { _restoX = _restoY = 0; return; }
            double vel = 300 + Math.Clamp(C.MouseVelocidade, 1, 10) * 220;   // pixels por segundo no máximo
            if (rt > 60) vel *= 2.2;          // RT: turbo
            else if (lt > 60) vel *= 0.35;    // LT: precisão
            _restoX += x * vel * dt;
            _restoY += -y * vel * dt;
            int dx = (int)_restoX, dy = (int)_restoY;
            _restoX -= dx; _restoY -= dy;
            InputService.MoverMouse(dx, dy);
        }

        private static void Rolar(short rx, short ry, double dt)
        {
            var (x, y) = Analogico(rx, ry);
            _rolagemY = y == 0 ? 0 : _rolagemY + y * 1400 * dt;
            _rolagemX = x == 0 ? 0 : _rolagemX + x * 1000 * dt;
            // rolagem em passos de 1/4 de "clique" de roda (120)
            int py = (int)(_rolagemY / 30) * 30, px = (int)(_rolagemX / 30) * 30;
            if (py != 0) { InputService.Rolar(py); _rolagemY -= py; }
            if (px != 0) { InputService.RolarHorizontal(px); _rolagemX -= px; }
        }

        private static void Analisar()
        {
            try
            {
                var h = Native.GetForegroundWindow();
                if (h == IntPtr.Zero) { Resultado(false, "nenhuma janela na frente"); return; }
                Native.GetWindowThreadProcessId(h, out uint pid);
                var caminho = ProcessService.CaminhoDoProcesso((int)pid);
                var nome = caminho.Length > 0 ? Path.GetFileNameWithoutExtension(caminho) : "";
                if (nome.Length == 0) { try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); nome = p.ProcessName; } catch { } }

                // trocou de programa: o "forçado" pelo atalho vale só para onde foi usado
                if (!string.Equals(nome, _frente, StringComparison.OrdinalIgnoreCase))
                {
                    _frente = nome;
                    if (_forcado != null && !string.Equals(nome, _forcadoEm, StringComparison.OrdinalIgnoreCase)) _forcado = null;
                }
                if (_forcado != null) { Resultado(_forcado.Value, _forcado.Value ? "ligado pelo atalho" : "desligado pelo atalho"); return; }
                if (!C.MouseAutomatico) { Resultado(false, "automático desligado (use o atalho)"); return; }

                var classe = new StringBuilder(128);
                GetClassName(h, classe, classe.Capacity);
                var cl = classe.ToString();

                // caixas de aviso/erro do Windows pedem mouse, mesmo por cima de um jogo ou do Big Picture
                if (cl == "#32770") { Resultado(true, "caixa de aviso na tela"); return; }
                if (pid == (uint)Environment.ProcessId) { Resultado(false, "o " + AppInfo.Nome + " já funciona com o controle"); return; }
                if (cl is "Progman" or "WorkerW" or "Shell_TrayWnd") { Resultado(true, "área de trabalho"); return; }

                var menor = nome.ToLowerInvariant();
                if (C.MouseNunca.Any(n => string.Equals(n, nome, StringComparison.OrdinalIgnoreCase))) { Resultado(false, nome + " está na lista “nunca”"); return; }
                if (FeitosParaControle.Contains(menor)) { Resultado(false, nome + " é feito para controle"); return; }
                if (TelaCheia(h)) { Resultado(false, "programa em tela cheia (jogo, Big Picture, vídeo…)"); return; }
                if (HdrJogosService.JogoDoProcesso(nome, caminho, _jogos) != null) { Resultado(false, "jogo em janela"); return; }
                if (caminho.Length == 0) { Resultado(false, "programa protegido"); return; }
                Resultado(true, "janela comum (" + nome + ")");
            }
            catch (Exception ex) { Log.Warn("Modo mouse: " + ex.Message); Resultado(false, "erro ao ver a janela"); }
        }

        private static bool TelaCheia(IntPtr h)
        {
            // janela maximizada com barra de título (navegador, pasta) não é "tela cheia", mesmo com a barra de tarefas escondida
            if (IsZoomed(h) && (GetWindowLong(h, -16) & 0x00C00000) == 0x00C00000) return false;
            if (!GetWindowRect(h, out var r)) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
            var m = mi.rcMonitor;
            return r.L <= m.L && r.T <= m.T && r.R >= m.R && r.B >= m.B;
        }

        private static void Resultado(bool ativo, string motivo)
        {
            if (!ativo) Soltar();
            Ativo = ativo; Motivo = motivo;
        }

        /// <summary>Lista de pastas de jogos usada para não virar mouse em jogo em janela (carregada fora do laço do controle).</summary>
        public static void CarregarJogos()
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                try { _jogos = HdrJogosService.Jogos(); } catch (Exception ex) { Log.Warn("Modo mouse (jogos): " + ex.Message); }
            });
        }

        /// <summary>Controle desconectado ou app fechando: não deixa botão de mouse preso.</summary>
        public static void Parar() { Desativar("sem controle"); _forcado = null; }
    }
}
