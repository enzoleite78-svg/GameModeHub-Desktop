// ======================================================================================================
//  ARQUIVO: GameModeSync/Core/Ambiente.cs
//  Onde o GameModeSync guarda as coisas NESTE aparelho e as travas que impedem dois motores ao mesmo tempo.
//  - Pasta de dados: GMS_DADOS (testes) > "data" ao lado do .exe (portátil) > %APPDATA%\GameModeSync.
//    O GameModeHub, quando juntar, usa a MESMA pasta (Ambiente.PastaPadrao), então nada se perde.
//  - estado.json (EstadoLocal), backups\, temp\, gamemodesync.log.
//  - Trava de arquivo motor.lock: cada sincronização pega; vale entre o app separado e o GameModeHub.
//  - Trava "dono do automático" (Mutex com o nome da pasta de dados): só um processo roda o automático.
// ======================================================================================================
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace GameModeSync
{
    public sealed class Ambiente
    {
        public string Pasta { get; }
        public string Programa { get; }
        public Registro Registro { get; }
        readonly object _lock = new();
        EstadoLocal _estado;

        public Ambiente(string pasta, string programa)
        {
            Pasta = Path.GetFullPath(pasta);
            Programa = programa;
            Directory.CreateDirectory(Pasta);
            Registro = new Registro(Path.Combine(Pasta, "gamemodesync.log"));
        }

        /// <summary>Pasta padrão: GMS_DADOS > pasta "data" ao lado do .exe > %APPDATA%\GameModeSync.</summary>
        public static string PastaPadrao()
        {
            var t = Environment.GetEnvironmentVariable("GMS_DADOS");
            if (!string.IsNullOrWhiteSpace(t)) return t.Trim();
            var portatil = Path.Combine(AppContext.BaseDirectory, "data");
            if (Directory.Exists(portatil)) return portatil;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameModeSync");
        }

        public string PastaBackups => Path.Combine(Pasta, "backups");
        public string PastaTemp => Path.Combine(Pasta, "temp");
        string ArquivoEstado => Path.Combine(Pasta, "estado.json");

        // ---------------- estado local ----------------
        public EstadoLocal Estado
        {
            get
            {
                lock (_lock)
                {
                    if (_estado != null) return _estado;
                    try { if (File.Exists(ArquivoEstado)) _estado = Json.Ler<EstadoLocal>(File.ReadAllBytes(ArquivoEstado)); }
                    catch (Exception ex)
                    {
                        // nunca apagar: guarda o arquivo estragado ao lado e começa um novo
                        Registro.Erro(L.F("estado.json ilegível ({0}); guardei uma cópia em estado.json.estragado", ex.Message));
                        try { File.Copy(ArquivoEstado, ArquivoEstado + ".estragado", true); } catch { }
                    }
                    _estado ??= new EstadoLocal();
                    if (string.IsNullOrEmpty(_estado.Aparelho)) _estado.Aparelho = Guid.NewGuid().ToString("N");
                    if (string.IsNullOrEmpty(_estado.NomeAparelho)) _estado.NomeAparelho = Environment.MachineName;
                    return _estado;
                }
            }
        }

        public JogoLocal Jogo(string id) { lock (_lock) return Estado.Jogos.FirstOrDefault(j => j.Id == id); }

        public void Salvar()
        {
            lock (_lock)
            {
                var tmp = ArquivoEstado + ".gms-tmp";
                File.WriteAllBytes(tmp, Json.Bytes(Estado));
                File.Move(tmp, ArquivoEstado, true);
            }
        }

        public void Mudar(Action<EstadoLocal> mudar) { lock (_lock) { mudar(Estado); Salvar(); } }

        // ---------------- travas ----------------
        /// <summary>Trava de arquivo para uma sincronização (entre processos). null = outro está sincronizando.</summary>
        public IDisposable PegarTrava(TimeSpan espera)
        {
            var arq = Path.Combine(Pasta, "motor.lock");
            var fim = DateTime.UtcNow + espera;
            while (true)
            {
                try { return new FileStream(arq, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
                catch (IOException) { if (DateTime.UtcNow > fim) return null; Thread.Sleep(200); }
            }
        }

        /// <summary>Tenta ser o "dono do automático". null = outro processo (app separado ou GameModeHub) já é.</summary>
        public IDisposable TentarSerDono()
        {
            var nome = "GameModeSync.Motor." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Pasta.ToLowerInvariant()))).Substring(0, 16);
            var m = new Mutex(false, nome);
            try { if (m.WaitOne(0)) return new Dono(m); }
            catch (AbandonedMutexException) { return new Dono(m); }
            m.Dispose();
            return null;
        }

        sealed class Dono : IDisposable
        {
            Mutex _m;
            public Dono(Mutex m) => _m = m;
            public void Dispose() { try { _m?.ReleaseMutex(); } catch { } _m?.Dispose(); _m = null; }
        }
    }
}
