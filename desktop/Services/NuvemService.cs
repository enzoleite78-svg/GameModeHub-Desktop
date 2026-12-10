// ======================================================================================================
//  ARQUIVO: Services/NuvemService.cs
//  ABA "JOGOS" da tela Sincronizar na nuvem (3.4.27): conversa com o motor do EmuSync pela API local (localhost:5353, ou
//  GMH_EMUSYNC_TESTE) para listar os jogos com o estado de cada um, os aparelhos, sincronizar agora e trocar nome/automatico.
//  - PUT /Game/{id} substitui o objeto inteiro: AlterarAsync le o jogo antes, muda so o pedido e confere que as pastas dos
//    outros aparelhos continuam iguais depois.
//  - "Sincronizar agora" (POST /GameSync/{id}) e recusado se este PC iria ENVIAR uma pasta vazia ou em branco por cima de um
//    save que ja esta na nuvem (regra dos saves sagrados).
//  Tela: Views/NuvemJogosView.cs. So na edicao Padrao.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class NuvemService
    {
        /// <summary>Mesmos números do EmuSync (GameSyncStatus).</summary>
        public enum Estado { Desconhecido = 0, PrecisaBaixar = 1, PrecisaEnviar = 2, EmDia = 3, SemPasta = 4 }

        public sealed record Aparelho(string Id, string Nome, int Sistema, bool EsteAqui);
        public sealed record Jogo(string Id, string Nome, bool Automatico, long BytesNuvem, DateTime? UltimaSync, string UltimoAparelho,
            Estado Estado, Dictionary<string, string> Locais);
        public sealed record Situacao(Aparelho Este, List<Aparelho> Aparelhos, List<Jogo> Jogos, int? MinutosAutomatico);

        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
        static readonly HttpClient HttpLongo = new() { Timeout = TimeSpan.FromMinutes(15) };

        public static string Api
        {
            get
            {
                var t = Environment.GetEnvironmentVariable("GMH_EMUSYNC_TESTE")?.Trim().TrimEnd('/');
                if (!string.IsNullOrEmpty(t) && System.Text.RegularExpressions.Regex.IsMatch(t, @"^http://(localhost|127\.0\.0\.1):\d{2,5}$")) return t;
                return "http://localhost:5353";
            }
        }

        /// <summary>null = o motor do EmuSync não respondeu.</summary>
        public static async Task<Situacao> LerAsync()
        {
            try
            {
                using var local = JsonDocument.Parse(await Http.GetStringAsync(Api + "/SyncSource/Local"));
                var este = Texto(local.RootElement, "id");
                if (string.IsNullOrWhiteSpace(este)) return null;
                int? minutos = local.RootElement.TryGetProperty("autoSyncFrequencyMins", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetInt32() : null;

                var aparelhos = new List<Aparelho>();
                try
                {
                    using var lista = JsonDocument.Parse(await Http.GetStringAsync(Api + "/SyncSource"));
                    foreach (var s in lista.RootElement.EnumerateArray())
                    {
                        var id = Texto(s, "id"); if (id == null) continue;
                        int sistema = s.TryGetProperty("platformId", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
                        aparelhos.Add(new Aparelho(id, Texto(s, "name") ?? "(sem nome)", sistema, id == este));
                    }
                }
                catch (Exception ex) { Log.Warn("Nuvem: lista de aparelhos (" + ex.Message + ")"); }
                if (!aparelhos.Any(a => a.EsteAqui))
                    aparelhos.Add(new Aparelho(este, Texto(local.RootElement, "name") ?? "este PC", 1, true));

                using var doc = JsonDocument.Parse(await Http.GetStringAsync(Api + "/Game"));
                var jogos = new List<Jogo>();
                foreach (var g in doc.RootElement.EnumerateArray())
                {
                    var gid = Texto(g, "id"); if (gid == null) continue;
                    DateTime? ultima = DateTime.TryParse(Texto(g, "lastSyncTimeUtc"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d.ToLocalTime() : null;
                    int est = g.TryGetProperty("syncStatusId", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt32() : 0;
                    jogos.Add(new Jogo(gid, Texto(g, "name") ?? "(sem nome)",
                        g.TryGetProperty("autoSync", out var a) && a.ValueKind == JsonValueKind.True,
                        g.TryGetProperty("storageBytes", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt64() : 0,
                        ultima, Texto(g, "lastSyncedFrom"),
                        Enum.IsDefined(typeof(Estado), est) ? (Estado)est : Estado.Desconhecido,
                        Locais(g)));
                }
                jogos.Sort((x, y) => string.Compare(x.Nome, y.Nome, StringComparison.CurrentCultureIgnoreCase));
                return new Situacao(aparelhos.First(a => a.EsteAqui), aparelhos, jogos, minutos);
            }
            catch (Exception ex)
            {
                Log.Warn("Nuvem: não consegui falar com o EmuSync (" + ex.Message + ")");
                return null;
            }
        }

        /// <summary>
        /// Manda o EmuSync sincronizar um jogo agora (ele decide se envia ou baixa). Antes confere a pasta deste PC:
        /// se ele fosse ENVIAR e a pasta estiver vazia ou em branco, com save na nuvem, recusa. Devolve null se deu certo.
        /// </summary>
        public static async Task<string> SincronizarAsync(Jogo j, string esteAparelho)
        {
            if (!j.Locais.TryGetValue(esteAparelho, out var pasta) || string.IsNullOrWhiteSpace(pasta))
                return "Este jogo não tem pasta neste PC. Ligue uma pasta na aba Emuladores ou na aba EmuSync.";
            try
            {
                var c = await Task.Run(() => EmuladoresService.Olhar(pasta));
                bool enviaria = await VaiEnviarAsync(j.Id);
                if (enviaria && j.BytesNuvem > 0 && (c.Erro != null || c.Vazia || c.EmBranco))
                    return "Parei para proteger o seu save: o EmuSync ia ENVIAR a pasta deste PC, mas ela "
                         + (c.Erro != null ? "não pode ser lida" : c.Vazia ? "está vazia" : "só tem arquivos em branco")
                         + ", e a nuvem tem um save desse jogo. Confira a pasta antes (aba Saúde).";

                using var resp = await HttpLongo.PostAsync(Api + "/GameSync/" + Uri.EscapeDataString(j.Id), new StringContent("", Encoding.UTF8, "application/json"));
                if (!resp.IsSuccessStatusCode) return "O EmuSync recusou: " + await Erro(resp);
                Log.Info($"Nuvem: \"{j.Nome}\" sincronizado agora");
                return null;
            }
            catch (Exception ex) { return "Não consegui falar com o EmuSync: " + ex.Message; }
        }

        /// <summary>O EmuSync acha que este PC tem um save mais novo que a nuvem (vai enviar)?</summary>
        static async Task<bool> VaiEnviarAsync(string id)
        {
            using var st = JsonDocument.Parse(await Http.GetStringAsync(Api + "/GameSync/" + Uri.EscapeDataString(id)));
            return st.RootElement.TryGetProperty("requiresUpload", out var u) && u.ValueKind == JsonValueKind.True;
        }

        /// <summary>Porcentagem do envio/download em andamento (null = nada acontecendo).</summary>
        public static async Task<(double? pct, string etapa)?> ProgressoAsync(string id)
        {
            try
            {
                using var d = JsonDocument.Parse(await Http.GetStringAsync(Api + "/GameSync/" + Uri.EscapeDataString(id) + "/SyncProgress"));
                var r = d.RootElement;
                if (!(r.TryGetProperty("inProgress", out var ip) && ip.ValueKind == JsonValueKind.True)) return null;
                double? pct = r.TryGetProperty("overallCompletionPercent", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : null;
                return (pct, Texto(r, "currentStage"));
            }
            catch { return null; }
        }

        public static Task<string> RenomearAsync(string id, string nome) => AlterarAsync(id, c => c["name"] = nome);
        public static Task<string> AutomaticoAsync(string id, bool ligado) => AlterarAsync(id, c => c["autoSync"] = ligado);

        /// <summary>Lê o jogo inteiro, muda só o que foi pedido, grava (PUT) e confere que as pastas dos aparelhos não mudaram.</summary>
        static async Task<string> AlterarAsync(string id, Action<Dictionary<string, object>> mudar)
        {
            try
            {
                var url = Api + "/Game/" + Uri.EscapeDataString(id);
                using var atual = JsonDocument.Parse(await Http.GetStringAsync(url));
                var g = atual.RootElement;
                var locais = Locais(g);
                var corpo = new Dictionary<string, object>
                {
                    ["id"] = Texto(g, "id") ?? id,
                    ["name"] = Texto(g, "name"),
                    ["autoSync"] = g.TryGetProperty("autoSync", out var a) && a.ValueKind == JsonValueKind.True,
                    ["syncSourceIdLocations"] = locais,
                    ["maximumLocalGameBackups"] = g.TryGetProperty("maximumLocalGameBackups", out var mb) && mb.ValueKind == JsonValueKind.Number ? mb.GetInt32() : null
                };
                mudar(corpo);
                using var resp = await Http.PutAsync(url, new StringContent(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json"));
                if (!resp.IsSuccessStatusCode) return "O EmuSync recusou: " + await Erro(resp);
                using var depois = JsonDocument.Parse(await Http.GetStringAsync(url));
                var novos = Locais(depois.RootElement);
                if (novos.Count != locais.Count || locais.Any(kv => !novos.TryGetValue(kv.Key, out var v) || v != kv.Value))
                {
                    Log.Warn("Nuvem: conferência falhou depois de alterar o jogo " + id);
                    return "O EmuSync gravou, mas as pastas dos aparelhos não bateram na conferência. Confira na aba EmuSync.";
                }
                Log.Info("Nuvem: jogo " + id + " alterado");
                return null;
            }
            catch (Exception ex) { return "Não consegui falar com o EmuSync: " + ex.Message; }
        }

        static Dictionary<string, string> Locais(JsonElement g)
        {
            var d = new Dictionary<string, string>();
            if (g.TryGetProperty("syncSourceIdLocations", out var l) && l.ValueKind == JsonValueKind.Object)
                foreach (var p in l.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.String) d[p.Name] = p.Value.GetString();
            return d;
        }

        static async Task<string> Erro(HttpResponseMessage resp)
        {
            var corpo = "";
            try { corpo = await resp.Content.ReadAsStringAsync(); } catch { }
            try
            {
                using var d = JsonDocument.Parse(corpo);
                if (d.RootElement.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Array)
                    corpo = string.Join(" ", e.EnumerateArray().Select(x => x.ToString()));
            }
            catch (JsonException) { }
            corpo = corpo.Trim();
            if (corpo.Length > 300) corpo = corpo.Substring(0, 300) + "…";
            return $"{(int)resp.StatusCode} {corpo}".Trim();
        }

        static string Texto(JsonElement e, string nome) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
