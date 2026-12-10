// ======================================================================================================
//  ARQUIVO: Services/RetroArchNuvemService.cs
//  Regras do servidor de saves do RetroArch (3.4.30, só na edição Padrão). O RetroArch do Switch, do Steam Deck ou de
//  outro PC usa a "Sincronização na nuvem" (Cloud Sync, tipo WebDAV) apontando para http://<ip do PC>:<porta>/retroarch/.
//  O protocolo fica em Server/RetroArchDav.cs; aqui ficam: onde os arquivos moram, a senha, a cópia de segurança antes de
//  trocar ou apagar um arquivo, a recusa de save em branco por cima de save com conteúdo e a lista de atividade da tela.
//  A pasta pode ser ligada ao EmuSync (aba RetroArch da tela "Sincronizar na nuvem") para ir também ao Google Drive.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using GameModeHub.Core;
using GameModeHub.Server;

namespace GameModeHub.Services
{
    public static class RetroArchNuvemService
    {
        public const string Usuario = "retroarch";
        public const string Prefixo = "/retroarch";
        /// <summary>Quantas cópias antigas de cada arquivo ficam guardadas.</summary>
        public const int CopiasPorArquivo = 10;

        public static string PastaPadrao => Path.Combine(Paths.DataDir, "retroarch-nuvem");
        public static string Pasta => string.IsNullOrWhiteSpace(ConfigService.Atual.RetroArchPasta) ? PastaPadrao : ConfigService.Atual.RetroArchPasta;
        public static string PastaBackups => Path.Combine(Paths.DataDir, "backups-retroarch");
        public static string PastaTemp => Path.Combine(Paths.DataDir, "retroarch-tmp");
        public static bool Ligado => ConfigService.Atual.RetroArchServidor;

        public static string Senha
        {
            get
            {
                var c = ConfigService.Atual;
                if (string.IsNullOrEmpty(c.RetroArchSenha)) { c.RetroArchSenha = GerarSenha(); ConfigService.Salvar(true); }
                return c.RetroArchSenha;
            }
        }

        /// <summary>Senha curta e fácil de digitar no teclado da tela do Switch (sem 0/o, 1/l/i).</summary>
        private static string GerarSenha()
        {
            const string letras = "abcdefghjkmnpqrstuvwxyz23456789";
            var s = new char[10];
            for (int i = 0; i < s.Length; i++) s[i] = letras[RandomNumberGenerator.GetInt32(letras.Length)];
            return new string(s);
        }

        public static void NovaSenha() { ConfigService.Atual.RetroArchSenha = GerarSenha(); ConfigService.Salvar(true); Registrar("Senha trocada: os aparelhos precisam da senha nova", false); }

        public static void Ligar(bool ligar)
        {
            ConfigService.Atual.RetroArchServidor = ligar;
            ConfigService.Salvar(true);
            if (ligar) { Directory.CreateDirectory(Pasta); _ = Senha; }
            Registrar(ligar ? "Servidor ligado" : "Servidor desligado", false);
        }

        /// <summary>Endereço para digitar no RetroArch (o IP do PC na rede de casa).</summary>
        public static string Endereco
        {
            get
            {
                var ip = NetInfo.Principal()?.Ip?.ToString() ?? "IP-DO-PC";
                return $"http://{ip}:{ConfigService.Atual.Porta}{Prefixo}/";
            }
        }

        // ================= ATIVIDADE (para a tela) =================
        public sealed record Evento(DateTime Quando, string Texto, bool Problema);
        private static readonly List<Evento> _eventos = new();
        public static event Action Mudou;
        public static DateTime? UltimoContato { get; private set; }
        public static string UltimoAparelho { get; private set; } = "";

        public static List<Evento> Eventos() { lock (_eventos) return _eventos.ToList(); }

