// ======================================================================================================
//  ARQUIVO: Services/SavesR4Service.cs
//  SAVES DO CARTAO R4 (jogos de DS e GBA do flashcard) PELO LEITOR DE CARTAO DO PC (3.4.42, so na Padrao).
//  Por que assim: o 3DS nao le o microSD deste R4 (clone que nem o TWiLight reconhece) e o R4 em modo DS so tem Wi-Fi aberto/WEP.
//  Entao a pessoa tira o microSD do R4 e coloca no PC. Detalhes e testes: docs/3DS-E-SWITCH.md.
//    1. ACHAR O CARTAO: unidades removiveis com sinais de R4 (pastas R4iMenu, TTMenu, _system_, roms, GameModeHub do nosso programa do R4, ou .nds na raiz).
//    2. LISTAR: todos os .sav ate 8 pastas de fundo (fora R4iMenu, TTMenu, _system_, GameModeHub e ocultas). Marca os EM BRANCO (vazios, so 00 ou so FF)
//       e os de mesmo nome em pastas diferentes (o TWiLight usa a pasta "saves"; o R4 grava ao lado do jogo). Nunca junta saves so pelo nome: a chave e o caminho no cartao.
//    3. COPIAR PARA O PC: so leitura no cartao. Vai para saves-r4\copias\<aaaaMMdd-HHmmss>\ (mesmas pastas do cartao) + info.json, e cada copia e conferida (SHA-256).
//       Se nada mudou desde a ultima copia, nao cria outra. O app nunca apaga copias.
//    4. DEVOLVER AO CARTAO: um save de uma copia volta para o mesmo caminho no cartao. Recusa save em branco. Antes, o save que esta no cartao vai para saves-r4\backup\<data>\
//       (conferido); grava num arquivo temporario no cartao, confere, troca e confere de novo; se der errado, poe o antigo de volta.
//  Teste sem cartao de verdade: GMH_SAVESR4_TESTE=<pasta que faz o papel do microSD>. Tela: Views/SavesR4View.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class SavesR4Service
    {
        private const string FormatoData = "yyyyMMdd-HHmmss";
        private const int MaxNivel = 8, MaxSaves = 2000;
        private const long MaxSave = 32L * 1024 * 1024;   // save de DS vai até 8 MB; GBA até 128 KB
        private static readonly string[] Ignorar = { "r4imenu", "ttmenu", "_system_", "gamemodehub", "system volume information", "$recycle.bin" };
        private static readonly string[] Sinais = { "R4iMenu", "TTMenu", "_system_", "_DS_MENU.DAT", "roms", "GameModeHub", "GBA_Backup" };
        private static readonly object Trava = new();

        public static string PastaBase => Path.Combine(Paths.DataDir, "saves-r4");
        public static string PastaCopias => Path.Combine(PastaBase, "copias");
        public static string PastaBackups => Path.Combine(PastaBase, "backup");

        // ================= achar o cartão =================

        public sealed class Cartao { public string Raiz = "", Nome = ""; public long Livre; public bool Teste; }

        /// <summary>Cartões de R4 ligados agora (normalmente um só).</summary>
        public static List<Cartao> Cartoes()
        {
            var r = new List<Cartao>();
            var teste = Environment.GetEnvironmentVariable("GMH_SAVESR4_TESTE");
            if (!string.IsNullOrEmpty(teste))
            {
                if (Directory.Exists(teste)) r.Add(new Cartao { Raiz = Path.GetFullPath(teste), Nome = "Cartão de teste", Livre = Livre(teste), Teste = true });
                return r;
            }
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Removable || !d.IsReady) continue;
                    var raiz = d.RootDirectory.FullName;
                    if (!PareceR4(raiz)) continue;
                    var rotulo = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "microSD" : d.VolumeLabel.Trim();
                    r.Add(new Cartao { Raiz = raiz, Nome = $"{rotulo} ({raiz.TrimEnd('\\')})", Livre = d.AvailableFreeSpace });
                }
                catch { /* leitor sem cartão, unidade sumindo no meio */ }
            }
            return r;
        }

        private static long Livre(string pasta) { try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(pasta))).AvailableFreeSpace; } catch { return 0; } }

        private static bool PareceR4(string raiz)
        {
            foreach (var s in Sinais) if (Directory.Exists(Path.Combine(raiz, s)) || File.Exists(Path.Combine(raiz, s))) return true;
            try { return Directory.EnumerateFiles(raiz, "*.nds").Any(); } catch { return false; }
        }

        // ================= listar os saves =================

        public sealed class Save
        {
            public string Rel = "", Caminho = "", Sha = "";   // Rel: caminho no cartão com "/" (é a chave do save)
            public long Bytes;
            public bool Branco, Gba;
            public DateTime Modificado;
            public string Nome => Path.GetFileNameWithoutExtension(Rel);
            public string Pasta => Rel.Contains('/') ? Rel.Substring(0, Rel.LastIndexOf('/')) : "";
        }

        public sealed class Leitura { public List<Save> Saves = new(); public List<string> Avisos = new(); }

        /// <summary>Lê o cartão (só leitura). Os de mesmo nome em pastas diferentes ficam lado a lado na lista.</summary>
        public static Leitura Listar(string raiz)
        {
            var l = new Leitura();
            Procurar(raiz, raiz, 1, l);
            l.Saves = l.Saves.OrderBy(s => s.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Rel, StringComparer.OrdinalIgnoreCase).ToList();
            return l;
        }

        private static void Procurar(string raiz, string pasta, int nivel, Leitura l)
        {
            if (l.Saves.Count >= MaxSaves) return;
            IEnumerable<string> arquivos, pastas;
            try { arquivos = Directory.GetFiles(pasta, "*.sav"); pastas = Directory.GetDirectories(pasta); }
            catch (Exception ex) { l.Avisos.Add($"Não consegui ler a pasta {Rel(raiz, pasta)}: {ex.Message}"); return; }
            foreach (var f in arquivos)
            {
                try
                {
                    var fi = new FileInfo(f);
                    if (fi.Name.StartsWith('.') || fi.Attributes.HasFlag(FileAttributes.Hidden)) continue;
                    if (fi.Length > MaxSave) { l.Avisos.Add($"{Rel(raiz, f)} é grande demais para ser um save ({fi.Length / 1048576} MB): ficou de fora."); continue; }
                    var (sha, branco) = Ler(f);
                    var rel = Rel(raiz, f);
                    l.Saves.Add(new Save
                    {
                        Rel = rel, Caminho = f, Sha = sha, Bytes = fi.Length, Branco = branco, Modificado = fi.LastWriteTime,
                        Gba = rel.Contains("gba", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.ChangeExtension(f, ".gba")),
                    });
                    if (l.Saves.Count >= MaxSaves) { l.Avisos.Add($"Mais de {MaxSaves} saves: só os primeiros foram lidos."); return; }
                }
                catch (Exception ex) { l.Avisos.Add($"Não consegui ler {Rel(raiz, f)}: {ex.Message}"); }
            }
            foreach (var d in pastas)
            {
                var nome = Path.GetFileName(d);
                if (nome.StartsWith('.') || Ignorar.Contains(nome.ToLowerInvariant())) continue;
                try { if (new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.Hidden)) continue; } catch { continue; }
                if (nivel >= MaxNivel) { l.Avisos.Add($"A pasta {Rel(raiz, d)} está funda demais (mais de {MaxNivel} níveis): não olhei dentro."); continue; }
                Procurar(raiz, d, nivel + 1, l);
            }
        }

        private static string Rel(string raiz, string caminho) => Path.GetRelativePath(raiz, caminho).Replace('\\', '/');

        /// <summary>SHA-256 e se o save está em branco (vazio, só 00 ou só FF: o jogo nunca gravou nele).</summary>
        private static (string sha, bool branco) Ler(string arquivo)
        {
            using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[65536];
            int lidos, primeiro = -1; bool igual = true;
            while ((lidos = f.Read(buf, 0, buf.Length)) > 0)
            {
                h.AppendData(buf, 0, lidos);
                if (!igual) continue;
                if (primeiro < 0) primeiro = buf[0];
                for (int i = 0; i < lidos; i++) if (buf[i] != primeiro) { igual = false; break; }
            }
            return (Convert.ToHexString(h.GetHashAndReset()), primeiro < 0 || (igual && (primeiro == 0x00 || primeiro == 0xFF)));
        }

        private static string Sha(string arquivo) => Ler(arquivo).sha;

        // ================= cópias no PC =================

        public sealed class ItemInfo { public string Rel { get; set; } = ""; public string Sha { get; set; } = ""; public long Bytes { get; set; } public bool Branco { get; set; } }
        public sealed class Info { public string Cartao { get; set; } = ""; public List<ItemInfo> Saves { get; set; } = new(); }
        public sealed class Copia { public string Id = "", Pasta = ""; public DateTime Data; public Info Info = new(); public string Dados => Path.Combine(Pasta, "dados"); }

        public static List<Copia> Copias() => LerCopias(PastaCopias);
        public static List<Copia> Backups() => LerCopias(PastaBackups);

        private static List<Copia> LerCopias(string raiz)
        {
            var r = new List<Copia>();
            if (!Directory.Exists(raiz)) return r;
            foreach (var d in Directory.GetDirectories(raiz))
            {
                var id = Path.GetFileName(d);
                if (!DateTime.TryParseExact(id, FormatoData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)) continue;
                try { r.Add(new Copia { Id = id, Pasta = d, Data = data, Info = JsonSerializer.Deserialize<Info>(File.ReadAllText(Path.Combine(d, "info.json"))) ?? new() }); }
                catch { /* cópia interrompida no meio: sem info.json não vale */ }
            }
            return r.OrderByDescending(c => c.Id).ToList();
        }

        private static string PastaComData(string dentroDe, out string id)
        {
            for (var t = DateTime.Now; ; t = t.AddSeconds(1))
            {
                id = t.ToString(FormatoData, CultureInfo.InvariantCulture);
                var p = Path.Combine(dentroDe, id);
                if (!Directory.Exists(p)) return p;
            }
        }

        /// <summary>Destino seguro dentro de uma pasta: recusa ".." e caminho absoluto (o Rel vem do cartão ou do info.json).</summary>
        private static string Dentro(string baseDir, string rel)
        {
            if (string.IsNullOrEmpty(rel) || rel.Split('/').Any(p => p.Length == 0 || p == "." || p == "..")) return null;
            var raiz = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(raiz, rel.Replace('/', Path.DirectorySeparatorChar)));
            return full.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) ? full : null;
        }

        /// <summary>Copia todos os saves do cartão para o PC e confere cada um. ok=false só se algum falhou.</summary>
        public static (bool ok, string texto, Copia copia) CopiarParaPc(Cartao c)
        {
            lock (Trava)
            {
                var l = Listar(c.Raiz);
                if (l.Saves.Count == 0) return (false, "Não achei nenhum save (.sav) no cartão.", null);
                var ultima = Copias().FirstOrDefault();
                if (ultima != null && Igual(ultima.Info.Saves, l.Saves))
                    return (true, $"Nada mudou desde a última cópia ({ultima.Data:dd/MM/yyyy HH:mm}). Não precisei copiar de novo.", ultima);

                Directory.CreateDirectory(PastaCopias);
                var pasta = PastaComData(PastaCopias, out var id);
                var info = new Info { Cartao = c.Nome };
                var erros = new List<string>();
                foreach (var s in l.Saves)
                {
                    try
                    {
                        var destino = Dentro(Path.Combine(pasta, "dados"), s.Rel) ?? throw new IOException("caminho estranho");
                        Directory.CreateDirectory(Path.GetDirectoryName(destino));
                        File.Copy(s.Caminho, destino, false);
                        if (Sha(destino) != s.Sha) { File.Delete(destino); throw new IOException("a cópia saiu diferente do cartão"); }
                        info.Saves.Add(new ItemInfo { Rel = s.Rel, Sha = s.Sha, Bytes = s.Bytes, Branco = s.Branco });
                    }
                    catch (Exception ex) { erros.Add($"{s.Rel}: {ex.Message}"); Log.Info($"Saves R4: falhou {s.Rel}: {ex.Message}"); }
                }
                if (info.Saves.Count == 0) { try { Directory.Delete(pasta, true); } catch { } return (false, "Nenhum save foi copiado:\n" + string.Join("\n", erros.Take(8)), null); }
                File.WriteAllText(Path.Combine(pasta, "info.json"), JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));
                Log.Info($"Saves R4: {info.Saves.Count} copiados de {c.Nome} para {pasta}");
                var copia = new Copia { Id = id, Pasta = pasta, Data = DateTime.ParseExact(id, FormatoData, CultureInfo.InvariantCulture), Info = info };
                var brancos = info.Saves.Count(x => x.Branco);
                var texto = $"{info.Saves.Count} save(s) copiado(s) e conferido(s)." + (brancos > 0 ? $" {brancos} em branco (copiados mesmo assim, só para registro)." : "");
                if (erros.Count > 0) texto += $"\n\n{erros.Count} com erro:\n" + string.Join("\n", erros.Take(8));
                return (erros.Count == 0, texto, copia);
            }
        }

        private static bool Igual(List<ItemInfo> a, List<Save> b) =>
            a.Count == b.Count && a.Select(x => x.Rel.ToLowerInvariant() + "|" + x.Sha).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(b.Select(x => x.Rel.ToLowerInvariant() + "|" + x.Sha).OrderBy(x => x, StringComparer.Ordinal));

        // ================= devolver ao cartão =================

        public sealed class Opcao { public Copia Copia; public ItemInfo Item; public string Arquivo => Path.Combine(Copia.Dados, Item.Rel.Replace('/', Path.DirectorySeparatorChar)); }

        /// <summary>Versões guardadas no PC que podem voltar para este caminho do cartão: com conteúdo, diferentes do que está lá agora, sem repetir (a mais nova de cada).</summary>
        public static List<Opcao> Opcoes(string rel, string shaAtual, List<Copia> copias = null)
        {
            var vistos = new HashSet<string> { shaAtual ?? "" };
            var r = new List<Opcao>();
            foreach (var c in (copias ?? Copias()).Concat(Backups()).OrderByDescending(c => c.Id))
            {
                var it = c.Info.Saves.FirstOrDefault(x => x.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));
                if (it == null || it.Branco || !vistos.Add(it.Sha)) continue;
                r.Add(new Opcao { Copia = c, Item = it });
            }
            return r;
        }

        /// <summary>Coloca a versão escolhida no cartão. O save que estava lá vai antes para o backup do PC.</summary>
        public static (bool ok, string texto) Devolver(Cartao c, Opcao o)
        {
            lock (Trava)
            {
                if (o.Item.Branco) return (false, "Esse save está em branco: não coloco no cartão.");
                var origem = o.Arquivo;
                if (!File.Exists(origem)) return (false, "A cópia sumiu do PC.");
                var (shaOrigem, branco) = Ler(origem);
                if (branco) return (false, "Esse save está em branco: não coloco no cartão.");
                if (shaOrigem != o.Item.Sha) return (false, "A cópia guardada no PC não bate com a conferência dela (pode ter sido mexida). Não usei.");
                var destino = Dentro(c.Raiz, o.Item.Rel);
                if (destino == null) return (false, "Caminho estranho no cartão.");
                if (!Directory.Exists(Path.GetDirectoryName(destino))) return (false, $"A pasta {Path.GetDirectoryName(o.Item.Rel.Replace('/', '\\'))} não existe mais no cartão.");
                if (Livre(c.Raiz) < o.Item.Bytes * 2 + 65536) return (false, "O cartão está quase cheio.");

                // 1. o save que está no cartão vai para o backup (conferido)
                string backup = null;
                if (File.Exists(destino))
                {
                    var (shaAtual, brancoAtual) = Ler(destino);
                    if (shaAtual == shaOrigem) return (true, "O cartão já tem exatamente esse save.");
                    Directory.CreateDirectory(PastaBackups);
                    var pasta = PastaComData(PastaBackups, out _);
                    backup = Dentro(Path.Combine(pasta, "dados"), o.Item.Rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(destino, backup, false);
                    if (Sha(backup) != shaAtual) return (false, "Não consegui guardar o save que estava no cartão. Nada foi trocado.");
                    var info = new Info { Cartao = c.Nome + " (antes de devolver)", Saves = { new ItemInfo { Rel = o.Item.Rel, Sha = shaAtual, Bytes = new FileInfo(destino).Length, Branco = brancoAtual } } };
                    File.WriteAllText(Path.Combine(pasta, "info.json"), JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));
                }

                // 2. grava ao lado, confere, troca, confere de novo
                var temp = destino + ".gmh-novo";
                try
                {
                    File.Copy(origem, temp, true);
                    if (Sha(temp) != shaOrigem) throw new IOException("o arquivo gravado no cartão saiu diferente");
                    File.Copy(temp, destino, true);
                    if (Sha(destino) != shaOrigem) throw new IOException("o save no cartão saiu diferente");
                    File.Delete(temp);
                    Log.Info($"Saves R4: devolvido {o.Item.Rel} (cópia {o.Copia.Id}) em {c.Nome}; antigo em {backup ?? "(não havia)"}");
                    return (true, $"Save colocado no cartão e conferido." + (backup != null ? " O que estava lá ficou guardado no PC." : ""));
                }
                catch (Exception ex)
                {
                    Log.Error("Devolver save do R4", ex);
                    try { if (backup != null) File.Copy(backup, destino, true); else if (File.Exists(destino) && Sha(destino) != shaOrigem) File.Delete(destino); } catch { }
                    try { File.Delete(temp); } catch { }
                    return (false, "Não consegui gravar no cartão: " + ex.Message + (backup != null ? "\nO save antigo foi posto de volta (e também está guardado no PC)." : ""));
                }
            }
        }
    }
}
