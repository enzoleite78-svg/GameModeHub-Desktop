// ======================================================================================================
//  ARQUIVO: Services/Saves3dsService.cs
//  SAVES DO NINTENDO 3DS (3.4.21 em diante). O 3DS nao conversa com o EmuSync, entao o PC e a PONTE: o programa do 3DS (pasta GameModeHub-3DS)
//  manda/recebe os arquivos de um backup do Checkpoint e este servico os transforma na pasta de save do emulador (Azahar, Lime3DS ou Citra).
//  Formato (igual nos dois lados): ...\sdmc\Nintendo 3DS\<id0>\<id1>\title\00040000\<lowid>\data\00000001\  == backup do Checkpoint <0xNNNNN Jogo>\<backup>\ (save00.bin, system.dat, subpastas...).
//  Codigo do jogo: o Checkpoint usa (lowid >> 8); AcharTitulo aceita o codigo curto ou o lowid de 8 digitos.
//  Fluxo 3DS->PC: Receber() guarda cada arquivo numa area temporaria (saves-3ds\recebendo\<titulo>); Confirmar() troca o save do emulador SO com o emulador FECHADO,
//    depois de copiar o save antigo para saves-3ds\backup\<titulo>-<data>. Fluxo PC->3DS: Listar()/Baixar() entregam os arquivos do emulador.
//  Seguranca: PartesDoCaminho valida cada caminho (ate 4 niveis, sem .., sem absoluto) e CaminhoSeguro garante que fica dentro da pasta. Limite 64 MB por arquivo e 512 arquivos.
//  Tela do app: Views/Saves3dsView.cs (backups, restaurar, escolher pasta, copia das configuracoes). Rotas HTTP: Server/ControlServer.cs (/3ds/*).
//  Teste sem tocar nos saves reais: GMH_SAVES3DS_TESTE=<pasta que faz o papel de title\00040000>.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>
    /// 3.4.21 — ponte de saves do Nintendo 3DS. O app do 3DS (pasta GameModeHub-3DS) manda/recebe os arquivos de um backup do
    /// Checkpoint (save00.bin, system.dat…) pela rede local; aqui eles viram a pasta de save do emulador (Azahar/Citra/Lime3DS).
    /// Regras de segurança: só arquivos simples (sem subpastas), nomes validados, nada é gravado com o emulador aberto,
    /// e o save que estava lá é copiado para um backup ANTES de ser trocado.
    /// 3.4.22 — tela "Saves do 3DS" (Views/Saves3dsView.cs): pasta escolhida pelo usuário, nomes dos jogos, lista de backups,
    /// restaurar um backup e cópia das configurações para formatar o PC.
    /// </summary>
    public static class Saves3dsService
    {
        private static readonly string[] Emuladores = { "Azahar", "Lime3DS", "Citra" };
        private static readonly string[] ProcessosEmulador = { "azahar", "azahar-qt", "lime3ds", "lime3ds-gui", "citra-qt", "citra" };
        private static readonly Regex NomeValido = new(@"^[A-Za-z0-9._\- ]{1,64}$", RegexOptions.Compiled);
        private const long MaxArquivo = 64L * 1024 * 1024;

        public static string PastaBase => Path.Combine(Paths.DataDir, "saves-3ds");
        public static string PastaBackups => Path.Combine(PastaBase, "backup");
        private static string Staging(string titulo) => Path.Combine(PastaBase, "recebendo", titulo);
        private static string ArquivoNomes => Path.Combine(PastaBase, "nomes.json");

        // ================= pasta do emulador =================

        /// <summary>Acha "...\title\00040000" a partir de qualquer pasta que o usuário escolher (a do emulador, a sdmc, a "Nintendo 3DS"…).</summary>
        public static string ResolverRaiz(string pasta)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(pasta) || !Directory.Exists(pasta)) return null;
                pasta = pasta.TrimEnd('\\', '/');
                if (Path.GetFileName(pasta).Equals("00040000", StringComparison.OrdinalIgnoreCase)) return pasta;
                foreach (var rel in new[] { "00040000", @"title\00040000" })
                    if (Directory.Exists(Path.Combine(pasta, rel))) return Path.Combine(pasta, rel);
                foreach (var baseNand in new[] { pasta, Path.Combine(pasta, "sdmc") })
                {
                    var nand = Path.Combine(baseNand, "Nintendo 3DS");
                    if (!Directory.Exists(nand)) continue;
                    foreach (var id0 in Directory.GetDirectories(nand))
                        foreach (var id1 in Directory.GetDirectories(id0))
                        {
                            var t = Path.Combine(id1, "title", "00040000");
                            if (Directory.Exists(t)) return t;
                        }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Pasta "title\00040000" em uso: a que o usuário escolheu ou, se não houver, a do Azahar (depois Lime3DS e Citra).</summary>
        public static string RaizTitulos(out string emulador)
        {
            // só para testes: GMH_SAVES3DS_TESTE=<pasta que faz o papel de "title\00040000"> (não toca nos saves de verdade)
            var teste = Environment.GetEnvironmentVariable("GMH_SAVES3DS_TESTE");
            if (!string.IsNullOrEmpty(teste) && Directory.Exists(teste)) { emulador = "Teste"; return teste; }

            var escolhida = ResolverRaiz(ConfigService.Atual.Saves3dsPasta);
            if (escolhida != null) { emulador = NomeDoEmulador(escolhida) ?? "Escolhida por você"; return escolhida; }

            var roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (var e in Emuladores)
            {
                var r = ResolverRaiz(Path.Combine(roam, e));
                if (r != null) { emulador = e; return r; }
            }
            emulador = null; return null;
        }

        private static string NomeDoEmulador(string raiz)
        {
            foreach (var e in Emuladores) if (raiz.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0) return e;
            return null;
        }

        private static string PastaDados(string raiz, string titulo) => Path.Combine(raiz, titulo, "data", "00000001");

        // ================= nomes dos jogos (o app do 3DS manda o nome do Checkpoint) =================

        public static Dictionary<string, string> Nomes()
        {
            try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ArquivoNomes)) ?? new(); }
            catch { return new(); }
        }

        private static void GuardarNome(string titulo, string jogo)
        {
            if (string.IsNullOrWhiteSpace(jogo)) return;
            jogo = new string(jogo.Where(c => c >= 0x20 && c < 0x7F).ToArray()).Trim();
            if (jogo.Length == 0) return;
            if (jogo.Length > 60) jogo = jogo.Substring(0, 60);
            try
            {
                var n = Nomes(); n[titulo] = jogo;
                Directory.CreateDirectory(PastaBase);
                File.WriteAllText(ArquivoNomes, JsonSerializer.Serialize(n));
            }
            catch { }
        }

        public static string NomeDoJogo(string titulo) => Nomes().TryGetValue(titulo, out var n) ? n : "";

        // ================= listar / baixar / receber =================

        /// <summary>Aceita "00033500" (8 dígitos) ou o código curto do Checkpoint ("33500"/"0x33500"); devolve o nome da pasta do título.</summary>
        public static string AcharTitulo(string raiz, string token)
        {
            if (raiz == null || string.IsNullOrWhiteSpace(token)) return null;
            token = token.Trim();
            if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) token = token.Substring(2);
            if (token.Length == 0 || token.Length > 8 || !Regex.IsMatch(token, "^[0-9A-Fa-f]+$")) return null;
            var v = uint.Parse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            foreach (var d in Directory.GetDirectories(raiz))
            {
                var nome = Path.GetFileName(d);
                if (!uint.TryParse(nome, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var baixo)) continue;
                if (token.Length == 8 ? baixo == v : (baixo >> 8) == v || baixo == v) return nome;
            }
            return null;
        }

        public sealed class JogoNoEmulador
        {
            public string Id = "", Curto = "", Nome = "", Pasta = "";
            public int Arquivos; public long Bytes; public DateTime? Modificado; public bool Subpastas;
        }

        public static List<JogoNoEmulador> Jogos(out string emulador, out string raiz)
        {
            raiz = RaizTitulos(out emulador);
            var lista = new List<JogoNoEmulador>();
            if (raiz == null) return lista;
            var nomes = Nomes();
            foreach (var d in Directory.GetDirectories(raiz).OrderBy(x => x))
            {
                var titulo = Path.GetFileName(d);
                var dados = PastaDados(raiz, titulo);
                if (!Directory.Exists(dados) || !uint.TryParse(titulo, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var baixo)) continue;
                var arq = Directory.GetFiles(dados, "*", SearchOption.AllDirectories).Select(f => new FileInfo(f)).ToList();
                lista.Add(new JogoNoEmulador
                {
                    Id = titulo, Curto = (baixo >> 8).ToString("X5"), Nome = nomes.TryGetValue(titulo, out var n) ? n : "", Pasta = dados,
                    Arquivos = arq.Count, Bytes = arq.Sum(a => a.Length), Modificado = arq.Count == 0 ? null : arq.Max(a => a.LastWriteTime),
                    Subpastas = Directory.GetDirectories(dados).Length > 0
                });
            }
            return lista;
        }

        public static object Listar()
        {
            var jogos = Jogos(out var emu, out var raiz);
            return new
            {
                ok = raiz != null, emulador = emu ?? "", erro = raiz == null ? "Não achei saves do Azahar/Citra neste PC (abra o jogo uma vez no emulador)" : "",
                jogos = jogos.Select(j => new
                {
                    id = j.Id, curto = j.Curto, subpastas = j.Subpastas,
                    arquivos = Directory.GetFiles(j.Pasta, "*", SearchOption.AllDirectories).Take(512).Select(f => new FileInfo(f)).Select(a => new { nome = Path.GetRelativePath(j.Pasta, a.FullName).Replace('\\', '/'), tamanho = a.Length }),
                    modificado = j.Modificado?.ToString("yyyy-MM-dd HH:mm") ?? ""
                })
            };
        }

        /// <summary>3.4.23: aceita "arq.bin" ou "pasta/arq.bin" (até 4 níveis; cada parte só com letras, números, . _ - e espaço; sem ".." nem ponto/espaço no fim).</summary>
        public static string[] PartesDoCaminho(string nome)
        {
            if (string.IsNullOrEmpty(nome) || nome.Length > 240) return null;
            var partes = nome.Split('/');
            if (partes.Length > 4) return null;
            foreach (var p in partes)
                if (!NomeValido.IsMatch(p) || p == "." || p == ".." || p.EndsWith(".") || p.EndsWith(" ")) return null;
            return partes;
        }

        private static string CaminhoSeguro(string baseDir, string[] partes)
        {
            var full = Path.GetFullPath(Path.Combine(new[] { baseDir }.Concat(partes).ToArray()));
            return full.StartsWith(Path.GetFullPath(baseDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        public static (bool ok, string erro, byte[] dados) Baixar(string token, string nome)
        {
            var partes = PartesDoCaminho(nome);
            if (partes == null) return (false, "nome de arquivo inválido", null);
            var raiz = RaizTitulos(out _);
            var titulo = AcharTitulo(raiz, token);
            if (titulo == null) return (false, "jogo não encontrado no emulador", null);
            var f = CaminhoSeguro(PastaDados(raiz, titulo), partes);
            if (f == null) return (false, "nome de arquivo inválido", null);
            if (!File.Exists(f)) return (false, "arquivo não existe", null);
            return (true, "", File.ReadAllBytes(f));
        }

        /// <summary>Guarda um arquivo recebido numa área temporária; só vira save de verdade em Confirmar.</summary>
        public static (bool ok, string erro) Receber(string token, string nome, string arquivoTemp, bool limpar, string jogo = "")
        {
            var partes = PartesDoCaminho(nome);
            if (partes == null) return (false, "nome de arquivo inválido");
            var raiz = RaizTitulos(out _);
            var titulo = AcharTitulo(raiz, token);
            if (titulo == null) return (false, "jogo não encontrado no emulador — abra o jogo uma vez no Azahar para criar a pasta do save");
            if (new FileInfo(arquivoTemp).Length > MaxArquivo) return (false, "arquivo grande demais");
            var st = Staging(titulo);
            if (limpar && Directory.Exists(st)) Directory.Delete(st, true);
            Directory.CreateDirectory(st);
            var destino = CaminhoSeguro(st, partes);
            if (destino == null) return (false, "nome de arquivo inválido");
            if (Directory.GetFiles(st, "*", SearchOption.AllDirectories).Length >= 512) return (false, "arquivos demais neste save");
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            if (File.Exists(destino)) File.Delete(destino);
            File.Move(arquivoTemp, destino);
            GuardarNome(titulo, jogo);
            return (true, "");
        }

        public static bool EmuladorAberto() =>
            ProcessosEmulador.Any(n => { try { return Process.GetProcessesByName(n).Length > 0; } catch { return false; } });

        private static void CopiarArvore(string de, string para)
        {
            foreach (var f in Directory.GetFiles(de, "*", SearchOption.AllDirectories))
            {
                var alvo = Path.Combine(para, Path.GetRelativePath(de, f));
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                File.Copy(f, alvo, true);
            }
        }

        /// <summary>Troca o save do emulador pelo conteúdo (com subpastas) da pasta "origem", depois de guardar o antigo em backup.</summary>
        private static (bool ok, string resumo) Aplicar(string raiz, string emu, string titulo, string origem)
        {
            var novos = Directory.Exists(origem) ? Directory.GetFiles(origem, "*", SearchOption.AllDirectories) : Array.Empty<string>();
            if (novos.Length == 0) return (false, "nenhum arquivo para gravar");
            if (EmuladorAberto()) return (false, "feche o " + (emu ?? "emulador") + " antes (ele sobrescreveria o arquivo)");

            var dados = PastaDados(raiz, titulo);
            // nome único: dois saves no mesmo segundo não podem sobrescrever o backup um do outro
            var agora = DateTime.Now;
            var bk = Path.Combine(PastaBackups, titulo + "-" + agora.ToString("yyyyMMdd-HHmmss"));
            while (Directory.Exists(bk)) { agora = agora.AddSeconds(1); bk = Path.Combine(PastaBackups, titulo + "-" + agora.ToString("yyyyMMdd-HHmmss")); }
            Directory.CreateDirectory(bk);
            if (Directory.Exists(dados)) CopiarArvore(dados, bk);

            Directory.CreateDirectory(dados);
            foreach (var a in Directory.GetFiles(dados)) File.Delete(a);
            foreach (var s in Directory.GetDirectories(dados)) Directory.Delete(s, true);
            CopiarArvore(origem, dados);
            Log.Info($"Save do 3DS gravado: {titulo} ({novos.Length} arquivo(s)); backup do anterior em {bk}");
            return (true, $"{novos.Length} arquivo(s) gravados no {emu}. O save anterior ficou em backup.");
        }

        /// <summary>Troca o save do emulador pelo que foi recebido do 3DS.</summary>
        public static (bool ok, string resumo) Confirmar(string token)
        {
            var raiz = RaizTitulos(out var emu);
            var titulo = AcharTitulo(raiz, token);
            if (titulo == null) return (false, "jogo não encontrado no emulador");
            var st = Staging(titulo);
            if (!Directory.Exists(st) || Directory.GetFiles(st, "*", SearchOption.AllDirectories).Length == 0) return (false, "nenhum arquivo recebido");
            var r = Aplicar(raiz, emu, titulo, st);
            if (r.ok) Directory.Delete(st, true);
            return r;
        }

        // ================= backups (tela do app) =================

        public sealed class BackupInfo { public string Pasta = "", Id = "", Nome = ""; public DateTime Data; public int Arquivos; public long Bytes; }

        public static List<BackupInfo> Backups()
        {
            var r = new List<BackupInfo>();
            if (!Directory.Exists(PastaBackups)) return r;
            var nomes = Nomes();
            foreach (var d in Directory.GetDirectories(PastaBackups))
            {
                var m = Regex.Match(Path.GetFileName(d), @"^([0-9A-Fa-f]{8})-(\d{8}-\d{6})$");
                if (!m.Success || !DateTime.TryParseExact(m.Groups[2].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)) continue;
                var arq = Directory.GetFiles(d, "*", SearchOption.AllDirectories).Select(f => new FileInfo(f)).ToList();
                r.Add(new BackupInfo { Pasta = d, Id = m.Groups[1].Value.ToUpperInvariant(), Nome = nomes.TryGetValue(m.Groups[1].Value, out var n) ? n : "", Data = data, Arquivos = arq.Count, Bytes = arq.Sum(a => a.Length) });
            }
            return r.OrderByDescending(b => b.Data).ToList();
        }

        /// <summary>Devolve ao emulador o save de um backup (o save atual vira um backup novo, então dá para desfazer).</summary>
        public static (bool ok, string resumo) Restaurar(string pastaBackup)
        {
            var b = Backups().FirstOrDefault(x => string.Equals(x.Pasta, pastaBackup, StringComparison.OrdinalIgnoreCase));
            if (b == null) return (false, "backup não encontrado");
            var raiz = RaizTitulos(out var emu);
            if (raiz == null) return (false, "não achei a pasta de saves do emulador");
            var titulo = AcharTitulo(raiz, b.Id);
            if (titulo == null) return (false, "esse jogo não tem pasta no emulador (abra o jogo uma vez para criá-la)");
            if (Directory.GetFiles(pastaBackup, "*", SearchOption.AllDirectories).Length == 0) return (false, "esse backup está vazio (o jogo ainda não tinha save no emulador)");
            return Aplicar(raiz, emu, titulo, pastaBackup);
        }

        // ================= aparelho =================

        public static List<DispositivoPareado> Aparelhos3ds() =>
            ConfigService.Atual.Pareados.ToList().Where(p => p.Nome.IndexOf("3DS", StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        // ================= cópia das configurações (para formatar o PC) =================

        /// <summary>Zip com o que é preciso para recomeçar: configurações, modos, temas, addons instalados e backups dos saves do 3DS.</summary>
        public static (bool ok, string resumo) ExportarConfiguracoes(string zipDestino)
        {
            try
            {
                var raiz = Paths.DataDir;
                var incluir = new List<string>();
                foreach (var f in new[] { "config.json", "layouts.json", "modo-jogo.ico" }) if (File.Exists(Path.Combine(raiz, f))) incluir.Add(Path.Combine(raiz, f));
                incluir.AddRange(Directory.GetFiles(raiz, "icone-atalho-*.ico"));
                foreach (var pasta in new[] { "addons", "temas", "wallpaper", "wallpapers_desktop" })
                {
                    var p = Path.Combine(raiz, pasta);
                    if (Directory.Exists(p)) incluir.AddRange(Directory.GetFiles(p, "*", SearchOption.AllDirectories));
                }
                if (Directory.Exists(PastaBackups)) incluir.AddRange(Directory.GetFiles(PastaBackups, "*", SearchOption.AllDirectories));
                if (File.Exists(ArquivoNomes)) incluir.Add(ArquivoNomes);
                if (File.Exists(zipDestino)) File.Delete(zipDestino);
                using (var z = ZipFile.Open(zipDestino, ZipArchiveMode.Create))
                {
                    foreach (var f in incluir) z.CreateEntryFromFile(f, Path.GetRelativePath(raiz, f).Replace('\\', '/'), CompressionLevel.Optimal);
                    var leia = z.CreateEntry("LEIA-ME.txt");
                    using var w = new StreamWriter(leia.Open(), new UTF8Encoding(false));
                    w.Write("Cópia das configurações do GameModeHub (" + AppInfo.Versao + ", " + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + ").\r\n\r\n" +
                            "Para recuperar num PC novo: instale o GameModeHub, FECHE-O, e extraia o conteúdo deste zip dentro de %APPDATA%\\GameModeHub (substituindo os arquivos). Depois abra o app.\r\n" +
                            "Atenção: o config.json guarda os códigos de pareamento do celular e do 3DS, e a opção \"iniciar com o Windows\". Guarde este zip em lugar seguro e não o compartilhe.\r\n" +
                            "Os saves de jogos NÃO estão aqui: eles ficam na nuvem do EmuSync e nos backups do Checkpoint (cartão SD do 3DS).\r\n");
                }
                return (true, $"{incluir.Count} arquivo(s) salvos em {zipDestino}");
            }
            catch (Exception ex) { Log.Error("ExportarConfiguracoes", ex); return (false, ex.Message); }
        }
    }
}