        public static void Registrar(string texto, bool problema)
        {
            lock (_eventos)
            {
                _eventos.Insert(0, new Evento(DateTime.Now, texto, problema));
                if (_eventos.Count > 40) _eventos.RemoveAt(_eventos.Count - 1);
            }
            if (problema) Log.Warn("RetroArch: " + texto); else Log.Info("RetroArch: " + texto);
            try { Mudou?.Invoke(); } catch { }
        }

        public static void Contato(string ip)
        {
            bool novo = UltimoContato == null || DateTime.Now - UltimoContato.Value > TimeSpan.FromMinutes(2) || UltimoAparelho != ip;
            UltimoContato = DateTime.Now; UltimoAparelho = ip;
            if (novo) Registrar("Um aparelho conectou (" + ip + ")", false);
        }

        // ================= REGRAS DE SEGURANÇA =================
        /// <summary>Arquivo vazio, ou só com zeros, ou só com 0xFF (como um cartão de memória recém-formatado).</summary>
        public static bool EmBranco(string arquivo)
        {
            try
            {
                using var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (fs.Length == 0) return true;
                var buf = new byte[65536];
                int primeiro = -1, n;
                while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                    for (int i = 0; i < n; i++)
                    {
                        if (primeiro < 0) { primeiro = buf[i]; if (primeiro != 0 && primeiro != 0xFF) return false; }
                        else if (buf[i] != primeiro) return false;
                    }
                return true;
            }
            catch { return false; }
        }

        /// <summary>Arquivos da raiz (o manifesto do RetroArch) mudam a cada sincronização e não precisam de cópia.</summary>
        public static bool PrecisaProteger(string rel) => rel.Contains('/');

        /// <summary>
        /// Guarda uma cópia do arquivo antes de ele ser trocado ou apagado, em backups-retroarch\&lt;caminho&gt;\&lt;data&gt;_&lt;nome&gt;.
        /// Mantém as <see cref="CopiasPorArquivo"/> mais novas de cada arquivo. Se não conseguir copiar, lança erro (e a troca não acontece).
        /// </summary>
        public static void Backup(string arquivo, string rel)
        {
            if (!File.Exists(arquivo) || !PrecisaProteger(rel)) return;
            var pasta = Path.Combine(PastaBackups, rel.Replace('/', '\\'));
            Directory.CreateDirectory(pasta);
            var nome = Path.GetFileName(arquivo);
            var destino = Path.Combine(pasta, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff") + "_" + nome);
            File.Copy(arquivo, destino, false);
            File.SetLastWriteTime(destino, File.GetLastWriteTime(arquivo));
            try
            {
                foreach (var velho in new DirectoryInfo(pasta).GetFiles().OrderByDescending(f => f.Name).Skip(CopiasPorArquivo))
                    velho.Delete();
            }
            catch { }
        }

        /// <summary>Dois arquivos iguais byte a byte (para não guardar cópia à toa).</summary>
        public static bool Iguais(string a, string b)
        {
            try
            {
                var fa = new FileInfo(a); var fb = new FileInfo(b);
                if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
                using var sa = fa.OpenRead(); using var sb = fb.OpenRead();
                return SHA256.HashData(sa).AsSpan().SequenceEqual(SHA256.HashData(sb));
            }
            catch { return false; }
        }

        /// <summary>Quantos saves e states estão guardados no PC.</summary>
        public static (int saves, int states, long bytes) Resumo()
        {
            int sv = 0, st = 0; long b = 0;
            try
            {
                var raiz = Pasta;
                if (!Directory.Exists(raiz)) return (0, 0, 0);
                var op = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 12 };
                foreach (var f in new DirectoryInfo(raiz).EnumerateFiles("*", op))
                {
                    var rel = Path.GetRelativePath(raiz, f.FullName).Replace('\\', '/');
                    if (rel.StartsWith("saves/", StringComparison.OrdinalIgnoreCase)) sv++;
                    else if (rel.StartsWith("states/", StringComparison.OrdinalIgnoreCase)) st++;
                    b += f.Length;
                }
            }
            catch { }
            return (sv, st, b);
        }
    }
}
