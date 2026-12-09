// ======================================================================================================
//  ARQUIVO: Services/ComponenteService.cs
//  COMPONENTE integrado (EmuSync): baixa um .zip do GitHub com conferencia de SHA-256, liga o motor escondido preso a um Job Object (morre junto com o app), desliga ao sair.
//  Se a porta 5353 ja responde, usa o motor que ja roda ("externo"). Pasta de dados do motor (C:\ProgramData\.emusync-data) precisa de UAC (LiberarDados). So addons oficiais podem declarar componente.
//  Tela: Views/ComponentePageView.cs. Testes: GMH_COMPONENTE_TESTE=<zip local>, GMH_INSTANCIA_TESTE para abrir uma 2a copia.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>
    /// NOVO 4.4: baixa, confere e liga o "componente integrado" de um addon OFICIAL (ex.: o motor do EmuSync).
    /// - baixa o zip só de https://github.com/…, confere o SHA-256 do manifesto e só então extrai;
    /// - liga o programa ESCONDIDO e preso ao GameModeHub (se o GameModeHub fechar, ele fecha junto);
    /// - se a porta já estiver em uso (ex.: o EmuSync original ainda instalado), usa o que já está rodando.
    /// </summary>
    public static class ComponenteService
    {
        public enum Modo { Parado, Proprio, Externo }
        public sealed record Resultado(bool Ok, Modo Modo, string Erro);

        static readonly HttpClient Http = CriarHttp();
        static HttpClient CriarHttp()
        {
            var h = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("GameModeHub/" + AppInfo.Versao);
            return h;
        }

        const long LimiteExtraido = 700L * 1024 * 1024;
        static readonly SemaphoreSlim Trava = new(1, 1);
        static Process _proc;
        static string _procId = "";
        static Modo _modo = Modo.Parado;

        public static event Action Mudou;

        static string Raiz(AddonManifest a) => Path.Combine(Paths.DataDir, "componentes", a.Id);
        /// <summary>Cada versão do pacote fica numa pasta com o começo do hash (trocar o pacote = pasta nova).</summary>
        public static string Pasta(AddonManifest a) => Path.Combine(Raiz(a), a.Componente.Sha256.ToLowerInvariant().Substring(0, 12));
        public static bool Pronto(AddonManifest a) => a?.Componente != null && File.Exists(Path.Combine(Pasta(a), ".pronto"));
        public static string PastaInterface(AddonManifest a) => Path.Combine(Pasta(a), a.Componente.Pasta.Replace('/', Path.DirectorySeparatorChar));
        public static Modo ModoAtual(AddonManifest a) => _procId == a.Id ? _modo : Modo.Parado;

        // ---------- baixar ----------
        public static async Task BaixarAsync(AddonManifest a, IProgress<(long lido, long total)> progresso, CancellationToken ct)
        {
            if (!a.Oficial) throw new InvalidOperationException("só addons oficiais podem trazer componentes");
            var c = a.Componente;
            Directory.CreateDirectory(Raiz(a));
            var zip = Path.Combine(Raiz(a), ".baixando-" + Guid.NewGuid().ToString("N") + ".zip");
            var tmp = Path.Combine(Raiz(a), ".tmp-" + Guid.NewGuid().ToString("N"));
            try
            {
                // GMH_COMPONENTE_TESTE=<caminho do zip>: só para testes locais; o hash continua sendo conferido.
                var teste = Environment.GetEnvironmentVariable("GMH_COMPONENTE_TESTE");
                if (!string.IsNullOrWhiteSpace(teste) && File.Exists(teste))
                {
                    File.Copy(teste, zip, true);
                    var hashT = await Task.Run(() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(zip))), ct);
                    if (!hashT.Equals(c.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("o arquivo de teste não confere com o hash do addon");
                }
                else
                {
                    long maximo = Math.Max(c.TamanhoMB, 1) * 1024L * 1024L * 12 / 10 + 8 * 1024 * 1024;
                    using var resp = await Http.GetAsync(c.Url, HttpCompletionOption.ResponseHeadersRead, ct);
                    if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                        throw new InvalidDataException("o pacote ainda não foi publicado no GitHub (erro 404). Quem mantém o GameModeHub precisa enviá-lo primeiro.");
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength ?? c.TamanhoMB * 1024L * 1024L;
                    if (total > maximo) throw new InvalidDataException("o pacote é maior do que o esperado");
                    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    await using (var entrada = await resp.Content.ReadAsStreamAsync(ct))
                    await using (var saida = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                    {
                        var buf = new byte[81920]; long lido = 0; int n;
                        while ((n = await entrada.ReadAsync(buf, ct)) > 0)
                        {
                            lido += n;
                            if (lido > maximo) throw new InvalidDataException("o pacote é maior do que o esperado");
                            sha.AppendData(buf, 0, n);
                            await saida.WriteAsync(buf.AsMemory(0, n), ct);
                            progresso?.Report((lido, total));
                        }
                    }
                    var hash = Convert.ToHexString(sha.GetHashAndReset());
                    if (!hash.Equals(c.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("o arquivo baixado não confere com o esperado (pode estar corrompido). Nada foi instalado.");
                }

                await Task.Run(() => Extrair(zip, tmp, c), ct);
                File.WriteAllText(Path.Combine(tmp, ".pronto"), a.Versao);
                var destino = Pasta(a);
                if (Directory.Exists(destino)) Directory.Delete(destino, true);
                Directory.Move(tmp, destino);
                LimparVersoesAntigas(a);
                Log.Info($"Componente de {a.Id} instalado em {destino}");
                Mudou?.Invoke();
            }
            finally
            {
                try { File.Delete(zip); } catch { }
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }

        static void Extrair(string zip, string tmp, ComponenteAddon c)
        {
            Directory.CreateDirectory(tmp);
            var raiz = Path.GetFullPath(tmp) + Path.DirectorySeparatorChar;
            long total = 0; int qtd = 0;
            using var z = ZipFile.OpenRead(zip);
            foreach (var e in z.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                var rel = e.FullName.Replace('\\', '/');
                if (++qtd > 5000) throw new InvalidDataException("arquivos demais no pacote");
                total += e.Length;
                if (total > LimiteExtraido) throw new InvalidDataException("pacote grande demais depois de extraído");
                var destino = Path.GetFullPath(Path.Combine(tmp, rel));
                if (!destino.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("caminho inválido dentro do pacote");
                Directory.CreateDirectory(Path.GetDirectoryName(destino));
                e.ExtractToFile(destino, true);
            }
            if (!File.Exists(Path.Combine(tmp, c.Exe.Replace('/', Path.DirectorySeparatorChar)))) throw new InvalidDataException("o pacote não tem o programa esperado");
            if (!File.Exists(Path.Combine(tmp, c.Pasta.Replace('/', Path.DirectorySeparatorChar), c.Pagina.Replace('/', Path.DirectorySeparatorChar)))) throw new InvalidDataException("o pacote não tem a interface esperada");
        }

        static void LimparVersoesAntigas(AddonManifest a)
        {
            try
            {
                var atual = Path.GetFullPath(Pasta(a));
                foreach (var d in Directory.GetDirectories(Raiz(a)))
                    if (!Path.GetFullPath(d).Equals(atual, StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(d, true); } catch { } }
            }
            catch { }
        }

        // ---------- ligar / desligar ----------
        public static bool PortaAberta(int porta)
        {
            try
            {
                using var t = new TcpClient();
                var tarefa = t.ConnectAsync("127.0.0.1", porta);
                return tarefa.Wait(600) && t.Connected;
            }
            catch { return false; }
        }

        public static async Task<Resultado> IniciarAsync(AddonManifest a)
        {
            if (a?.Componente == null || !a.Oficial) return new Resultado(false, Modo.Parado, "addon sem componente oficial");
            if (!Pronto(a)) return new Resultado(false, Modo.Parado, "o componente ainda não foi baixado");
            await Trava.WaitAsync();
            try
            {
                var c = a.Componente;
                if (_proc != null && !_proc.HasExited && _procId == a.Id) return new Resultado(true, Modo.Proprio, "");
                _proc = null; _modo = Modo.Parado; _procId = "";

                // a porta já está em uso: provavelmente o programa original ainda instalado → usa o que já roda
                if (PortaAberta(c.Porta)) { _procId = a.Id; _modo = Modo.Externo; Mudou?.Invoke(); return new Resultado(true, Modo.Externo, ""); }

                var exe = Path.Combine(Pasta(a), c.Exe.Replace('/', Path.DirectorySeparatorChar));
                var psi = new ProcessStartInfo(exe)
                {
                    WorkingDirectory = Path.GetDirectoryName(exe),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process p;
                try { p = Process.Start(psi); }
                catch (Exception ex) { return new Resultado(false, Modo.Parado, "o Windows não deixou ligar o motor: " + ex.Message); }
                if (p == null) return new Resultado(false, Modo.Parado, "não foi possível ligar o motor");
                PrenderAoGameModeHub(p);

                for (int i = 0; i < 100; i++)   // até ~40 s
                {
                    if (p.HasExited)
                        return new Resultado(false, Modo.Parado, $"o motor fechou logo ao abrir (código {p.ExitCode}). Se o Windows bloqueou o programa (Smart App Control), aguarde um pouco e tente de novo.");
                    if (PortaAberta(c.Porta)) break;
                    await Task.Delay(400);
                }
                if (!PortaAberta(c.Porta))
                {
                    try { p.Kill(true); } catch { }
                    return new Resultado(false, Modo.Parado, "o motor demorou demais para ligar");
                }
                _proc = p; _procId = a.Id; _modo = Modo.Proprio;
                Log.Info($"Componente de {a.Id} ligado (pid {p.Id}, porta {c.Porta})");
                Mudou?.Invoke();
                return new Resultado(true, Modo.Proprio, "");
            }
            finally { Trava.Release(); }
        }

        public static void Parar()
        {
            try
            {
                if (_proc != null && !_proc.HasExited) { _proc.Kill(true); _proc.WaitForExit(3000); }
            }
            catch (Exception ex) { Log.Warn("Parar componente: " + ex.Message); }
            _proc = null; _modo = Modo.Parado; _procId = "";
            Mudou?.Invoke();
        }

        /// <summary>No início do GameModeHub: liga os componentes que pedem para rodar junto (ex.: sincronização em segundo plano).</summary>
        public static void IniciarAutomatico()
        {
            foreach (var a in AddonService.Instalados.Where(x => x.Oficial && x.Componente is { IniciarComApp: true } && Pronto(x)).ToList())
            {
                var addon = a;
                _ = Task.Run(async () =>
                {
                    var r = await IniciarAsync(addon);
                    if (!r.Ok) Log.Warn($"Componente de {addon.Id} não ligou: {r.Erro}");
                });
            }
        }

        public static void Remover(AddonManifest a)
        {
            if (_procId == a.Id) Parar();
            try { if (Directory.Exists(Raiz(a))) Directory.Delete(Raiz(a), true); }
            catch (Exception ex) { Log.Warn("Remover componente: " + ex.Message); }
        }

        /// <summary>Cópia de segurança da pasta de dados do programa original (jogos, logins) em Documentos.</summary>
        public static string FazerBackupDosDados(AddonManifest a)
        {
            var dados = Environment.ExpandEnvironmentVariables(a.Componente?.Dados ?? "");
            if (dados.Length == 0 || dados.Contains('%') || !Directory.Exists(dados)) throw new DirectoryNotFoundException("não achei a pasta de dados do programa");
            var destino = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"{a.Nome}-backup-{DateTime.Now:yyyyMMdd-HHmm}");
            CopiarPasta(dados, destino);
            return destino;
        }

        static string PastaDeDados(AddonManifest a)
        {
            var dados = Environment.ExpandEnvironmentVariables(a.Componente?.Dados ?? "");
            return dados.Length > 0 && !dados.Contains('%') && !dados.Contains("..") ? dados : "";
        }

        /// <summary>
        /// O programa original roda como serviço do sistema e criou arquivos que o seu usuário não pode alterar.
        /// Se o motor rodar dentro do GameModeHub (como você), ele não conseguiria gravar neles. True = precisa liberar.
        /// </summary>
        public static bool DadosPrecisamDeLiberacao(AddonManifest a)
        {
            try
            {
                var dir = PastaDeDados(a);
                if (dir.Length == 0 || !Directory.Exists(dir)) return false;
                int visto = 0;
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (++visto > 60) break;
                    try { using var s = new FileStream(f, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); }
                    catch (UnauthorizedAccessException) { return true; }
                    catch (IOException) { }   // em uso por outro programa: não é problema de permissão
                }
            }
            catch { }
            return false;
        }

        /// <summary>Pede ao Windows (UAC) para o grupo "Usuários" poder gravar SÓ na pasta de dados do programa.</summary>
        public static bool LiberarDados(AddonManifest a)
        {
            try
            {
                var dir = PastaDeDados(a);
                if (dir.Length == 0 || !Directory.Exists(dir)) return false;
                // *S-1-5-32-545 = grupo "Usuários" (funciona em qualquer idioma do Windows)
                using var p = Process.Start(new ProcessStartInfo("icacls.exe", $"\"{dir}\" /grant *S-1-5-32-545:(OI)(CI)M /T /C /Q")
                { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
                p?.WaitForExit(120000);
                var ok = !DadosPrecisamDeLiberacao(a);
                Log.Info("Pasta de dados liberada: " + ok);
                return ok;
            }
            catch (Exception ex) { Log.Warn("Liberar dados: " + ex.Message); return false; }   // usuário negou o UAC
        }

        static void CopiarPasta(string de, string para)
        {
            Directory.CreateDirectory(para);
            foreach (var f in Directory.GetFiles(de))
                try { File.Copy(f, Path.Combine(para, Path.GetFileName(f)), true); } catch (Exception ex) { Log.Warn("Backup: " + ex.Message); }
            foreach (var d in Directory.GetDirectories(de))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) CopiarPasta(d, Path.Combine(para, Path.GetFileName(d)));
        }

        // ---------- prender o programa ao GameModeHub (Job Object: fecha junto, mesmo se o GameModeHub travar) ----------
        static IntPtr _job = IntPtr.Zero;

        static void PrenderAoGameModeHub(Process p)
        {
            try
            {
                if (_job == IntPtr.Zero)
                {
                    _job = CreateJobObject(IntPtr.Zero, null);
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = 0x2000;   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    int tam = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
                    var ptr = Marshal.AllocHGlobal(tam);
                    try
                    {
                        Marshal.StructureToPtr(info, ptr, false);
                        SetInformationJobObject(_job, 9, ptr, (uint)tam);   // JobObjectExtendedLimitInformation
                    }
                    finally { Marshal.FreeHGlobal(ptr); }
                }
                AssignProcessToJobObject(_job, p.Handle);
            }
            catch (Exception ex) { Log.Warn("Job do componente: " + ex.Message); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit;
            public UIntPtr Affinity; public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation; public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr atributos, string nome);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int classe, IntPtr info, uint tamanho);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processo);
    }
}
