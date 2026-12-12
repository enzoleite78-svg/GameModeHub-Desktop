// ======================================================================================================
//  ARQUIVO: Services/RetroArchNuvemService.cs
//  Regras do servidor de saves do RetroArch (3.4.30, só na edição Padrão). O RetroArch do Switch, do Steam Deck ou de
//  outro PC usa a "Sincronização na nuvem" (Cloud Sync, tipo WebDAV) apontando para http://<ip do PC>:<porta>/retroarch/.
//  O protocolo fica em Server/RetroArchDav.cs; aqui ficam: onde os arquivos moram, a senha, a cópia de segurança antes de
//  trocar ou apagar um arquivo, a recusa de save em branco por cima de save com conteúdo e a lista de atividade da tela.
//  3.4.31: "saves/" e "states/" podem apontar para as pastas do RetroArch deste PC (as que o EmuSync já sincroniza), e o
//  manifesto é montado na hora pelos arquivos de verdade (ManifestoAtual): assim o Switch entra no caminho dos outros aparelhos.
//  A pasta pode ser ligada ao EmuSync (aba RetroArch da tela "Sincronizar na nuvem") para ir também ao Google Drive.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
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
        public static bool Ligado => ConfigService.Atual.RetroArchServidor && RecursosService.NuvemLigada;   // 3.4.34: some junto com as Sincronizações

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
            foreach (var topo in Topos)
            {
                var raiz = PastaDe(topo);
                foreach (var (_, f) in Arquivos(raiz))
                {
                    if (topo == "saves") sv++; else st++;
                    b += f.Length;
                }
            }
            return (sv, st, b);
        }

        // ================= 3.4.31: PASTAS DO RETROARCH DESTE PC =================
        // "saves/" e "states/" do servidor podem apontar para as pastas do RetroArch deste PC (as que o EmuSync já leva para o
        // Deck, o celular e os outros PCs). Assim o Switch entra no mesmo caminho dos outros aparelhos.

        public static readonly string[] Topos = { "saves", "states" };

        /// <summary>Trava usada por quem grava (servidor e "ligar às pastas"): um de cada vez.</summary>
        public static readonly SemaphoreSlim Trava = new(1, 1);

        public static bool PastasDoPc => !string.IsNullOrWhiteSpace(ConfigService.Atual.RetroArchPastaSaves) || !string.IsNullOrWhiteSpace(ConfigService.Atual.RetroArchPastaStates);

        /// <summary>Pasta real de "saves" ou "states" (a do RetroArch do PC, se ligada; senão dentro da pasta do servidor).</summary>
        public static string PastaDe(string topo)
        {
            var c = ConfigService.Atual;
            var escolhida = topo.Equals("saves", StringComparison.OrdinalIgnoreCase) ? c.RetroArchPastaSaves
                          : topo.Equals("states", StringComparison.OrdinalIgnoreCase) ? c.RetroArchPastaStates : null;
            return Path.GetFullPath(string.IsNullOrWhiteSpace(escolhida) ? Path.Combine(Pasta, topo) : escolhida);
        }

        /// <summary>Arquivos que não são saves e nunca vão para o RetroArch (nem são trocados por ele).</summary>
        public static bool Ignorado(string nome) =>
            nome.Equals("steam_autocloud.vdf", StringComparison.OrdinalIgnoreCase) || nome.Equals(".DS_Store", StringComparison.OrdinalIgnoreCase) ||
            nome.EndsWith(".rafetching", StringComparison.OrdinalIgnoreCase) || nome.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
            nome.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

        /// <summary>Todos os arquivos de uma pasta (caminho relativo com "/"), sem os ignorados.</summary>
        public static IEnumerable<(string rel, FileInfo f)> Arquivos(string raiz)
        {
            if (!Directory.Exists(raiz)) yield break;
            var op = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 16, AttributesToSkip = FileAttributes.System };
            foreach (var f in new DirectoryInfo(raiz).EnumerateFiles("*", op))
            {
                if (Ignorado(f.Name)) continue;
                yield return (Path.GetRelativePath(raiz, f.FullName).Replace('\\', '/'), f);
            }
        }

        // ---- MD5 (o que o RetroArch usa no manifesto), com memória para não reler arquivo que não mudou ----
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long tam, DateTime data, string md5)> _md5 = new(StringComparer.OrdinalIgnoreCase);

        public static string Md5(FileInfo f)
        {
            if (_md5.TryGetValue(f.FullName, out var c) && c.tam == f.Length && c.data == f.LastWriteTimeUtc) return c.md5;
            using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var h = Convert.ToHexString(MD5.HashData(fs)).ToLowerInvariant();
            _md5[f.FullName] = (f.Length, f.LastWriteTimeUtc, h);
            return h;
        }

        /// <summary>
        /// O manifesto que o RetroArch baixa ("manifest.server"), montado na hora a partir dos arquivos de verdade.
        /// Assim, quando o EmuSync traz um save novo do Deck, o Switch percebe e baixa. Regras:
        ///  - arquivo que existe nas pastas: entra com o MD5 de agora;
        ///  - item do manifesto guardado cujo arquivo sumiu: continua como estava (um arquivo sumido NUNCA vira "apague no Switch");
        ///  - o resto do manifesto guardado (config/, system/…) passa igual.
        /// Se uma pasta ligada não existir (disco desligado, pasta apagada), devolve null e a sincronização para com erro.
        /// </summary>
        public static byte[] ManifestoAtual()
        {
            var itens = new List<(string path, System.Text.Json.Nodes.JsonNode resto)>();
            var porCaminho = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var guardado = Path.Combine(Pasta, "manifest.server");
            if (File.Exists(guardado))
            {
                try
                {
                    if (System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(guardado)) is System.Text.Json.Nodes.JsonArray arr)
                        foreach (var n in arr)
                        {
                            var p = n?["path"]?.GetValue<string>();
                            if (string.IsNullOrEmpty(p) || porCaminho.ContainsKey(p)) continue;
                            porCaminho[p] = itens.Count; itens.Add((p, n.DeepClone()));
                        }
                }
                catch (Exception ex) { Log.Warn("RetroArch: manifesto guardado ilegível, montando só pelos arquivos (" + ex.Message + ")"); }
            }
            foreach (var topo in Topos)
            {
                var raiz = PastaDe(topo);
                if (!Directory.Exists(raiz))
                {
                    if (string.IsNullOrWhiteSpace(topo == "saves" ? ConfigService.Atual.RetroArchPastaSaves : ConfigService.Atual.RetroArchPastaStates)) continue;
                    Registrar("A pasta de " + topo + " não existe mais (" + raiz + "): sincronização recusada para não confundir o RetroArch", true);
                    return null;
                }
                foreach (var (rel, f) in Arquivos(raiz))
                {
                    string md5;
                    try { md5 = Md5(f); } catch { continue; }   // arquivo em uso agora: fica para a próxima
                    var chave = topo + "/" + rel;
                    var novo = new System.Text.Json.Nodes.JsonObject { ["path"] = chave, ["hash"] = md5 };
                    if (porCaminho.TryGetValue(chave, out var i)) itens[i] = (chave, novo);
                    else { porCaminho[chave] = itens.Count; itens.Add((chave, novo)); }
                }
            }
            var saida = new System.Text.Json.Nodes.JsonArray();
            foreach (var (_, n) in itens.OrderBy(x => x.path, StringComparer.Ordinal)) saida.Add(n);
            return System.Text.Encoding.UTF8.GetBytes(saida.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }

        /// <summary>Uma pasta que pode ser a de saves (ou states) do RetroArch deste PC, com de onde ela veio.</summary>
        public sealed record Candidata(string Pasta, string Origem);

        /// <summary>
        /// Todas as pastas que podem ser a de "saves" (ou "states") do RetroArch deste PC, da mais provável para a menos:
        /// a que já está em uso, as que o EmuSync sincroniza, as que o retroarch.cfg diz (Steam, instalador, portátil, Scoop)
        /// e as pastas padrão. A pasta do próprio servidor nunca entra.
        /// GMH_RETROARCH_PC_TESTE=&lt;pasta&gt; troca tudo isso por uma pasta de teste (com saves\, states\ e um retroarch.cfg opcional).
        /// </summary>
        public static List<Candidata> Candidatas(string topo, EmuladoresService.EstadoEmuSync emu)
        {
            var lista = new List<Candidata>();
            void Por(string pasta, string origem)
            {
                if (string.IsNullOrWhiteSpace(pasta)) return;
                string cheia; try { cheia = Path.GetFullPath(pasta.Trim()); } catch { return; }
                if (!Directory.Exists(cheia)) return;
                if (Igual(cheia, Pasta) || cheia.StartsWith(Path.GetFullPath(Pasta).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return;
                var ja = lista.FindIndex(c => Igual(c.Pasta, cheia));
                if (ja >= 0) { if (!lista[ja].Origem.Contains(origem)) lista[ja] = lista[ja] with { Origem = lista[ja].Origem + " · " + origem }; return; }
                lista.Add(new Candidata(cheia, origem));
            }
            var chaveCfg = topo == "saves" ? "savefile_directory" : "savestate_directory";

            var teste = Environment.GetEnvironmentVariable("GMH_RETROARCH_PC_TESTE");
            var bases = new List<(string pasta, string nome)>();
            if (!string.IsNullOrWhiteSpace(teste)) bases.Add((teste, "teste"));
            else
            {
                var usada = topo == "saves" ? ConfigService.Atual.RetroArchPastaSaves : ConfigService.Atual.RetroArchPastaStates;
                Por(usada, "em uso agora");
                if (emu != null)
                    foreach (var j in emu.Jogos)
                    {
                        if (!j.Locais.TryGetValue(emu.EsteAparelho, out var p) || string.IsNullOrWhiteSpace(p)) continue;
                        var nome = Path.GetFileName(p.TrimEnd('\\', '/'));
                        bool pareceRetroArch = j.Nome.Contains("retroarch", StringComparison.OrdinalIgnoreCase) || p.Contains("retroarch", StringComparison.OrdinalIgnoreCase);
                        if (pareceRetroArch && nome.Equals(topo, StringComparison.OrdinalIgnoreCase)) Por(p, $"EmuSync: “{j.Nome}”");
                        if (pareceRetroArch) { try { var pai = Path.GetDirectoryName(p.TrimEnd('\\', '/')); if (pai != null) bases.Add((pai, "RetroArch do EmuSync")); } catch { } }
                    }
                var perfil = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                bases.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps", "common", "RetroArch"), "Steam"));
                bases.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RetroArch"), "instalador"));
                bases.Add((@"C:\RetroArch-Win64", "portátil"));
                bases.Add((@"C:\RetroArch", "portátil"));
                bases.Add((Path.Combine(perfil, "scoop", "apps", "retroarch", "current"), "Scoop"));
                foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.Name != @"C:\"))
                {
                    bases.Add((Path.Combine(d.Name, "RetroArch"), "portátil"));
                    bases.Add((Path.Combine(d.Name, "RetroArch", "RetroArch-Win64"), "portátil"));
                    bases.Add((Path.Combine(d.Name, "SteamLibrary", "steamapps", "common", "RetroArch"), "Steam"));
                }
            }
            foreach (var (b, nome) in bases)
            {
                try
                {
                    var cfg = Path.Combine(b, "retroarch.cfg");
                    if (File.Exists(cfg))
                    {
                        var valor = LerCfg(cfg, chaveCfg);
                        Por(ResolverCfg(b, valor, topo), $"retroarch.cfg ({nome})");
                    }
                    Por(Path.Combine(b, topo), $"RetroArch ({nome})");
                }
                catch { }
            }
            return lista;
        }

        /// <summary>Lê uma chave do retroarch.cfg (linhas chave = "valor"). null se não tiver.</summary>
        public static string LerCfg(string arquivo, string chave)
        {
            foreach (var linha in File.ReadLines(arquivo))
            {
                var l = linha.Trim();
                if (!l.StartsWith(chave, StringComparison.Ordinal)) continue;
                var resto = l.Substring(chave.Length).TrimStart();
                if (!resto.StartsWith("=")) continue;
                return resto.Substring(1).Trim().Trim('"');
            }
            return null;
        }

        /// <summary>Transforma o valor do retroarch.cfg em pasta: "default"/vazio = &lt;base&gt;\saves; ":\x" = pasta do programa; "~" = pasta do usuário.</summary>
        public static string ResolverCfg(string baseRa, string valor, string topo)
        {
            if (string.IsNullOrWhiteSpace(valor) || valor.Equals("default", StringComparison.OrdinalIgnoreCase)) return Path.Combine(baseRa, topo);
            if (valor.StartsWith(":")) return Path.Combine(baseRa, valor.Substring(1).TrimStart('\\', '/'));
            if (valor.StartsWith("~")) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), valor.Substring(1).TrimStart('\\', '/'));
            return Path.IsPathRooted(valor) ? valor : Path.Combine(baseRa, valor);
        }

        /// <summary>A sugestão de cada pasta (a primeira da lista de candidatas).</summary>
        public static (string saves, string states) AcharPastasDoPc(EmuladoresService.EstadoEmuSync emu) =>
            (Candidatas("saves", emu).FirstOrDefault()?.Pasta, Candidatas("states", emu).FirstOrDefault()?.Pasta);
        private static bool Igual(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        public sealed record Conflito(string Rel, FileInfo DoServidor, FileInfo DoPc);
        public sealed record PlanoLigar(string Saves, string States, List<(string origem, string destino)> Copiar, List<Conflito> Conflitos, int Iguais, int BrancosIgnorados);

        /// <summary>Compara o que o servidor já recebeu com as pastas do PC. Não muda nada.</summary>
        public static PlanoLigar Planejar(string saves, string states)
        {
            var copiar = new List<(string, string)>(); var conf = new List<Conflito>(); int iguais = 0, brancos = 0;
            foreach (var (topo, destinoRaiz) in new[] { ("saves", saves), ("states", states) })
            {
                if (string.IsNullOrWhiteSpace(destinoRaiz)) continue;
                var origemRaiz = PastaDe(topo);   // o que o servidor usa agora (a pasta própria ou a ligada antes)
                if (Igual(origemRaiz, destinoRaiz)) continue;
                foreach (var (rel, f) in Arquivos(origemRaiz))
                {
                    var destino = new FileInfo(Path.Combine(destinoRaiz, rel.Replace('/', '\\')));
                    if (!destino.Exists) { if (EmBranco(f.FullName)) brancos++; else copiar.Add((f.FullName, destino.FullName)); continue; }
                    if (Iguais(f.FullName, destino.FullName)) { iguais++; continue; }
                    bool origemBranca = EmBranco(f.FullName), destinoBranco = EmBranco(destino.FullName);
                    if (origemBranca && !destinoBranco) { brancos++; continue; }                     // nunca branco por cima de cheio
                    if (destinoBranco && !origemBranca) { copiar.Add((f.FullName, destino.FullName)); continue; }
                    conf.Add(new Conflito(topo + "/" + rel, f, destino));
                }
            }
            return new PlanoLigar(saves, states, copiar, conf, iguais, brancos);
        }

        /// <summary>
        /// Liga o servidor às pastas do PC: cópia de segurança das duas pontas, copia o que só o servidor tinha, resolve os conflitos
        /// como a pessoa escolheu (usarDoServidor = a versão que veio do Switch fica), confere cada cópia e só então troca a configuração.
        /// Não apaga nada. Devolve um resumo para mostrar.
        /// </summary>
        public static string Ligar(PlanoLigar plano, bool usarDoServidor)
        {
            Trava.Wait();
            try
            {
                foreach (var (topo, destino) in new[] { ("saves", plano.Saves), ("states", plano.States) })
                {
                    if (string.IsNullOrWhiteSpace(destino)) continue;
                    var doServidor = PastaDe(topo);
                    if (Igual(doServidor, destino)) continue;
                    if (Directory.Exists(doServidor)) EmuladoresService.Backup(doServidor, "RetroArch servidor " + topo);
                    if (Directory.Exists(destino)) EmuladoresService.Backup(destino, "RetroArch PC " + topo);
                }
                var lista = new List<(string origem, string destino)>(plano.Copiar);
                if (usarDoServidor) lista.AddRange(plano.Conflitos.Select(c => (c.DoServidor.FullName, c.DoPc.FullName)));
                int ok = 0;
                foreach (var (origem, destino) in lista)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destino));
                    var temp = destino + ".gmh-tmp";
                    File.Copy(origem, temp, true);
                    if (!Iguais(origem, temp)) { File.Delete(temp); throw new IOException("a cópia de " + origem + " saiu diferente"); }
                    File.Move(temp, destino, true);
                    File.SetLastWriteTime(destino, File.GetLastWriteTime(origem));
                    ok++;
                }
                var c = ConfigService.Atual;
                if (!string.IsNullOrWhiteSpace(plano.Saves)) c.RetroArchPastaSaves = plano.Saves;
                if (!string.IsNullOrWhiteSpace(plano.States)) c.RetroArchPastaStates = plano.States;
                ConfigService.Salvar(true);
                var txt = $"Ligado às pastas do RetroArch deste PC: {ok} arquivo(s) copiado(s), {plano.Iguais} já iguais";
                if (plano.Conflitos.Count > 0) txt += $", {plano.Conflitos.Count} conflito(s) resolvido(s) com a versão " + (usarDoServidor ? "do Switch" : "do PC");
                Registrar(txt, false);
                return txt;
            }
            finally { Trava.Release(); }
        }

        /// <summary>Volta a usar as pastas dentro da pasta do servidor (não move nem apaga arquivos).</summary>
        public static void Desligar()
        {
            var c = ConfigService.Atual;
            c.RetroArchPastaSaves = ""; c.RetroArchPastaStates = "";
            ConfigService.Salvar(true);
            Registrar("Voltou a usar a pasta própria do servidor", false);
        }
    }
}
