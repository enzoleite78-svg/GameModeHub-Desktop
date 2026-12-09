using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>
    /// 3.4.21 — ponte de saves do Nintendo 3DS. O app do 3DS (pasta GameModeHub-3DS) manda/recebe os arquivos de um backup do
    /// Checkpoint (save00.bin, system.dat…) pela rede local; aqui eles viram a pasta de save do emulador (Azahar/Citra/Lime3DS).
    /// Regras de segurança: só arquivos simples (sem subpastas), nomes validados, nada é gravado com o emulador aberto,
    /// e o save que estava lá é copiado para um backup ANTES de ser trocado.
    /// </summary>
    public static class Saves3dsService
    {
        private static readonly string[] Emuladores = { "Azahar", "Lime3DS", "Citra" };
        private static readonly string[] ProcessosEmulador = { "azahar", "azahar-qt", "lime3ds", "lime3ds-gui", "citra-qt", "citra" };
        private static readonly Regex NomeValido = new(@"^[A-Za-z0-9._\- ]{1,64}$", RegexOptions.Compiled);
        private const long MaxArquivo = 64L * 1024 * 1024;

        public static string PastaBase => Path.Combine(Paths.DataDir, "saves-3ds");
        private static string Staging(string titulo) => Path.Combine(PastaBase, "recebendo", titulo);

        /// <summary>Pasta "title\00040000" do emulador que tem saves (Azahar primeiro).</summary>
        public static string RaizTitulos(out string emulador)
        {
            // só para testes: GMH_SAVES3DS_TESTE=<pasta que faz o papel de "title\00040000"> (não toca nos saves de verdade)
            var teste = Environment.GetEnvironmentVariable("GMH_SAVES3DS_TESTE");
            if (!string.IsNullOrEmpty(teste) && Directory.Exists(teste)) { emulador = "Teste"; return teste; }
            var roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (var e in Emuladores)
            {
                var nand = Path.Combine(roam, e, "sdmc", "Nintendo 3DS");
                if (!Directory.Exists(nand)) continue;
                try
                {
                    foreach (var id0 in Directory.GetDirectories(nand))
                        foreach (var id1 in Directory.GetDirectories(id0))
                        {
                            var t = Path.Combine(id1, "title", "00040000");
                            if (Directory.Exists(t)) { emulador = e; return t; }
                        }
                }
                catch { }
            }
            emulador = null; return null;
        }

        private static string PastaDados(string raiz, string titulo) => Path.Combine(raiz, titulo, "data", "00000001");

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

        public static object Listar()
        {
            var raiz = RaizTitulos(out var emu);
            var jogos = new List<object>();
            if (raiz != null)
                foreach (var d in Directory.GetDirectories(raiz).OrderBy(x => x))
                {
                    var titulo = Path.GetFileName(d);
                    var dados = PastaDados(raiz, titulo);
                    if (!Directory.Exists(dados) || !uint.TryParse(titulo, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var baixo)) continue;
                    var arquivos = Directory.GetFiles(dados).Select(f => new FileInfo(f)).ToList();
                    jogos.Add(new
                    {
                        id = titulo, curto = (baixo >> 8).ToString("X5"),
                        subpastas = Directory.GetDirectories(dados).Length > 0,
                        arquivos = arquivos.Select(a => new { nome = a.Name, tamanho = a.Length }),
                        modificado = arquivos.Count == 0 ? "" : arquivos.Max(a => a.LastWriteTime).ToString("yyyy-MM-dd HH:mm")
                    });
                }
            return new { ok = raiz != null, emulador = emu ?? "", erro = raiz == null ? "Não achei saves do Azahar/Citra neste PC (abra o jogo uma vez no emulador)" : "", jogos };
        }

        public static (bool ok, string erro, byte[] dados) Baixar(string token, string nome)
        {
            if (!NomeValido.IsMatch(nome ?? "")) return (false, "nome de arquivo inválido", null);
            var raiz = RaizTitulos(out _);
            var titulo = AcharTitulo(raiz, token);
            if (titulo == null) return (false, "jogo não encontrado no emulador", null);
            var f = Path.Combine(PastaDados(raiz, titulo), nome);
            if (!File.Exists(f)) return (false, "arquivo não existe", null);
            return (true, "", File.ReadAllBytes(f));
        }

        /// <summary>Guarda um arquivo recebido numa área temporária; só vira save de verdade em Confirmar.</summary>
        public static (bool ok, string erro) Receber(string token, string nome, string arquivoTemp, bool limpar)
        {
            if (!NomeValido.IsMatch(nome ?? "")) return (false, "nome de arquivo inválido");
            var raiz = RaizTitulos(out _);
            var titulo = AcharTitulo(raiz, token);
            if (titulo == null) return (false, "jogo não encontrado no emulador — abra o jogo uma vez no Azahar para criar a pasta do save");
            if (new FileInfo(arquivoTemp).Length > MaxArquivo) return (false, "arquivo grande demais");
            var st = Staging(titulo);
            if (limpar && Directory.Exists(st)) Directory.Delete(st, true);
            Directory.CreateDirectory(st);
            var destino = Path.Combine(st, nome);
            if (File.Exists(destino)) File.Delete(destino);
            File.Move(arquivoTemp, destino);
            return (true, "");
        }

        public static bool EmuladorAberto() =>
            ProcessosEmulador.Any(n => { try { return Process.GetProcessesByName(n).Length > 0; } catch { return false; } });

        /// <summary>Troca o save do emulador pelo que foi recebido, depois de guardar o antigo em backup.</summary>
        public static (bool ok, string resumo) Confirmar(string token)
        {
            var raiz = RaizTitulos(out var emu);
            var titulo = AcharTitulo(raiz, token);
            if (titulo == null) return (false, "jogo não encontrado no emulador");
            var st = Staging(titulo);
            var novos = Directory.Exists(st) ? Directory.GetFiles(st) : Array.Empty<string>();
            if (novos.Length == 0) return (false, "nenhum arquivo recebido");
            if (EmuladorAberto()) return (false, "feche o " + emu + " antes de receber o save (ele sobrescreveria o arquivo)");

            var dados = PastaDados(raiz, titulo);
            var bk = Path.Combine(PastaBase, "backup", titulo + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(bk);
            var antigos = Directory.Exists(dados) ? Directory.GetFiles(dados) : Array.Empty<string>();
            foreach (var a in antigos) File.Copy(a, Path.Combine(bk, Path.GetFileName(a)), true);

            Directory.CreateDirectory(dados);
            foreach (var a in antigos) File.Delete(a);
            foreach (var n in novos) File.Copy(n, Path.Combine(dados, Path.GetFileName(n)), true);
            Directory.Delete(st, true);
            Log.Info($"Save do 3DS recebido: {titulo} ({novos.Length} arquivo(s)); backup em {bk}");
            return (true, $"{novos.Length} arquivo(s) gravados no {emu}. O save anterior ficou em backup.");
        }
    }
}
