// ======================================================================================================
//  ARQUIVO: Services/SavesSwitchService.cs
//  SAVES DOS JOGOS DO NINTENDO SWITCH (3.4.41, so na Padrao). O programa do Switch (pasta GameModeHub-Switch, .nro) le o save do jogo (so leitura) e manda para ca pela rede de casa.
//  Duas coisas acontecem com cada save recebido:
//    1. GUARDAR: vira uma copia com data em saves-switch\guardados\<jogo>\<aaaaMMdd-HHmmss>\ (info.json + dados\). Funciona mesmo sem emulador. Ficam as 10 mais novas de cada usuario do Switch.
//    2. COLOCAR NO EMULADOR (Eden, Citron ou outro da familia yuzu), se houver um: nand\user\save\0000000000000000\<perfil>\<id do jogo>\.
//       So com o emulador FECHADO e so depois de copiar o save que estava la para saves-switch\backup. Se o save do emulador e diferente de tudo que ja veio do Switch (a pessoa jogou no PC),
//       nao troca sozinho: responde "conflito" e quem decide e a pessoa (no Switch ou no botao da tela).
//  Chave do jogo: 16 digitos do codigo do jogo; saves do aparelho (nao de um usuario, ex.: Animal Crossing) levam "-aparelho" no fim.
//  Rotas: Server/ControlServer.cs (/switch/*), respostas em texto simples (linhas com TAB) para o programa do Switch nao precisar ler JSON. Tela: Views/SavesSwitchView.cs.
//  Teste sem tocar em nada real: GMH_SAVESSWITCH_TESTE=<pasta do emulador de teste> (a que tem "nand" ou "user\nand" dentro).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class SavesSwitchService
    {
        private static readonly string[] Emuladores = { "eden", "citron", "sudachi", "suyu", "torzu", "yuzu" };
        private static readonly Regex ChaveValida = new("^[0-9A-F]{16}(-aparelho)?$", RegexOptions.Compiled);
        private static readonly Regex VersaoValida = new(@"^\d{8}-\d{6}$", RegexOptions.Compiled);
        private const string FormatoData = "yyyyMMdd-HHmmss";
        private const int MaxVersoes = 10, MaxArquivos = 20000;
        public const long MaxArquivo = 300L * 1024 * 1024;
        private static readonly object Trava = new();

        public static string PastaBase => Path.Combine(Paths.DataDir, "saves-switch");
        public static string PastaGuardados => Path.Combine(PastaBase, "guardados");
        public static string PastaBackups => Path.Combine(PastaBase, "backup");
        private static string Recebendo(string chave) => Path.Combine(PastaBase, "recebendo", chave);

        // ================= emulador =================

        public sealed class Perfil { public string Pasta = "", Nome = ""; }

        public sealed class Emulador
        {
            public string Nome = "", Nand = "", Erro = "";
            public List<Perfil> Perfis = new();
            public Perfil Escolhido;
            public string PastaSaves => Path.Combine(Nand, "user", "save");
        }

        /// <summary>Acha a pasta "nand" a partir de qualquer pasta que a pessoa escolher (a do emulador, a "user", a "nand" ou a "save").</summary>
        public static string ResolverNand(string pasta)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(pasta) || !Directory.Exists(pasta)) return null;
                for (var d = new DirectoryInfo(pasta.TrimEnd('\\', '/')); d != null; d = d.Parent)
                    if (d.Name.Equals("nand", StringComparison.OrdinalIgnoreCase)) return d.FullName;
                foreach (var rel in new[] { "nand", @"user\nand" })
                    if (Directory.Exists(Path.Combine(pasta, rel))) return Path.Combine(pasta, rel);
            }
            catch { }
            return null;
        }

        /// <summary>O emulador em uso (o que a pessoa escolheu ou o primeiro achado). null = nenhum neste PC.</summary>
        public static Emulador AcharEmulador()
        {
            var teste = Environment.GetEnvironmentVariable("GMH_SAVESSWITCH_TESTE");
            if (!string.IsNullOrEmpty(teste)) return Montar(ResolverNand(teste), "Eden (teste)");
            var escolhida = ResolverNand(ConfigService.Atual.SavesSwitchPasta);
            if (escolhida != null)
                return Montar(escolhida, Emuladores.Where(e => escolhida.Contains(e, StringComparison.OrdinalIgnoreCase)).Select(Maiuscula).FirstOrDefault() ?? "emulador");
            var roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (var e in Emuladores)
                if (ResolverNand(Path.Combine(roam, e)) is { } nand) return Montar(nand, Maiuscula(e));
            return null;
        }

        private static string Maiuscula(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        private static Emulador Montar(string nand, string nome)
        {
            if (nand == null) return null;
            var e = new Emulador { Nome = nome, Nand = nand, Perfis = LerPerfis(nand) };
            e.Escolhido = e.Perfis.FirstOrDefault(p => p.Pasta == ConfigService.Atual.SavesSwitchPerfil) ?? (e.Perfis.Count == 1 ? e.Perfis[0] : null);
            if (e.Perfis.Count == 0) e.Erro = $"abra o {nome} uma vez para ele criar o usuário";
            else if (e.Escolhido == null) e.Erro = $"o {nome} tem mais de um usuário: escolha qual usar no GameModeHub do PC";
            return e;
        }

        /// <summary>Usuários do emulador: profiles.dat = cabeçalho de 0x10 bytes + 8 registros de 0xC8 (uuid 16, uuid 16, data 8, nome 32, dados 0x80).
        /// A pasta do save usa o uuid com os bytes ao contrário.</summary>
        private static List<Perfil> LerPerfis(string nand)
        {
            var r = new List<Perfil>();
            var arq = Path.Combine(nand, "system", "save", "8000000000000010", "su", "avators", "profiles.dat");
            try
            {
                if (File.Exists(arq))
                {
                    var b = File.ReadAllBytes(arq);
                    for (int i = 0; i < 8 && 0x10 + (i + 1) * 0xC8 <= b.Length; i++)
                    {
                        var reg = b.AsSpan(0x10 + i * 0xC8, 0xC8);
                        var id = reg.Slice(0, 16).ToArray();
                        if (id.All(x => x == 0)) continue;
                        var nome = Encoding.UTF8.GetString(reg.Slice(0x28, 32)); int z = nome.IndexOf('\0'); if (z >= 0) nome = nome.Substring(0, z);
                        Array.Reverse(id);
                        r.Add(new Perfil { Pasta = Convert.ToHexString(id), Nome = nome.Length > 0 ? nome : "Usuário " + (i + 1) });
                    }
                }
            }
            catch (Exception ex) { Log.Warn("profiles.dat: " + ex.Message); }
            if (r.Count > 0) return r;
            // plano B: pastas de usuário que já têm saves
            var conta = Path.Combine(nand, "user", "save", "0000000000000000");
            if (Directory.Exists(conta))
                foreach (var d in Directory.GetDirectories(conta).Select(Path.GetFileName))
                    if (Regex.IsMatch(d, "^[0-9A-Fa-f]{32}$") && d.Trim('0').Length > 0) r.Add(new Perfil { Pasta = d, Nome = "Usuário " + d.Substring(0, 6) });
            return r;
        }

        private static bool DoAparelho(string chave) => chave.EndsWith("-aparelho");

        /// <summary>Onde o emulador guarda este jogo (pode ainda não existir). null = falta emulador ou usuário.</summary>
        private static string PastaNoEmulador(Emulador e, string chave)
        {
            if (e == null) return null;
            var id = chave.Substring(0, 16);
            string perfil;
            if (DoAparelho(chave)) perfil = new string('0', 32);
            else if (e.Escolhido != null) perfil = e.Escolhido.Pasta;
            else return null;
            // formato novo da família yuzu: se a pasta existir, é ela que o emulador usa
            var uuid = Convert.FromHexString(perfil); Array.Reverse(uuid);
            var novo = DoAparelho(chave) ? Path.Combine(e.PastaSaves, "device", id, "0") : Path.Combine(e.PastaSaves, "account", Convert.ToHexString(uuid).ToLowerInvariant(), id, "0");
            return Directory.Exists(novo) ? novo : Path.Combine(e.PastaSaves, new string('0', 16), perfil, id);
        }

        public static bool EmuladorAberto() => Process.GetProcesses().Any(p =>
        {
            using (p) { try { var n = p.ProcessName.ToLowerInvariant(); return Emuladores.Any(e => n == e || n == e + "-cli" || n == e + "-cmd"); } catch { return false; } }
        });

        // ================= caminhos e arquivos =================

        /// <summary>Nomes de save do Switch podem ter espaço, acento e muitas pastas. Recusa o que o Windows não grava e qualquer tentativa de sair da pasta.</summary>
        private static string CaminhoSeguro(string baseDir, string nome)
        {
            if (string.IsNullOrEmpty(nome) || nome.Length > 700) return null;
            var partes = nome.Split('/');
            if (partes.Length > 16) return null;
            foreach (var p in partes)
            {
                if (p.Length == 0 || p.Length > 200 || p.EndsWith('.') || p.EndsWith(' ') || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
                if (Regex.IsMatch(p, @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase)) return null;
            }
            var raiz = Path.GetFullPath(baseDir) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(raiz, Path.Combine(partes)));
            return full.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        private static string[] Arquivos(string pasta) => Directory.Exists(pasta) ? Directory.GetFiles(pasta, "*", SearchOption.AllDirectories) : Array.Empty<string>();

        private static string Sha(string arquivo) { using var f = File.OpenRead(arquivo); return Convert.ToHexString(SHA256.HashData(f)); }

        /// <summary>Impressão digital do save inteiro (nomes e conteúdo): dois saves iguais têm a mesma.</summary>
        private static string Digital(string pasta)
        {
            var linhas = Arquivos(pasta).Select(f => Path.GetRelativePath(pasta, f).Replace('\\', '/').ToLowerInvariant() + "|" + Sha(f)).OrderBy(x => x, StringComparer.Ordinal);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", linhas))));
        }

        private static void CopiarArvore(string de, string para)
        {
            Directory.CreateDirectory(para);
            foreach (var d in Directory.GetDirectories(de, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(para, Path.GetRelativePath(de, d)));
            foreach (var f in Directory.GetFiles(de, "*", SearchOption.AllDirectories)) File.Copy(f, Path.Combine(para, Path.GetRelativePath(de, f)), true);
        }

        private static string PastaComData(string dentroDe, out string versao)
        {
            for (var t = DateTime.Now; ; t = t.AddSeconds(1))
            {
                versao = t.ToString(FormatoData, CultureInfo.InvariantCulture);
                var p = Path.Combine(dentroDe, versao);
                if (!Directory.Exists(p)) return p;
            }
        }

        // ================= saves guardados =================

        public sealed class Info { public string Jogo { get; set; } = ""; public string Usuario { get; set; } = ""; public string Digital { get; set; } = ""; public int Arquivos { get; set; } public long Bytes { get; set; } }
        public sealed class Versao { public string Chave = "", Id = "", Pasta = ""; public DateTime Data; public Info Info = new(); public string Dados => Path.Combine(Pasta, "dados"); }
        public sealed class Jogo { public string Chave = "", Nome = ""; public List<Versao> Versoes = new(); }

        private static List<Versao> LerVersoes(string raiz, string chave)
        {
            var r = new List<Versao>();
            var dir = Path.Combine(raiz, chave);
            if (!Directory.Exists(dir)) return r;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var id = Path.GetFileName(d);
                if (!VersaoValida.IsMatch(id) || !DateTime.TryParseExact(id, FormatoData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)) continue;
                try { r.Add(new Versao { Chave = chave, Id = id, Pasta = d, Data = data, Info = JsonSerializer.Deserialize<Info>(File.ReadAllText(Path.Combine(d, "info.json"))) ?? new() }); }
                catch { /* cópia interrompida no meio: sem info.json não vale */ }
            }
            return r.OrderByDescending(v => v.Id).ToList();
        }

        public static List<Versao> Versoes(string chave) => LerVersoes(PastaGuardados, chave);

        private static List<Jogo> LerJogos(string raiz)
        {
            if (!Directory.Exists(raiz)) return new();
            return Directory.GetDirectories(raiz).Select(Path.GetFileName).Where(c => ChaveValida.IsMatch(c))
                .Select(c => { var v = LerVersoes(raiz, c); return new Jogo { Chave = c, Versoes = v, Nome = v.Select(x => x.Info.Jogo).FirstOrDefault(n => n.Length > 0) ?? c }; })
                .Where(j => j.Versoes.Count > 0).OrderBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public static List<Jogo> Jogos() => LerJogos(PastaGuardados);
        /// <summary>Saves que estavam no emulador e foram trocados (nunca são apagados pelo app).</summary>
        public static List<Versao> Backups() => LerJogos(PastaBackups).SelectMany(j => j.Versoes).OrderByDescending(v => v.Id).ToList();

        public static List<DispositivoPareado> Aparelhos() => ConfigService.Atual.Pareados.ToList().Where(p => p.Nome.StartsWith("Nintendo Switch", StringComparison.OrdinalIgnoreCase)).ToList();

        private static void GravarInfo(string pasta, Info i) => File.WriteAllText(Path.Combine(pasta, "info.json"), JsonSerializer.Serialize(i));

        // ================= receber do Switch =================

        private sealed class Envio { public Info Info; public int Arquivos; public long Bytes; }
        private static readonly Dictionary<string, Envio> Envios = new();

        private static string Limpo(string s, int max)
        {
            s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }

        /// <summary>Todo envio começa aqui: diz quantos arquivos e bytes vêm, para Confirmar saber se chegou tudo.</summary>
        public static (bool ok, string texto) Comecar(string chave, string jogo, string usuario, int arquivos, long bytes)
        {
            if (!ChaveValida.IsMatch(chave)) return (false, "código de jogo inválido");
            if (arquivos <= 0) return (false, "este save está vazio");
            if (arquivos > MaxArquivos) return (false, "arquivos demais neste save");
            lock (Trava)
            {
                var disco = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(PastaBase)));
                if (disco.AvailableFreeSpace < bytes * 3 + 200L * 1024 * 1024) return (false, "o PC está sem espaço no disco");
                var st = Recebendo(chave);
                if (Directory.Exists(st)) Directory.Delete(st, true);
                Directory.CreateDirectory(st);
                Envios[chave] = new Envio { Info = new Info { Jogo = Limpo(jogo, 120), Usuario = Limpo(usuario, 40) }, Arquivos = arquivos, Bytes = bytes };
            }
            return (true, "");
        }

        public static (bool ok, string texto) CriarPasta(string chave, string nome)
        {
            lock (Trava)
            {
                if (!Envios.ContainsKey(chave)) return (false, "envio não começado");
                var d = CaminhoSeguro(Recebendo(chave), nome);
                if (d == null) return (false, "nome de pasta que o Windows não aceita: " + nome);
                Directory.CreateDirectory(d);
                return (true, "");
            }
        }

        /// <summary>arquivoTemp null = arquivo de 0 byte (existe em vários jogos). sha = SHA-256 calculado no Switch.</summary>
        public static (bool ok, string texto) Receber(string chave, string nome, string sha, string arquivoTemp)
        {
            lock (Trava)
            {
                if (!Envios.ContainsKey(chave)) return (false, "envio não começado");
                var d = CaminhoSeguro(Recebendo(chave), nome);
                if (d == null) return (false, "nome de arquivo que o Windows não aceita: " + nome);
                if (File.Exists(d)) return (false, "arquivo repetido: " + nome);
                Directory.CreateDirectory(Path.GetDirectoryName(d));
                if (arquivoTemp == null) { File.WriteAllBytes(d, Array.Empty<byte>()); return (true, ""); }
                if (!string.Equals(Sha(arquivoTemp), sha, StringComparison.OrdinalIgnoreCase)) return (false, "o arquivo chegou diferente, tente de novo");
                File.Move(arquivoTemp, d);
                return (true, "");
            }
        }

        /// <summary>Sobe a cada save guardado ou colocado no emulador; a tela olha isto para se atualizar.</summary>
        public static int Mudancas { get; private set; }

        /// <summary>Confere o que chegou, guarda a cópia e tenta colocar no emulador. estado: trocado | guardado | conflito.</summary>
        public static (bool ok, string estado, string texto) Confirmar(string chave)
        {
            lock (Trava)
            {
                if (!Envios.TryGetValue(chave, out var envio)) return (false, "", "envio não começado");
                var st = Recebendo(chave);
                var arq = Arquivos(st);
                long bytes = arq.Sum(a => new FileInfo(a).Length);
                if (arq.Length != envio.Arquivos || bytes != envio.Bytes) return (false, "", "o save chegou incompleto, tente de novo");
                if (arq.All(SaudeSavesService.EmBranco)) return (false, "", "este save está em branco, não guardei");

                var info = envio.Info; info.Arquivos = arq.Length; info.Bytes = bytes; info.Digital = Digital(st);
                var doUsuario = Versoes(chave).Where(v => v.Info.Usuario == info.Usuario).ToList();
                Versao versao = doUsuario.FirstOrDefault();
                string texto;
                if (versao != null && versao.Info.Digital == info.Digital) texto = "O PC já tinha este save.";
                else
                {
                    var pasta = PastaComData(Path.Combine(PastaGuardados, chave), out var id);
                    Directory.CreateDirectory(pasta);
                    Directory.Move(st, Path.Combine(pasta, "dados"));
                    GravarInfo(pasta, info);      // por último: cópia sem info.json não vale
                    versao = new Versao { Chave = chave, Id = id, Pasta = pasta, Info = info };
                    texto = "Guardado no PC.";
                    foreach (var velha in doUsuario.Skip(MaxVersoes - 1)) { try { Directory.Delete(velha.Pasta, true); } catch (Exception ex) { Log.Warn("Cópia antiga do Switch: " + ex.Message); } }
                }
                if (Directory.Exists(st)) Directory.Delete(st, true);
                Envios.Remove(chave);
                Mudancas++;
                Log.Info($"Save do Switch recebido: {info.Jogo} ({chave}), {info.Arquivos} arquivo(s)");
                var (estado, t) = Colocar(versao, false);
                return (true, estado, (texto + " " + t).Trim());
            }
        }

        /// <summary>Coloca no emulador a cópia mais nova deste usuário do Switch, mesmo havendo um save diferente lá (a pessoa confirmou).</summary>
        public static (bool ok, string estado, string texto) Aplicar(string chave, string usuario)
        {
            if (!ChaveValida.IsMatch(chave)) return (false, "", "código de jogo inválido");
            var v = Versoes(chave).FirstOrDefault(x => x.Info.Usuario == Limpo(usuario, 40));
            if (v == null) return (false, "", "o PC não tem este save");
            var (estado, t) = Colocar(v, true);
            return (estado == "trocado", estado, t);
        }

        /// <summary>Põe uma cópia no emulador. forcar=false não mexe num save que a pessoa fez no próprio emulador.</summary>
        public static (string estado, string texto) Colocar(Versao v, bool forcar)
        {
            lock (Trava)
            {
                var emu = AcharEmulador();
                if (emu == null) return ("guardado", "");
                var destino = PastaNoEmulador(emu, v.Chave);
                if (destino == null) return ("guardado", $"Não coloquei no {emu.Nome}: {emu.Erro}.");
                var novo = Digital(v.Dados);
                if (novo != v.Info.Digital) return ("guardado", "Esta cópia foi alterada ou está incompleta: não coloquei no emulador.");
                var la = Arquivos(destino);
                bool temSave = la.Length > 0 && !la.All(SaudeSavesService.EmBranco);
                if (temSave)
                {
                    var atual = Digital(destino);
                    if (atual == novo) return ("trocado", $"O {emu.Nome} já está com este save.");
                    // conhecido = veio deste mesmo usuário do Switch, então nada feito no PC se perde
                    if (!forcar && Versoes(v.Chave).All(x => x.Info.Usuario != v.Info.Usuario || x.Info.Digital != atual))
                        return ("conflito", $"O {emu.Nome} tem outro save deste jogo, de {la.Max(File.GetLastWriteTime):dd/MM/yyyy HH:mm}.");
                }
                if (EmuladorAberto()) return ("guardado", $"O {emu.Nome} está aberto: feche e use “Colocar no {emu.Nome}” no PC.");

                // prepara ao lado e troca por último: se algo falhar no meio, o save antigo continua inteiro
                var lado = destino + ".gmh-novo"; var velho = destino + ".gmh-velho";
                if (Directory.Exists(lado)) Directory.Delete(lado, true);
                if (Directory.Exists(velho)) return ("guardado", "Sobrou uma troca pela metade em " + velho + ". Confira essa pasta antes.");
                CopiarArvore(v.Dados, lado);
                if (la.Length > 0)
                {
                    var bk = PastaComData(Path.Combine(PastaBackups, v.Chave), out _);
                    CopiarArvore(destino, Path.Combine(bk, "dados"));
                    GravarInfo(bk, new Info { Jogo = v.Info.Jogo, Usuario = emu.Nome, Arquivos = la.Length, Bytes = la.Sum(a => new FileInfo(a).Length), Digital = Digital(Path.Combine(bk, "dados")) });
                }
                if (Directory.Exists(destino)) Directory.Move(destino, velho);
                try { Directory.Move(lado, destino); }
                catch { if (Directory.Exists(velho) && !Directory.Exists(destino)) Directory.Move(velho, destino); throw; }
                if (Directory.Exists(velho)) Directory.Delete(velho, true);
                Mudancas++;
                Log.Info($"Save do Switch colocado no {emu.Nome}: {v.Info.Jogo} ({v.Chave} {v.Id})");
                return ("trocado", $"Colocado no {emu.Nome}." + (temSave ? " O save que estava lá ficou em backup." : ""));
            }
        }

        // ================= textos para o programa do Switch =================

        private static string Campo(string s) => (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');

        /// <summary>Linha 1: "E", emulador, usuário, aviso. Depois um "J" por jogo guardado ou existente no emulador: chave, data da última cópia, usuário dela.</summary>
        public static string TextoJogos()
        {
            var e = AcharEmulador();
            var s = new StringBuilder();
            s.Append($"E\t{Campo(e?.Nome)}\t{Campo(e?.Escolhido?.Nome)}\t{Campo(e?.Erro)}\n");
            foreach (var j in Jogos())
                foreach (var v in j.Versoes.GroupBy(x => x.Info.Usuario).Select(g => g.First()))
                    s.Append($"J\t{j.Chave}\t{v.Data:dd/MM HH:mm}\t{Campo(v.Info.Usuario)}\n");
            return s.ToString();
        }

        /// <summary>O que dá para trazer de volta: o save do emulador ("emu") e as cópias guardadas. Colunas: id, título, detalhe.</summary>
        public static string TextoVersoes(string chave)
        {
            if (!ChaveValida.IsMatch(chave)) return "";
            var s = new StringBuilder();
            var e = AcharEmulador();
            var p = PastaNoEmulador(e, chave);
            var arq = p == null ? Array.Empty<string>() : Arquivos(p);
            if (arq.Length > 0 && !arq.All(SaudeSavesService.EmBranco))
                s.Append($"emu\tSave do {e.Nome}\tmudou em {arq.Max(File.GetLastWriteTime):dd/MM/yyyy HH:mm}\n");
            foreach (var v in Versoes(chave)) s.Append($"{v.Id}\tEnviado em {v.Data:dd/MM/yyyy HH:mm}\t{Campo(v.Info.Usuario)}\n");
            return s.ToString();
        }

        private static string PastaDaVersao(string chave, string versao)
        {
            if (!ChaveValida.IsMatch(chave)) return null;
            if (versao == "emu") return PastaNoEmulador(AcharEmulador(), chave);
            return VersaoValida.IsMatch(versao) ? Path.Combine(PastaGuardados, chave, versao, "dados") : null;
        }

        /// <summary>"D" + pasta, ou "F" + tamanho + SHA-256 + arquivo.</summary>
        public static (bool ok, string texto) TextoArquivos(string chave, string versao)
        {
            var p = PastaDaVersao(chave, versao);
            if (p == null || !Directory.Exists(p)) return (false, "o PC não tem este save");
            if (versao == "emu" && EmuladorAberto()) return (false, "feche o emulador no PC antes");
            var s = new StringBuilder();
            foreach (var d in Directory.GetDirectories(p, "*", SearchOption.AllDirectories).OrderBy(x => x)) s.Append($"D\t{Path.GetRelativePath(p, d).Replace('\\', '/')}\n");
            foreach (var f in Arquivos(p)) s.Append($"F\t{new FileInfo(f).Length}\t{Sha(f)}\t{Path.GetRelativePath(p, f).Replace('\\', '/')}\n");
            return (true, s.ToString());
        }

        public static byte[] Baixar(string chave, string versao, string nome)
        {
            var p = PastaDaVersao(chave, versao);
            var f = p == null ? null : CaminhoSeguro(p, nome);
            return f != null && File.Exists(f) && new FileInfo(f).Length <= MaxArquivo ? File.ReadAllBytes(f) : null;
        }
    }
}
