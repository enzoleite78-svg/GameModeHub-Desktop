// ======================================================================================================
//  ARQUIVO: Services/HdrJogosService.cs
//  HDR automatico por jogo: a cada 1,5 s olha os processos; se algum esta dentro de uma pasta de jogo conhecida, liga o HDR da tela e desliga quando o jogo fecha.
//  Fontes das pastas: GameLibraryService + pastas escolhidas pelo usuario. ProgramasNaoSaoJogos exclui Wallpaper Engine e similares. Tela: Views/HdrJogosView.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    /// <summary>
    /// NOVO 4.8: HDR automático por jogo. O Windows não liga o HDR sozinho quando um jogo abre, então o
    /// GameModeHub observa os programas abertos: se abrir um .exe de dentro da pasta de um jogo marcado,
    /// liga o HDR; quando o jogo fecha, desliga — só nas telas em que foi ele que ligou.
    /// </summary>
    public static class HdrJogosService
    {
        private static Timer _timer;
        private static readonly object _trava = new();
        private static List<JogoInstalado> _jogos;
        private static DateTime _jogosEm = DateTime.MinValue;
        private static readonly Dictionary<int, (string nome, JogoInstalado jogo)> _vistos = new();
        private static bool _emJogo;
        private static DateTime _ultimoVisto = DateTime.MinValue;

        public static string JogoAtual { get; private set; } = "";
        public static event Action Mudou;

        private static HdrJogosConfig Cfg => ConfigService.Atual.HdrJogos ??= new HdrJogosConfig();

        // programas que ficam na pasta do jogo mas não são o jogo
        private static readonly string[] NaoSaoJogo =
            { "unitycrashhandler", "crashreport", "crashhandler", "crashpad", "vc_redist", "vcredist", "dxsetup", "dotnet", "unins", "setup", "installer", "redist", "easyanticheat", "beservice", "cefsharp", "webhelper" };

        private static readonly string[] PastasQueNaoSaoJogo =
            { "Steamworks Shared", "Steam Controller Configs", "SteamVR", "Steamworks Common Redistributables", "_CommonRedist", "DirectXRedist", "Epic Online Services", "Launcher" };

        // programas vendidos na Steam que não são jogos (ficam abertos o tempo todo e deixariam o HDR sempre ligado)
        private static readonly string[] ProgramasNaoSaoJogos =
            { "Wallpaper Engine", "MyDockFinder", "Lossless Scaling", "Soundpad", "3DMark", "OBS Studio", "VTube Studio", "Blender", "RTSS", "SteamVR", "Crosshair X", "Borderless Gaming" };

        // ---------- lista de jogos ----------
        public static List<JogoInstalado> Jogos(bool forcar = false)
        {
            lock (_trava)
            {
                if (!forcar && _jogos != null && (DateTime.UtcNow - _jogosEm).TotalMinutes < 5) return _jogos;
                var porPasta = new Dictionary<string, JogoInstalado>(StringComparer.OrdinalIgnoreCase);
                void Juntar(JogoInstalado j)
                {
                    var p = Normalizar(j.Pasta);
                    if (p.Length == 0 || !PastaSegura(p) || !Directory.Exists(p)) return;
                    if (ProgramasNaoSaoJogos.Any(n => j.Nome.StartsWith(n, StringComparison.OrdinalIgnoreCase))) return;
                    if (!porPasta.ContainsKey(p)) porPasta[p] = j;
                }
                // Steam (todas as bibliotecas, em qualquer HD/SSD), Epic e GOG
                foreach (var j in GameLibraryService.Listar(forcar)) Juntar(j);
                foreach (var pasta in Cfg.Pastas.ToList())
                {
                    try { foreach (var j in DaPasta(pasta)) Juntar(j); }
                    catch (Exception ex) { Log.Warn("Pasta de jogos " + pasta + ": " + ex.Message); }
                }
                _jogos = porPasta.Values.OrderBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
                _jogosEm = DateTime.UtcNow;
                _vistos.Clear();
                return _jogos;
            }
        }

        /// <summary>Jogos dentro de uma pasta escolhida à mão (biblioteca Steam, pasta da Epic, do GOG…).</summary>
        private static IEnumerable<JogoInstalado> DaPasta(string pasta)
        {
            if (!Directory.Exists(pasta)) yield break;
            var raiz = pasta;
            foreach (var c in new[] { Path.Combine(pasta, "steamapps", "common"), Path.Combine(pasta, "common") })
                if (Directory.Exists(c)) { raiz = c; break; }
            var opcoes = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            bool TemExe(string d) => Directory.EnumerateFiles(d, "*.exe", opcoes).Any();
            bool achou = false;
            foreach (var d in Directory.GetDirectories(raiz))
            {
                var nome = Path.GetFileName(d);
                if (PastasQueNaoSaoJogo.Contains(nome, StringComparer.OrdinalIgnoreCase) || nome.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) || nome.StartsWith("$")) continue;
                if (!TemExe(d)) continue;
                achou = true;
                yield return new JogoInstalado { Id = "pasta:" + d.ToLowerInvariant(), Nome = nome, Loja = "Pasta", Pasta = d };
            }
            // a pasta escolhida é a de um jogo só
            if (!achou && Directory.EnumerateFiles(raiz, "*.exe").Any())
                yield return new JogoInstalado { Id = "pasta:" + raiz.ToLowerInvariant(), Nome = Path.GetFileName(Normalizar(raiz)), Loja = "Pasta", Pasta = raiz };
        }

        private static string Normalizar(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return "";
            try { return Path.GetFullPath(p.Replace('/', '\\')).TrimEnd('\\'); } catch { return ""; }
        }

        /// <summary>Recusa pastas grandes demais (disco inteiro, Windows, Arquivos de Programas…), que pegariam qualquer programa.</summary>
        public static bool PastaSegura(string p)
        {
            p = Normalizar(p);
            if (p.Length <= 3) return false;
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (p.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return false;
            return !new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            }.Any(x => p.Equals(x, StringComparison.OrdinalIgnoreCase));
        }

        public static bool Marcado(string id) => !Cfg.Jogos.TryGetValue(id, out var v) || v;

        public static void Marcar(string id, bool ligar)
        {
            Cfg.Jogos[id] = ligar;
            ConfigService.Salvar();
        }

        // ---------- ligar / desligar a vigia ----------
        public static void Iniciar()
        {
            // TelasLigadas sobrando = o app fechou no meio de um jogo: a vigia desliga o HDR
            if (!Cfg.Ativo && Cfg.TelasLigadas.Count == 0) return;
            _timer ??= new Timer(_ => Verificar(), null, 2000, Timeout.Infinite);
        }

        public static void DefinirAtivo(bool ativo)
        {
            Cfg.Ativo = ativo;
            ConfigService.Salvar();
            if (ativo) Iniciar();
            else Parar();
            Mudou?.Invoke();
        }

        /// <summary>Para a vigia e devolve o HDR ao estado de antes.</summary>
        public static void Parar()
        {
            lock (_trava)
            {
                _timer?.Dispose(); _timer = null;
                Desligar();
                _emJogo = false; JogoAtual = ""; _vistos.Clear();
            }
        }

        private static void Verificar()
        {
            try
            {
                var jogos = Jogos();   // fora da trava longa: pode demorar na primeira vez
                lock (_trava)
                {
                    if (_timer == null) return;
                    var achado = Cfg.Ativo ? Procurar(jogos) : null;
                    if (achado != null)
                    {
                        _ultimoVisto = DateTime.UtcNow;
                        if (!_emJogo) { _emJogo = true; Ligar(achado); }
                        if (JogoAtual != achado.Nome) { JogoAtual = achado.Nome; Mudou?.Invoke(); }
                    }
                    // espera um pouco antes de desligar: alguns jogos fecham o iniciador e abrem outro .exe
                    else if ((_emJogo || Cfg.TelasLigadas.Count > 0) && (DateTime.UtcNow - _ultimoVisto).TotalSeconds > 10)
                    {
                        _emJogo = false; JogoAtual = "";
                        Desligar();
                        Mudou?.Invoke();
                    }
                }
            }
            catch (Exception ex) { Log.Warn("HDR dos jogos: " + ex.Message); }
            finally
            {
                lock (_trava) _timer?.Change(1500, Timeout.Infinite);
            }
        }

        /// <summary>De qual jogo é este programa? (null = de nenhum; ignora instaladores e ajudantes). Usado também pelo Otimizador.</summary>
        public static JogoInstalado JogoDoProcesso(string nome, string caminho, List<JogoInstalado> jogos)
        {
            if (string.IsNullOrEmpty(caminho) || NaoSaoJogo.Any(nome.ToLowerInvariant().Contains)) return null;
            if (caminho.IndexOf(@"\_CommonRedist\", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            return jogos.FirstOrDefault(j => caminho.StartsWith(Normalizar(j.Pasta) + "\\", StringComparison.OrdinalIgnoreCase));
        }

        private static JogoInstalado Procurar(List<JogoInstalado> jogos)
        {
            JogoInstalado achado = null;
            var vivos = new HashSet<int>();
            var pastas = jogos.Select(j => (jogo: j, prefixo: Normalizar(j.Pasta) + "\\")).ToList();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    vivos.Add(p.Id);
                    var nome = p.ProcessName;
                    if (!_vistos.TryGetValue(p.Id, out var v) || v.nome != nome)
                    {
                        JogoInstalado dono = null;
                        var minusculo = nome.ToLowerInvariant();
                        if (!NaoSaoJogo.Any(minusculo.Contains))
                        {
                            var caminho = ProcessService.CaminhoDoProcesso(p.Id);
                            if (caminho.Length > 0 && caminho.IndexOf(@"\_CommonRedist\", StringComparison.OrdinalIgnoreCase) < 0)
                                dono = pastas.FirstOrDefault(x => caminho.StartsWith(x.prefixo, StringComparison.OrdinalIgnoreCase)).jogo;
                        }
                        v = (nome, dono);
                        _vistos[p.Id] = v;
                    }
                    if (achado == null && v.jogo != null && Marcado(v.jogo.Id)) achado = v.jogo;
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (var morto in _vistos.Keys.Where(k => !vivos.Contains(k)).ToList()) _vistos.Remove(morto);
            return achado;
        }

        private static void Ligar(JogoInstalado jogo)
        {
            int n = 0;
            foreach (var t in DisplayService.Listar().Where(t => t.Ativa && t.HdrSuportado && !t.HdrLigado))
            {
                if (!DisplayService.DefinirHdr(t.Path, true)) continue;
                if (!Cfg.TelasLigadas.Contains(t.Path)) Cfg.TelasLigadas.Add(t.Path);
                n++;
            }
            if (n == 0) return;   // já estava ligado, ou nenhuma tela suporta
            ConfigService.SalvarAgora();
            Log.Info("HDR ligado para o jogo: " + jogo.Nome);
            if (ConfigService.Atual.MostrarAvisos) ToastWindow.Mostrar("HDR ligado", jogo.Nome, "✨");
        }

        private static void Desligar()
        {
            if (Cfg.TelasLigadas.Count == 0) return;
            foreach (var tela in Cfg.TelasLigadas) DisplayService.DefinirHdr(tela, false);
            Cfg.TelasLigadas.Clear();
            ConfigService.SalvarAgora();
            Log.Info("HDR desligado (jogo fechado)");
        }
    }
}
