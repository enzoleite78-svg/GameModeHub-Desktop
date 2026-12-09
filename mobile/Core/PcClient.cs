// ======================================================================================================
//  ARQUIVO: (app Android) Core/PcClient.cs
//  Cliente HTTP do PC: monta as chamadas ao ControlServer com o token, trata estados da conexao (SemPc, Conectando, Online, Reconectando, Offline, NaoAutorizado) e reconecta sozinho.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace GameModeHubMobile.Core;

public enum Conexao { SemPc, Conectando, Online, Reconectando, Offline, NaoAutorizado }

public class Resposta
{
    public bool Ok;
    public int Status;
    public JsonElement Json;
    public string Erro = "";
    /// <summary>
    /// CORREÇÃO 5.1: verdadeiro/falso viravam "True"/"False" (maiúsculo) e as comparações com "true" falhavam —
    /// por isso o "Tocando agora", o ícone de mudo e a notificação nunca atualizavam.
    /// </summary>
    public string Texto(string campo, string padrao = "")
    {
        if (Json.ValueKind != JsonValueKind.Object || !Json.TryGetProperty(campo, out var v)) return padrao;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString() ?? padrao,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => padrao,
            _ => v.GetRawText()
        };
    }
}

/// <summary>
/// Fala com o GameModeHub do PC.
/// • HTTP com token (Authorization: Bearer) para comandos; ações perigosas usam POST.
/// • WebSocket persistente para mouse/teclado: movimentos são somados e enviados a ~60 Hz (sem uma requisição por movimento).
/// • "Batimento" a cada 3 s: mostra online / reconectando / offline e sincroniza volume, modo, mídia.
/// </summary>
public sealed class PcClient : IDisposable
{
    public PcInfo Info { get; }
    private readonly HttpClient _http;
    private CancellationTokenSource _cts;
    private ClientWebSocket _ws;
    private readonly object _lockMov = new();
    private float _dx, _dy;
    private readonly Queue<string> _fila = new();
    private int _falhas;
    private bool _usandoRemoto;

    public Conexao Estado { get; private set; } = Conexao.Conectando;
    public bool TempoReal => _ws?.State == WebSocketState.Open;
    public JsonElement UltimoStatus { get; private set; }
    public event Action<Conexao> EstadoMudou;
    public event Action<JsonElement> StatusRecebido;
    public event Action<JsonElement> Evento;

    public PcClient(PcInfo info)
    {
        Info = info;
        _http = NovoHttp(6);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", info.Token);
        _http.DefaultRequestHeaders.Add("X-GMH-Token", info.Token);
    }

