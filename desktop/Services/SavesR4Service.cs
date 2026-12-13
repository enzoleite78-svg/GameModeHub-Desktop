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
//    5. LIGAR AO PC (3.4.43): cada save do cartao pode ser ligado a um save do PC (RetroArch; 3.4.44: tambem Pokemon Fulldex e melonDS separado, achados sozinhos). O app ve quem mudou e leva ou manda (regras na secao "ligar ao save do PC").
//  Teste sem cartao de verdade: GMH_SAVESR4_TESTE=<pasta que faz o papel do microSD>; GMH_SAVESR4_PC_TESTE=<pasta que faz o papel de RetroArch\saves>; GMH_SAVESR4_FULLDEX_TESTE=<pasta saves do Fulldex>; GMH_SAVESR4_MELONDS_TESTE=<pasta com melonDS.toml>. Tela: Views/SavesR4View.cs.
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
                var novo = File.ReadAllBytes(origem);
                if (Convert.ToHexString(SHA256.HashData(novo)) != o.Item.Sha) return (false, "A cópia guardada no PC não bate com a conferência dela (pode ter sido mexida). Não usei.");
                var r = GravarNoCartao(c, o.Item.Rel, novo, $"cópia {o.Copia.Id}");
                return r;
            }
        }

        /// <summary>Grava um save no cartão com segurança: recusa em branco, guarda antes o que estava lá (conferido), grava ao lado, confere, troca, confere de novo.</summary>
        private static (bool ok, string texto) GravarNoCartao(Cartao c, string rel, byte[] novo, string deOnde)
        {
            if (FimUtil(novo) == 0) return (false, "Esse save está em branco: não coloco no cartão.");
            var shaNovo = Convert.ToHexString(SHA256.HashData(novo));
            var destino = Dentro(c.Raiz, rel);
            if (destino == null) return (false, "Caminho estranho no cartão.");
            if (!Directory.Exists(Path.GetDirectoryName(destino))) return (false, $"A pasta {Path.GetDirectoryName(rel.Replace('/', '\\'))} não existe mais no cartão.");
            if (Livre(c.Raiz) < novo.Length * 2L + 65536) return (false, "O cartão está quase cheio.");

            // 1. o save que está no cartão vai para o backup (conferido)
            string backup = null;
            if (File.Exists(destino))
            {
                var (shaAtual, brancoAtual) = Ler(destino);
                if (shaAtual == shaNovo) return (true, "O cartão já tem exatamente esse save.");
                Directory.CreateDirectory(PastaBackups);
                var pasta = PastaComData(PastaBackups, out _);
                backup = Dentro(Path.Combine(pasta, "dados"), rel);
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                File.Copy(destino, backup, false);
                if (Sha(backup) != shaAtual) return (false, "Não consegui guardar o save que estava no cartão. Nada foi trocado.");
                var info = new Info { Cartao = c.Nome + " (antes de trocar)", Saves = { new ItemInfo { Rel = rel, Sha = shaAtual, Bytes = new FileInfo(destino).Length, Branco = brancoAtual } } };
                File.WriteAllText(Path.Combine(pasta, "info.json"), JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));
            }

            // 2. grava ao lado, confere, troca, confere de novo
            var temp = destino + ".gmh-novo";
            try
            {
                File.WriteAllBytes(temp, novo);
                if (Sha(temp) != shaNovo) throw new IOException("o arquivo gravado no cartão saiu diferente");
                File.Copy(temp, destino, true);
                if (Sha(destino) != shaNovo) throw new IOException("o save no cartão saiu diferente");
                File.Delete(temp);
                Log.Info($"Saves R4: gravado {rel} ({deOnde}) em {c.Nome}; antigo em {backup ?? "(não havia)"}");
                return (true, "Save colocado no cartão e conferido." + (backup != null ? " O que estava lá ficou guardado no PC." : ""));
            }
            catch (Exception ex)
            {
                Log.Error("Gravar save no cartão R4", ex);
                try { if (backup != null) File.Copy(backup, destino, true); else if (File.Exists(destino) && Sha(destino) != shaNovo) File.Delete(destino); } catch { }
                try { File.Delete(temp); } catch { }
                return (false, "Não consegui gravar no cartão: " + ex.Message + (backup != null ? "\nO save antigo foi posto de volta (e também está guardado no PC)." : ""));
            }
        }

        // ================= ligar ao save do PC (3.4.43) =================
        //  Cada save do cartão pode ser ligado a UM arquivo de save do PC (normalmente o RetroArch, cuja pasta "saves" é a mesma que o Switch usa pela aba RetroArch).
        //  Formatos: .sav e .srm são o save puro (iguais ao do R4); .dsv (DeSmuME) é o save puro + rodapé de 122 bytes, que é mantido.
        //  O R4 guarda o save com 512 KB (completa com 00 ou FF); o emulador pode guardar menor (ex.: 8 KB). Dois saves são "iguais" se o começo bate e o resto do maior é só preenchimento.
        //  Para saber quem mudou, a ligação guarda o miolo dos dois na última vez que ficaram iguais (Base = "miolo do cartão|miolo do PC"):
        //    só o cartão mudou -> levar ao PC; só o PC mudou -> mandar ao cartão; os dois mudaram (ou nunca foram iguais) -> CONFLITO, a pessoa escolhe.
        //  Nunca grava save em branco por cima de save com conteúdo. Nunca grava com o emulador aberto. Antes de trocar, guarda o antigo (PC: saves-r4\backup-pc; cartão: saves-r4\backup).

        private const int RodapeDsv = 122;
        private static readonly string[] PastasDs = { "melonDS", "melonDS DS", "DeSmuME", "DeSmuME 2015", "NooDS" };
        private static readonly string[] PastasGba = { "mGBA", "gpSP", "VBA-M", "VBA Next", "Meteor", "Beetle GBA", "Beetle GBA (mednafen)" };
        public static string PastaBackupsPc => Path.Combine(PastaBase, "backup-pc");

        /// <summary>A pasta "saves" do RetroArch que o GameModeHub conhece (a do PC, se ligada na aba RetroArch). null = não há.</summary>
        public static string PastaRetroArch
        {
            get
            {
                var teste = Environment.GetEnvironmentVariable("GMH_SAVESR4_PC_TESTE");
                if (!string.IsNullOrEmpty(teste)) return teste;
                try { var p = RetroArchNuvemService.PastaDe("saves"); return Directory.Exists(p) ? p : null; } catch { return null; }
            }
        }

        public static bool EmuladorAberto()
        {
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        var n = p.ProcessName.ToLowerInvariant();
                        if (n == "retroarch" || n.Contains("fulldex") || n == "melonds" || n.StartsWith("desmume") || n == "mgba" || n.StartsWith("visualboyadvance") || n == "nocashgba" || n == "nogba") return true;
                    }
                    catch { }
                }
            return false;
        }

        public static SavesR4Ligacao Ligacao(string rel) => ConfigService.Atual.SavesR4Ligacoes.FirstOrDefault(l => l.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));

        public static void Ligar(string rel, string destino)
        {
            ConfigService.Atual.SavesR4Ligacoes.RemoveAll(l => l.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));
            ConfigService.Atual.SavesR4Ligacoes.Add(new SavesR4Ligacao { Rel = rel, Destino = destino });
            ConfigService.Salvar(true);
            Log.Info($"Saves R4: {rel} ligado a {destino}");
        }

        public static void Desligar(string rel)
        {
            ConfigService.Atual.SavesR4Ligacoes.RemoveAll(l => l.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));
            ConfigService.Salvar(true);
        }

        public sealed class Sugestao { public string Caminho = "", Rotulo = ""; public bool Novo; }

        // ---------- onde procurar saves no PC (3.4.44: também Pokémon Fulldex e melonDS separado) ----------

        /// <summary>Pasta "saves" do Pokémon Fulldex (github.com/mamesj/fulldex), que já manda os saves dele à nuvem sozinho. null = não achado.</summary>
        private static DateTime _semFulldexAte, _semMelonAte;
        public static string PastaFulldex
        {
            get
            {
                var teste = Environment.GetEnvironmentVariable("GMH_SAVESR4_FULLDEX_TESTE");
                if (!string.IsNullOrEmpty(teste)) return Directory.Exists(teste) ? teste : null;
                var guardada = ConfigService.Atual.SavesR4Fulldex;
                if (!string.IsNullOrEmpty(guardada) && File.Exists(Path.Combine(guardada, "Pokemon Fulldex.exe")) && Directory.Exists(Path.Combine(guardada, "saves"))) return Path.Combine(guardada, "saves");
                if (DateTime.Now < _semFulldexAte) return null;
                var achada = AcharPrograma("Pokemon Fulldex.exe", "pokemon-ds-wide");
                if (achada == null) _semFulldexAte = DateTime.Now.AddMinutes(10);
                if (achada == null || !Directory.Exists(Path.Combine(achada, "saves"))) return null;
                ConfigService.Atual.SavesR4Fulldex = achada; ConfigService.Salvar(true);
                return Path.Combine(achada, "saves");
            }
        }

        /// <summary>Pastas onde o melonDS separado guarda os saves: a escolhida nas opções dele (SaveFilePath) ou ao lado das ROMs (as pastas de ROM que ele lembra).</summary>
        public static List<string> PastasMelonDs()
        {
            var r = new List<string>();
            var teste = Environment.GetEnvironmentVariable("GMH_SAVESR4_MELONDS_TESTE");
            var tomls = new List<string>();
            if (!string.IsNullOrEmpty(teste)) tomls.Add(Path.Combine(teste, "melonDS.toml"));
            else
            {
                tomls.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "melonDS", "melonDS.toml"));
                var exe = !string.IsNullOrEmpty(ConfigService.Atual.SavesR4MelonDs) && File.Exists(Path.Combine(ConfigService.Atual.SavesR4MelonDs, "melonDS.exe")) ? ConfigService.Atual.SavesR4MelonDs : DateTime.Now < _semMelonAte ? null : AcharPrograma("melonDS.exe", "melonds");
                if (exe == null) _semMelonAte = DateTime.Now.AddMinutes(10);
                if (exe != null)
                {
                    if (ConfigService.Atual.SavesR4MelonDs != exe) { ConfigService.Atual.SavesR4MelonDs = exe; ConfigService.Salvar(true); }
                    tomls.Add(Path.Combine(exe, "portable", "melonDS.toml"));
                    tomls.Add(Path.Combine(exe, "melonDS.toml"));
                }
            }
            foreach (var t in tomls.Where(File.Exists))
            {
                try
                {
                    foreach (var linha in File.ReadAllLines(t))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(linha, @"^\s*(SaveFilePath|LastROMFolder)\s*=\s*""(.*)""\s*$");
                        if (m.Success && m.Groups[2].Value.Length > 0) r.Add(m.Groups[2].Value.Replace("\\\\", "\\").Replace('/', '\\'));
                        var rec = System.Text.RegularExpressions.Regex.Match(linha, @"""([A-Za-z]:[\\/][^""]+\.nds)""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (rec.Success) r.Add(Path.GetDirectoryName(rec.Groups[1].Value.Replace("\\\\", "\\").Replace('/', '\\')));
                    }
                }
                catch { }
            }
            return r.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).Take(6).ToList();
        }

        /// <summary>Procura um programa portátil em lugares comuns (até 3 pastas de fundo). Devolve a pasta dele.</summary>
        private static string AcharPrograma(string exe, string dica)
        {
            var raizes = new List<string>();
            foreach (var d in DriveInfo.GetDrives())
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) { raizes.Add(Path.Combine(d.RootDirectory.FullName, "ports")); raizes.Add(Path.Combine(d.RootDirectory.FullName, "Games")); raizes.Add(Path.Combine(d.RootDirectory.FullName, "Emuladores")); } } catch { }
            var casa = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            raizes.AddRange(new[] { Path.Combine(casa, "Downloads"), Path.Combine(casa, "Documents"), Path.Combine(casa, "Desktop"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) });
            foreach (var raiz in raizes.Where(Directory.Exists))
            {
                var achado = Procurar(raiz, exe, dica, 0);
                if (achado != null) return achado;
            }
            return null;
        }

        private static string Procurar(string pasta, string exe, string dica, int nivel)
        {
            try
            {
                if (File.Exists(Path.Combine(pasta, exe))) return pasta;
                if (nivel >= 3) return null;
                // em Program Files e afins só entra nas pastas com o nome do programa (são muitas)
                var subs = Directory.GetDirectories(pasta);
                if (subs.Length > 60) subs = subs.Where(s => Path.GetFileName(s).Contains(dica, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(s).Contains(Path.GetFileNameWithoutExtension(exe).Split(' ')[0], StringComparison.OrdinalIgnoreCase)).ToArray();
                foreach (var s in subs)
                {
                    var n = Path.GetFileName(s);
                    if (n.StartsWith('.') || n.StartsWith('$') || n.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) continue;
                    var r = Procurar(s, exe, dica, nivel + 1);
                    if (r != null) return r;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Nome que o Fulldex dá ao save de cada jogo oficial (os hacks e traduções ficam com "hack-&lt;nome da ROM&gt;", e esses aparecem pelos arquivos que já existem).</summary>
        private static string NomeFulldex(string nome)
        {
            var n = " " + string.Join(" ", Palavras(nome + " x")) + " ";
            (string chave, string arquivo)[] jogos =
            {
                (" black 2 ", "black2"), (" white 2 ", "white2"), (" black2 ", "black2"), (" white2 ", "white2"), (" heartgold ", "heartgold"), (" soulsilver ", "soulsilver"),
                (" platinum ", "platinum"), (" diamond ", "diamond"), (" pearl ", "pearl"), (" black ", "black"), (" white ", "white"), (" emerald ", "emerald"),
                (" firered ", "firered"), (" fire red ", "firered"), (" leafgreen ", "leafgreen"), (" leaf green ", "leafgreen"), (" ruby ", "ruby"), (" sapphire ", "sapphire"),
            };
            foreach (var (chave, arquivo) in jogos) if (n.Contains(chave)) return arquivo + ".sav";
            return null;
        }

        /// <summary>Saves do PC que podem ser deste jogo (mais parecidos primeiro): Pokémon Fulldex, melonDS separado e RetroArch; e os arquivos novos que dá para criar.</summary>
        public static List<Sugestao> Sugestoes(Save s)
        {
            var r = new List<Sugestao>();
            var palavras = Palavras(s.Nome);
            var achados = new List<(int nota, Sugestao sug)>();
            void Olhar(string dir, string rotulo, Func<string, bool> serve)
            {
                if (dir == null || !Directory.Exists(dir)) return;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir))
                    {
                        if (!serve(Path.GetExtension(f).ToLowerInvariant())) continue;
                        var nota = Palavras(Path.GetFileNameWithoutExtension(f)).Count(palavras.Contains);
                        var fulldex = NomeFulldex(s.Nome);
                        if (fulldex != null && Path.GetFileName(f).Equals(fulldex, StringComparison.OrdinalIgnoreCase)) nota += 2;
                        if (nota > 0) achados.Add((nota, new Sugestao { Caminho = f, Rotulo = $"{rotulo}\\{Path.GetFileName(f)}" }));
                    }
                }
                catch { }
            }
            var fd = PastaFulldex;
            Olhar(fd, "Fulldex", e => e == ".sav");
            foreach (var m in PastasMelonDs()) if (!s.Gba) Olhar(m, "melonDS (" + Path.GetFileName(m.TrimEnd('\\')) + ")", e => e == ".sav");
            var ra = PastaRetroArch;
            if (ra != null) foreach (var pasta in s.Gba ? PastasGba : PastasDs) Olhar(Path.Combine(ra, pasta), "RetroArch\\" + pasta, e => e is ".sav" or ".srm" or ".dsv");
            r.AddRange(achados.OrderByDescending(a => a.nota).ThenBy(a => a.sug.Rotulo, StringComparer.CurrentCultureIgnoreCase).Take(10).Select(a => a.sug));

            // arquivos novos
            void Novo(string caminho, string rotulo) { if (!File.Exists(caminho) && !r.Any(x => x.Caminho.Equals(caminho, StringComparison.OrdinalIgnoreCase))) r.Add(new Sugestao { Caminho = caminho, Rotulo = "Novo: " + rotulo, Novo = true }); }
            if (fd != null && NomeFulldex(s.Nome) is { } nf) Novo(Path.Combine(fd, nf), "Fulldex\\" + nf);
            if (ra != null) Novo(Path.Combine(ra, s.Gba ? "mGBA" : "melonDS", s.Nome + (s.Gba ? ".srm" : ".sav")), $"RetroArch\\{(s.Gba ? "mGBA" : "melonDS")}\\{s.Nome}{(s.Gba ? ".srm" : ".sav")}");
            return r;
        }

        private static HashSet<string> Palavras(string nome) =>
            System.Text.RegularExpressions.Regex.Split(nome.ToLowerInvariant(), @"[^\p{L}\p{N}]+").Where(p => p.Length > 0 && p is not ("version" or "the" or "usa" or "eur" or "rev" or "pokemon" or "pokémon" or "hack" or "x" or "sav")).ToHashSet();

        /// <summary>O save puro: sem o rodapé do DeSmuME (.dsv) e sem os 16 bytes de relógio que o mGBA põe no fim de saves de GBA (o Fulldex usa o mGBA).</summary>
        private static byte[] Puro(string arquivo, out byte[] rodape)
        {
            var b = File.ReadAllBytes(arquivo);
            rodape = null;
            if (!Path.GetExtension(arquivo).Equals(".dsv", StringComparison.OrdinalIgnoreCase))
            {
                if (b.Length > 1024 && b.Length % 1024 == 16) { rodape = b[^16..]; return b[..^16]; }
                return b;
            }
            if (b.Length <= RodapeDsv || Encoding.ASCII.GetString(b, b.Length - 16, 16) != "|-DESMUME SAVE-|" || Encoding.ASCII.GetString(b, b.Length - RodapeDsv, 8) != "|<--Snip")
                throw new IOException("o arquivo .dsv não tem o rodapé do DeSmuME");
            rodape = b[^RodapeDsv..];
            return b[..^RodapeDsv];
        }

        /// <summary>Onde acaba o conteúdo: o fim feito só de 00 (ou só de FF) é preenchimento. 0 = em branco.</summary>
        private static int FimUtil(byte[] b)
        {
            if (b.Length == 0) return 0;
            var f = b[^1];
            if (f != 0x00 && f != 0xFF) return b.Length;
            int i = b.Length;
            while (i > 0 && b[i - 1] == f) i--;
            return i;
        }

        private static string Miolo(byte[] b) => Convert.ToHexString(SHA256.HashData(b.AsSpan(0, FimUtil(b))));

        /// <summary>Mesmo save? O começo igual e o resto do maior só preenchimento (00 ou FF).</summary>
        private static bool Equivalentes(byte[] a, byte[] b)
        {
            var n = Math.Min(a.Length, b.Length);
            if (!a.AsSpan(0, n).SequenceEqual(b.AsSpan(0, n))) return false;
            var maior = a.Length > b.Length ? a : b;
            if (maior.Length == n) return true;
            var f = maior[n];
            if (f != 0x00 && f != 0xFF) return false;
            for (int i = n; i < maior.Length; i++) if (maior[i] != f) return false;
            return true;
        }

        /// <summary>Muda o tamanho do save: corta só preenchimento, completa com o byte de preenchimento do destino.</summary>
        private static byte[] Ajustar(byte[] dados, int tamanho, byte preencher)
        {
            if (dados.Length == tamanho) return dados;
            if (dados.Length > tamanho)
            {
                if (FimUtil(dados) > tamanho) throw new IOException($"o save tem mais conteúdo ({FimUtil(dados)} bytes) do que cabe no outro arquivo ({tamanho} bytes): não parece ser o mesmo jogo");
                var f = dados[tamanho];
                for (int i = tamanho; i < dados.Length; i++) if (dados[i] != f) throw new IOException("o fim do save não é só preenchimento");
                return dados[..tamanho];
            }
            var r = new byte[tamanho];
            dados.CopyTo(r, 0);
            for (int i = dados.Length; i < tamanho; i++) r[i] = preencher;
            return r;
        }

        public sealed class Situacao
        {
            public Save Save; public SavesR4Ligacao Lig;
            /// <summary>igual | parapc | paracartao | conflito | erro</summary>
            public string Estado = "", Texto = "";
        }

        /// <summary>Compara o save do cartão com o do PC ligado a ele (só lê). Quando estão iguais, guarda isso como o novo ponto de partida.</summary>
        public static Situacao Comparar(Save s, SavesR4Ligacao l)
        {
            var r = new Situacao { Save = s, Lig = l };
            try
            {
                var cartao = File.ReadAllBytes(s.Caminho);
                if (!File.Exists(l.Destino))
                {
                    if (FimUtil(cartao) == 0) { r.Estado = "igual"; r.Texto = "Os dois sem save ainda."; }
                    else { r.Estado = "parapc"; r.Texto = "Ainda não está no PC."; }
                    return r;
                }
                var pc = Puro(l.Destino, out _);
                if (Equivalentes(cartao, pc))
                {
                    var b = Miolo(cartao) + "|" + Miolo(pc);
                    if (l.Base != b) { l.Base = b; ConfigService.Salvar(true); }
                    r.Estado = "igual"; r.Texto = "Igual no cartão e no PC.";
                    return r;
                }
                bool cartaoBranco = FimUtil(cartao) == 0, pcBranco = FimUtil(pc) == 0;
                var partes = (l.Base ?? "").Split('|');
                bool mudouCartao = partes.Length != 2 || partes[0] != Miolo(cartao), mudouPc = partes.Length != 2 || partes[1] != Miolo(pc);
                if (cartaoBranco && !pcBranco) { r.Estado = "paracartao"; r.Texto = "No cartão está em branco; o PC tem save."; }
                else if (pcBranco && !cartaoBranco) { r.Estado = "parapc"; r.Texto = "No PC está em branco; o cartão tem save."; }
                else if (mudouCartao && !mudouPc) { r.Estado = "parapc"; r.Texto = "Você jogou no 3DS: o cartão está mais novo."; }
                else if (mudouPc && !mudouCartao) { r.Estado = "paracartao"; r.Texto = "Você jogou no PC: o PC está mais novo."; }
                else { r.Estado = "conflito"; r.Texto = partes.Length == 2 ? "Mudou nos dois lugares. Escolha qual vale." : "Os dois são diferentes. Escolha qual vale."; }
            }
            catch (Exception ex) { r.Estado = "erro"; r.Texto = "Não consegui comparar: " + ex.Message; }
            return r;
        }

        /// <summary>Cartão -> PC. O arquivo do PC fica no formato dele (tamanho e rodapé do DeSmuME); o antigo vai antes para saves-r4\backup-pc.</summary>
        public static (bool ok, string texto) LevarAoPc(Save s, SavesR4Ligacao l)
        {
            lock (Trava)
            {
                if (EmuladorAberto()) return (false, "Feche o RetroArch (e outros emuladores de DS e GBA) antes: ele pode gravar por cima.");
                var cartao = File.ReadAllBytes(s.Caminho);
                if (FimUtil(cartao) == 0) return (false, "O save do cartão está em branco: não levo ao PC.");
                byte[] novo;
                string backup = null;
                var ra = PastaRetroArch;
                var travou = ra != null && l.Destino.StartsWith(ra, StringComparison.OrdinalIgnoreCase) && RetroArchNuvemService.Trava.Wait(TimeSpan.FromSeconds(30));
                try
                {
                    if (File.Exists(l.Destino))
                    {
                        var pc = Puro(l.Destino, out var rodape);
                        if (Equivalentes(cartao, pc)) return (true, "O PC já tem esse save.");
                        novo = Ajustar(cartao, pc.Length, pc.Length > 0 ? pc[^1] : (byte)0xFF);
                        if (rodape != null) novo = novo.Concat(rodape).ToArray();
                        var pasta = PastaComData(PastaBackupsPc, out _);
                        Directory.CreateDirectory(pasta);
                        backup = Path.Combine(pasta, Path.GetFileName(l.Destino));
                        File.Copy(l.Destino, backup, false);
                        if (Sha(backup) != Sha(l.Destino)) return (false, "Não consegui guardar o save que estava no PC. Nada foi trocado.");
                        File.WriteAllText(Path.Combine(pasta, "de-onde.txt"), l.Destino);
                    }
                    else
                    {
                        if (Path.GetExtension(l.Destino).Equals(".dsv", StringComparison.OrdinalIgnoreCase)) return (false, "Para um save .dsv (DeSmuME), abra o jogo uma vez no emulador antes, para o arquivo existir.");
                        if (s.Gba && l.Destino.StartsWith(PastaFulldex ?? "?", StringComparison.OrdinalIgnoreCase)) return (false, "Para um jogo de GBA no Fulldex, abra o jogo uma vez nele antes, para o arquivo existir com o formato dele.");
                        novo = cartao;
                        Directory.CreateDirectory(Path.GetDirectoryName(l.Destino));
                    }
                    var temp = l.Destino + ".gmh.tmp";
                    var shaNovo = Convert.ToHexString(SHA256.HashData(novo));
                    try
                    {
                        File.WriteAllBytes(temp, novo);
                        if (Sha(temp) != shaNovo) throw new IOException("o arquivo gravado no PC saiu diferente");
                        File.Copy(temp, l.Destino, true);
                        if (Sha(l.Destino) != shaNovo) throw new IOException("o save no PC saiu diferente");
                        File.Delete(temp);
                    }
                    catch
                    {
                        try { if (backup != null) File.Copy(backup, l.Destino, true); else File.Delete(l.Destino); } catch { }
                        try { File.Delete(temp); } catch { }
                        throw;
                    }
                    l.Base = Miolo(cartao) + "|" + Miolo(Puro(l.Destino, out _)); ConfigService.Salvar(true);
                    Log.Info($"Saves R4: {s.Rel} levado ao PC em {l.Destino}; antigo em {backup ?? "(não havia)"}");
                    return (true, "Save levado ao PC e conferido." + (backup != null ? " O que estava lá ficou guardado." : ""));
                }
                catch (Exception ex) { Log.Error("Levar save do R4 ao PC", ex); return (false, "Não consegui levar ao PC: " + ex.Message); }
                finally { if (travou) RetroArchNuvemService.Trava.Release(); }
            }
        }

        /// <summary>PC -> cartão. O save fica no tamanho do arquivo do cartão (o R4 usa 512 KB); o que estava no cartão vai antes para saves-r4\backup.</summary>
        public static (bool ok, string texto) MandarAoCartao(Cartao c, Save s, SavesR4Ligacao l)
        {
            lock (Trava)
            {
                if (EmuladorAberto()) return (false, "Feche o RetroArch (e outros emuladores de DS e GBA) antes: o save pode ainda não ter sido gravado.");
                try
                {
                    if (!File.Exists(l.Destino)) return (false, "O save do PC não existe mais.");
                    var pc = Puro(l.Destino, out _);
                    if (FimUtil(pc) == 0) return (false, "O save do PC está em branco: não mando ao cartão.");
                    var atual = File.Exists(s.Caminho) ? File.ReadAllBytes(s.Caminho) : Array.Empty<byte>();
                    if (Equivalentes(atual, pc)) return (true, "O cartão já tem esse save.");
                    var novo = atual.Length > 0 ? Ajustar(pc, atual.Length, atual[^1] is 0x00 or 0xFF ? atual[^1] : (byte)0xFF) : pc;
                    var r = GravarNoCartao(c, s.Rel, novo, "PC: " + l.Destino);
                    if (r.ok) { l.Base = Miolo(novo) + "|" + Miolo(pc); ConfigService.Salvar(true); }
                    return r;
                }
                catch (Exception ex) { Log.Error("Mandar save do PC ao R4", ex); return (false, "Não consegui mandar ao cartão: " + ex.Message); }
            }
        }
    }
}
