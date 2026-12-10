// ======================================================================================================
//  ARQUIVO: Services/SaudeSavesService.cs
//  SAUDE DOS SAVES (3.4.25): pergunta ao EmuSync (localhost:5353) quais jogos existem e confere, NESTE PC, se a pasta de cada um
//  existe, tem arquivos e se eles nao estao "em branco" (todos os bytes 0x00 ou 0xFF, como um memory card nunca usado).
//  SO LEITURA: faz apenas pedidos GET e nunca altera arquivo, pasta nem cadastro. Tela: Views/SaudeSavesView.cs. So na edicao Padrao.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class SaudeSavesService
    {
        /// <summary>A ordem dos valores é a ordem em que aparecem na tela (problemas primeiro).</summary>
        public enum Nivel { Problema, Atencao, Ok, ForaDestePc }

        public sealed record Jogo(string Nome, Nivel Nivel, string Situacao, string Aviso, string Pasta,
            bool Automatico, long BytesNuvem, DateTime? UltimaSync);

        private static string Api => NuvemService.Api;   // 3.4.27: respeita GMH_EMUSYNC_TESTE, como as outras abas da nuvem
        private const int MaximoDeArquivos = 5000;
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

        /// <summary>Devolve null se o EmuSync não respondeu (desligado ou não instalado).</summary>
        public static async Task<List<Jogo>> VerificarAsync()
        {
            try
            {
                using var local = JsonDocument.Parse(await Http.GetStringAsync(Api + "/SyncSource/Local"));
                var esteAparelho = local.RootElement.GetProperty("id").GetString();
                var json = await Http.GetStringAsync(Api + "/Game");
                // olhar as pastas pode demorar (disco): fora da thread da interface
                return await Task.Run(() => Analisar(json, esteAparelho));
            }
            catch (Exception ex)
            {
                Log.Warn("Saúde dos saves: não consegui falar com o EmuSync (" + ex.Message + ")");
                return null;
            }
        }

        private static List<Jogo> Analisar(string json, string esteAparelho)
        {
            using var doc = JsonDocument.Parse(json);
            var lista = new List<Jogo>();
            foreach (var g in doc.RootElement.EnumerateArray())
            {
                var nome = Texto(g, "name") ?? "(sem nome)";
                var auto = g.TryGetProperty("autoSync", out var a) && a.ValueKind == JsonValueKind.True;
                long nuvem = g.TryGetProperty("storageBytes", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : 0;
                DateTime? ultima = DateTime.TryParse(Texto(g, "lastSyncTimeUtc"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d.ToLocalTime() : null;
                string pasta = null;
                if (g.TryGetProperty("syncSourceIdLocations", out var locais) && locais.ValueKind == JsonValueKind.Object && esteAparelho != null)
                    pasta = Texto(locais, esteAparelho);

                var (nivel, situacao) = Situacao(pasta, auto, nuvem);
                // pasta local ruim + nuvem com conteúdo + automático = o caso em que dá para perder save
                var aviso = nivel == Nivel.Problema && nuvem > 0 && auto
                    ? "A nuvem tem arquivos deste jogo e a sincronização automática está ligada. Confira antes de jogar, para este PC não substituir um save bom."
                    : "";
                lista.Add(new Jogo(nome, nivel, situacao, aviso, pasta, auto, nuvem, ultima));
            }
            return lista.OrderBy(j => j.Nivel).ThenBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static (Nivel, string) Situacao(string pasta, bool auto, long nuvem)
        {
            if (string.IsNullOrWhiteSpace(pasta)) return (Nivel.ForaDestePc, "Este jogo não tem pasta cadastrada neste PC.");
            try
            {
                if (!Directory.Exists(pasta) && !File.Exists(pasta)) return (Nivel.Problema, "A pasta não existe neste PC.");
                var (arquivos, temConteudo) = Olhar(pasta);
                if (arquivos == 0) return (Nivel.Problema, "A pasta está vazia.");
                if (!temConteudo) return (Nivel.Problema, arquivos == 1 ? "O único arquivo está em branco (sem nenhum dado)." : $"Os {arquivos} arquivos estão em branco (sem nenhum dado).");
                if (nuvem <= 0) return (Nivel.Atencao, "Tem save aqui, mas ainda não há nada na nuvem.");
                if (!auto) return (Nivel.Atencao, "Tem save aqui, mas a sincronização automática está desligada.");
                return (Nivel.Ok, "Tudo certo.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (Nivel.Atencao, "Não consegui ler a pasta (sem permissão ou arquivo em uso).");
            }
        }

        /// <summary>Quantos arquivos há e se pelo menos um tem dados de verdade. Para no primeiro que tiver.</summary>
        private static (int arquivos, bool temConteudo) Olhar(string caminho)
        {
            IEnumerable<string> arquivos;
            if (File.Exists(caminho)) arquivos = new[] { caminho };
            else
            {
                using (var teste = Directory.EnumerateFileSystemEntries(caminho).GetEnumerator()) teste.MoveNext(); // estoura se não houver permissão
                arquivos = Directory.EnumerateFiles(caminho, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 16, AttributesToSkip = 0
                });
            }
            int n = 0;
            foreach (var arq in arquivos.Take(MaximoDeArquivos))
            {
                n++;
                if (!EmBranco(arq)) return (n, true);
            }
            return (n, n >= MaximoDeArquivos);
        }

        /// <summary>Também usado pela aba Emuladores (EmuladoresService) antes de ligar uma pasta.</summary>
        internal static bool EmBranco(string arquivo)
        {
            // arquivo "só na nuvem" do OneDrive: abrir faria baixar; conta como tendo conteúdo
            const FileAttributes SoNaNuvem = FileAttributes.Offline | (FileAttributes)0x400000;
            if ((File.GetAttributes(arquivo) & SoNaNuvem) != 0) return false;
            using var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buf = new byte[64 * 1024];
            int primeiro = -1, lidos;
            while ((lidos = f.Read(buf, 0, buf.Length)) > 0)
            {
                if (primeiro < 0)
                {
                    primeiro = buf[0];
                    if (primeiro != 0x00 && primeiro != 0xFF) return false;
                }
                if (buf.AsSpan(0, lidos).IndexOfAnyExcept((byte)primeiro) >= 0) return false;
            }
            return true; // inclui arquivo de 0 byte
        }

        private static string Texto(JsonElement e, string nome) =>
            e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