    /// <summary>
    /// CORREÇÃO 5.1: cliente HTTP do próprio .NET em vez do do Android. O do Android reaproveitava conexões que
    /// morreram quando o PC desligou ("unexpected end of stream"), e o app podia ficar sem conectar com o PC já ligado.
    /// Agora: tempo limite para conectar e conexões renovadas sozinhas.
    /// </summary>
    public static HttpClient NovoHttp(int timeoutSeg) => new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(Math.Min(4, timeoutSeg)),
        PooledConnectionLifetime = TimeSpan.FromSeconds(30),
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(10),
        UseProxy = false
    }) { Timeout = TimeSpan.FromSeconds(timeoutSeg) };

    /// <summary>Só aceita endereços de rede local ou VPN (o app nunca manda o token para a internet).</summary>
    public static bool EnderecoPermitido(string ip)
    {
        if (!IPAddress.TryParse(ip?.Trim(), out var a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }

    private string IpAtual => _usandoRemoto && !string.IsNullOrWhiteSpace(Info.IpRemoto) ? Info.IpRemoto.Trim() : Info.Ip;
    private string Base => $"http://{IpAtual}:{Info.Porta}";

    // ================= HTTP =================
    public Task<Resposta> Get(string rota) => Enviar(HttpMethod.Get, rota, null);
    public Task<Resposta> Post(string rota, Dictionary<string, string> dados = null) => Enviar(HttpMethod.Post, rota, dados);

    private async Task<Resposta> Enviar(HttpMethod metodo, string rota, Dictionary<string, string> dados, int timeoutMs = 6000)
    {
        var r = new Resposta();
        if (!EnderecoPermitido(IpAtual)) { r.Erro = "Endereço do PC inválido (só rede local ou VPN)"; return r; }
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            using var req = new HttpRequestMessage(metodo, Base + rota);
            if (dados != null) req.Content = new FormUrlEncodedContent(dados);
            using var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false);
            r.Status = (int)resp.StatusCode;
            var txt = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            try { r.Json = JsonDocument.Parse(string.IsNullOrWhiteSpace(txt) ? "{}" : txt).RootElement.Clone(); } catch { }
            r.Ok = resp.IsSuccessStatusCode && r.Texto("ok", "true") != "false";
            if (!resp.IsSuccessStatusCode) r.Erro = r.Texto("erro", resp.ReasonPhrase ?? "erro");
            if (r.Status == 401) Mudar(Conexao.NaoAutorizado);
        }
        catch (Exception ex)
        {
            r.Erro = ex is TaskCanceledException ? "O PC não respondeu" : "Sem conexão com o PC";
            Diag.Log($"{metodo} {rota}: {ex.GetType().Name} {ex.Message}");
        }
        return r;
    }

    public async Task<byte[]> Bytes(string rota, int timeoutMs = 5000)
    {
        if (!EnderecoPermitido(IpAtual)) return null;
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            using var resp = await _http.GetAsync(Base + rota, cts.Token).ConfigureAwait(false);
            return resp.IsSuccessStatusCode ? await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false) : null;
        }
        catch { return null; }
    }

    public async Task<Resposta> EnviarArquivo(Stream dados, string nome)
    {
        var r = new Resposta();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Base + "/arquivo?nome=" + Uri.EscapeDataString(nome));
            req.Content = new StreamContent(dados);
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            using var http = NovoHttp(300);
            http.DefaultRequestHeaders.Add("X-GMH-Token", Info.Token);
            using var resp = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
            r.Status = (int)resp.StatusCode;
            var txt = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            try { r.Json = JsonDocument.Parse(txt).RootElement.Clone(); } catch { }
            r.Ok = resp.IsSuccessStatusCode;
            if (!r.Ok) r.Erro = r.Texto("erro", "falhou");
        }
        catch (Exception ex) { r.Erro = "Falha no envio: " + ex.Message; Diag.Log(r.Erro); }
        return r;
    }

    // ================= PAREAMENTO (estático: ainda não tem token) =================
    public static async Task<(PcInfo pc, string erro)> Parear(string ip, int porta, string codigo, string nomeCelular, string mac, string nomePc)
    {
        if (!EnderecoPermitido(ip)) return (null, "Use o IP do PC na rede local (ex.: 192.168.0.10)");
        try
        {
            using var http = NovoHttp(8);
            var resp = await http.PostAsync($"http://{ip}:{porta}/pair", new FormUrlEncodedContent(new Dictionary<string, string> { ["code"] = codigo.Replace(" ", ""), ["nome"] = nomeCelular }));
            var txt = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(txt);
            var r = doc.RootElement;
            if (!resp.IsSuccessStatusCode)
                return (null, r.TryGetProperty("erro", out var e) ? "O PC recusou: " + e.GetString() : "O PC recusou o pareamento");
            var pc = new PcInfo
            {
                Ip = ip, Porta = porta, Token = r.GetProperty("token").GetString(),
                Nome = r.TryGetProperty("pc", out var n) ? n.GetString() : (nomePc ?? "PC"),
                Mac = !string.IsNullOrEmpty(mac) ? mac : (r.TryGetProperty("mac", out var m) ? m.GetString() : "")
            };
            return (pc, null);
        }
        catch (Exception ex)
        {
            Diag.Log("Parear: " + ex.Message);
            return (null, "Não achei o GameModeHub nesse endereço. Confira se o PC está ligado, na mesma Wi-Fi, e se o firewall foi liberado (tela Celular do PC).");
        }
    }

    public static async Task<bool> Ping(string ip, int porta, int timeoutMs = 2000)
    {
        if (!EnderecoPermitido(ip)) return false;
        try
        {
            using var http = NovoHttp(Math.Max(1, timeoutMs / 1000));
            var r = await http.GetAsync($"http://{ip}:{porta}/ping");
            return r.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    // ================= CICLO DE VIDA =================
    public void Iniciar()
    {
        Parar();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        Mudar(Conexao.Conectando);
        _ = Task.Run(() => Batimento(ct));
        _ = Task.Run(() => LaçoEnvio(ct));
    }

    public void Parar()
    {
        try { _cts?.Cancel(); } catch { }
        try { _ws?.Abort(); _ws?.Dispose(); } catch { }
        _ws = null;
    }

    private void Mudar(Conexao e)
    {
        if (Estado == e) return;
        Estado = e;
        EstadoMudou?.Invoke(e);
    }

    /// <summary>Atualizar o IP do PC (descoberta automática achou o PC num IP novo).</summary>
    public void TrocarIp(string ip)
    {
        if (ip == Info.Ip) return;
        Diag.Log($"PC mudou de IP: {Info.Ip} → {ip}");
        Info.Ip = ip; Prefs.Salvar();
        try { _ws?.Abort(); } catch { }
    }

    private async Task Batimento(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
          // CORREÇÃO 5.1: um erro ao atualizar a tela não pode mais parar o "batimento" (o app ficava sem reconectar)
          try
          {
            var r = await Enviar(HttpMethod.Get, "/status", null, 3500);
            if (ct.IsCancellationRequested) break;
            if (r.Ok)
            {
                _falhas = 0;
                UltimoStatus = r.Json;
                Mudar(Conexao.Online);
                StatusRecebido?.Invoke(r.Json);
                if (!TempoReal) _ = ConectarWs(ct);
            }
            else if (r.Status == 401) Mudar(Conexao.NaoAutorizado);
            else
            {
                _falhas++;
                // fora de casa: tenta o IP da VPN
                if (_falhas == 2 && !string.IsNullOrWhiteSpace(Info.IpRemoto)) { _usandoRemoto = !_usandoRemoto; Diag.Log(_usandoRemoto ? "Tentando IP da VPN" : "Voltando ao IP local"); }
                Mudar(_falhas >= 3 ? Conexao.Offline : Conexao.Reconectando);
            }
          }
          catch (Exception ex) { Diag.Log("Batimento: " + ex.Message); }
            try { await Task.Delay(Estado == Conexao.Online ? 3000 : 2000, ct); } catch { break; }
        }
    }

    // ================= TEMPO REAL (WebSocket) =================
    private int _conectandoWs;
    private async Task ConectarWs(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _conectandoWs, 1) == 1) return;
        try
        {
            try { _ws?.Dispose(); } catch { }
            var ws = new ClientWebSocket();
            ws.Options.SetRequestHeader("X-GMH-Token", Info.Token);
            ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
            using var to = CancellationTokenSource.CreateLinkedTokenSource(ct); to.CancelAfter(4000);
            await ws.ConnectAsync(new Uri($"ws://{IpAtual}:{Info.Porta}/ws"), to.Token).ConfigureAwait(false);
            _ws = ws;
            Diag.Log("Tempo real conectado");
            _ = Task.Run(() => Receber(ws, ct));
        }
        catch (Exception ex) { Diag.Log("Tempo real indisponível: " + ex.Message); }
        finally { Interlocked.Exchange(ref _conectandoWs, 0); }
    }

    private async Task Receber(ClientWebSocket ws, CancellationToken ct)
    {
        var buf = new byte[16384];
        var sb = new StringBuilder();
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buf, ct).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close) break;
                sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                if (!r.EndOfMessage) continue;
                var msg = sb.ToString(); sb.Clear();
                if (msg.StartsWith("evt "))
                {
                    try { Evento?.Invoke(JsonDocument.Parse(msg.Substring(4)).RootElement.Clone()); } catch { }
                }
            }
        }
        catch { }
    }

    /// <summary>Junta o movimento do dedo; o laço de envio manda a soma ~60 vezes por segundo.</summary>
    public void Mover(float dx, float dy)
    {
        lock (_lockMov) { _dx += dx; _dy += dy; }
    }

    /// <summary>Comando do protocolo de tempo real (c left, s -1, k enter ctrl…).</summary>
    public void Comando(string cmd)
    {
        lock (_lockMov) _fila.Enqueue(cmd);
    }

    private async Task LaçoEnvio(CancellationToken ct)
    {
        var sb = new StringBuilder();
        DateTime ultimoHttpMov = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(16, ct).ConfigureAwait(false); } catch { break; }
            int mx, my; List<string> cmds = null;
            lock (_lockMov)
            {
                mx = (int)_dx; my = (int)_dy;
                _dx -= mx; _dy -= my;          // guarda a fração para não perder precisão
                if (_fila.Count > 0) { cmds = _fila.ToList(); _fila.Clear(); }
            }
            if (mx == 0 && my == 0 && cmds == null) continue;

            var ws = _ws;
            if (ws != null && ws.State == WebSocketState.Open)
            {
                sb.Clear();
                if (mx != 0 || my != 0) sb.Append("m ").Append(mx).Append(' ').Append(my).Append('\n');
                if (cmds != null) foreach (var c in cmds) sb.Append(c).Append('\n');
                try { await ws.SendAsync(Encoding.UTF8.GetBytes(sb.ToString()), WebSocketMessageType.Text, true, ct).ConfigureAwait(false); }
                catch (Exception ex) { Diag.Log("Envio tempo real: " + ex.Message); }
                continue;
            }

            // sem tempo real: cai para HTTP (movimento a no máx. 20 por segundo)
            if (mx != 0 || my != 0)
            {
                if ((DateTime.UtcNow - ultimoHttpMov).TotalMilliseconds >= 50) { ultimoHttpMov = DateTime.UtcNow; _ = Get($"/mouse/move?dx={mx}&dy={my}"); }
                else lock (_lockMov) { _dx += mx; _dy += my; }
            }
            if (cmds != null) foreach (var c in cmds) { var rota = ParaHttp(c); if (rota != null) _ = Get(rota); }
        }
    }

    private static string ParaHttp(string c)
    {
        var p = c.Split(' ', 3);
        string A(int i) => i < p.Length ? Uri.EscapeDataString(p[i]) : "";
        return p[0] switch
        {
            "c" => $"/mouse/click?btn={A(1)}",
            "cc" => $"/mouse/click?btn={A(1)}&duplo=1",
            "s" => $"/mouse/scroll?d={A(1)}",
            "h" => $"/mouse/hscroll?d={A(1)}",
            "z" => $"/mouse/zoom?d={A(1)}",
            "a" => $"/mouse/abs?x={A(1)}&y={A(2)}",
            "k" => $"/teclado?tecla={A(1)}&mods={A(2)}",
            "t" => "/teclado?texto=" + Uri.EscapeDataString(c.Length > 2 ? c.Substring(2) : ""),
            _ => null
        };
    }

    public void Dispose() { Parar(); _http.Dispose(); }
}
