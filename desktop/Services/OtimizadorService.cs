// ======================================================================================================
//  ARQUIVO: Services/OtimizadorService.cs
//  Otimizador por modo (silencioso/desempenho/turbo): prioridade alta de CPU para programas das pastas de jogos enquanto o modo esta ativo; Parar() devolve a prioridade Normal.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>
    /// NOVO 3.4.11: "Otimizador" de cada modo, inspirado nos perfis Silencioso / Desempenho / Turbo dos portáteis (ROG Ally).
    /// Combina o que o GameModeHub já faz (energia, RAM, fechar apps, avisos) e acrescenta a prioridade alta do jogo:
    /// enquanto o modo estiver ativo, programas dentro das pastas de jogos (Steam/Epic/GOG/pastas escolhidas) ganham
    /// prioridade alta de CPU; ao restaurar, voltam ao normal.
    /// </summary>
    public static class OtimizadorService
    {
        public const string Nenhum = "", Silencioso = "silencioso", Desempenho = "desempenho", Turbo = "turbo";

        public static readonly (string valor, string rotulo, string explica)[] Niveis =
        {
            (Nenhum, "Nenhum", "Só o que o modo já faz."),
            (Silencioso, "🔇  Silencioso", "Plano de energia Equilibrado (PC mais quieto e frio)."),
            (Desempenho, "⚡  Desempenho", "Alto desempenho + limpa a RAM + prioridade alta de CPU para o jogo."),
            (Turbo, "🚀  Turbo", "Tudo do Desempenho + fecha o que for seguro em segundo plano + silencia notificações do Windows.")
        };

        public static bool PedeDesempenho(ModoModel m) => m != null && (m.Otimizador == Desempenho || m.Otimizador == Turbo);
        public static bool PedeTurbo(ModoModel m) => m != null && m.Otimizador == Turbo;

        public static string Rotulo(string valor) => Niveis.FirstOrDefault(n => n.valor == (valor ?? "")).rotulo ?? "Nenhum";

        private static Timer _timer;
        private static readonly object _trava = new();
        private static readonly Dictionary<int, string> _ajustados = new();   // pid -> nome (para devolver ao normal)

        public static void Iniciar()
        {
            lock (_trava) { _timer ??= new Timer(_ => Verificar(), null, 1500, Timeout.Infinite); }
        }

        /// <summary>Para de vigiar e devolve a prioridade normal aos programas que foram mexidos.</summary>
        public static void Parar()
        {
            lock (_trava)
            {
                _timer?.Dispose(); _timer = null;
                foreach (var kv in _ajustados.ToList())
                {
                    try { using var p = Process.GetProcessById(kv.Key); if (!p.HasExited && p.ProcessName == kv.Value) p.PriorityClass = ProcessPriorityClass.Normal; }
                    catch { }
                }
                _ajustados.Clear();
            }
        }

        private static void Verificar()
        {
            try
            {
                var jogos = HdrJogosService.Jogos();
                lock (_trava)
                {
                    if (_timer == null) return;
                    var vivos = new HashSet<int>();
                    foreach (var p in Process.GetProcesses())
                    {
                        try
                        {
                            vivos.Add(p.Id);
                            if (_ajustados.ContainsKey(p.Id)) continue;
                            var jogo = HdrJogosService.JogoDoProcesso(p.ProcessName, ProcessService.CaminhoDoProcesso(p.Id), jogos);
                            if (jogo == null) continue;
                            p.PriorityClass = ProcessPriorityClass.High;
                            _ajustados[p.Id] = p.ProcessName;
                            Log.Info($"Otimizador: prioridade alta para {p.ProcessName} ({jogo.Nome})");
                        }
                        catch (Exception ex) { _ajustados[p.Id] = p.ProcessName; Log.Warn("Otimizador (sem permissão ou fechou): " + ex.Message); }   // anti-cheat pode recusar: não insiste
                        finally { p.Dispose(); }
                    }
                    foreach (var morto in _ajustados.Keys.Where(k => !vivos.Contains(k)).ToList()) _ajustados.Remove(morto);
                }
            }
            catch (Exception ex) { Log.Warn("Otimizador: " + ex.Message); }
            finally { lock (_trava) _timer?.Change(3000, Timeout.Infinite); }
        }
    }
}
