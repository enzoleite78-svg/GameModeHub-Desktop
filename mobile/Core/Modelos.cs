// ======================================================================================================
//  ARQUIVO: (app Android) Core/Modelos.cs
//  Modelos de dados: PcInfo (PC pareado), AppRapido, Passo e Cena.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.Content;

namespace GameModeHubMobile.Core;

/// <summary>Um PC pareado.</summary>
public class PcInfo
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Nome { get; set; } = "PC";
    public string Ip { get; set; } = "";
    public int Porta { get; set; } = 5050;
    public string Mac { get; set; } = "";
    public string Token { get; set; } = "";
    /// <summary>IP pela VPN (Tailscale/ZeroTier) para usar fora de casa.</summary>
    public string IpRemoto { get; set; } = "";
}

public class AppRapido
{
    public string Nome { get; set; } = "";
    public string Exe { get; set; } = "";
}

/// <summary>Um passo de uma cena (macro).</summary>
public class Passo
{
    public string Tipo { get; set; } = "";     // modo | restaurar | volume | mudo | midia | abrir | jogo | tecla | esperar | timer | tv | texto
    public string Valor { get; set; } = "";
    public string Rotulo { get; set; } = "";   // texto amigável mostrado na lista
}

public class Cena
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Nome { get; set; } = "Cena";
    public string Icone { get; set; } = "🎬";
    public List<Passo> Passos { get; set; } = new();
}

public class ConfigMobile
{
    public List<PcInfo> Pcs { get; set; } = new();
    public string PcAtivo { get; set; } = "";
    public string Tema { get; set; } = "auto";          // auto | claro | escuro
    public string Cor { get; set; } = "sistema";        // sistema | verde | azul | laranja | roxo | rosa | ciano
    public float Sensibilidade { get; set; } = 1.6f;
    public bool Aceleracao { get; set; } = true;
    public bool RolagemNatural { get; set; } = true;
    public float VelocidadeRolagem { get; set; } = 1f;
    public bool VolumeBotoes { get; set; } = false;
    public bool Vibrar { get; set; } = true;
    public bool Notificacao { get; set; } = false;
    public bool DigitarAoVivo { get; set; } = false;
    public bool EnterAoEnviar { get; set; } = true;
    public string ModoFavorito { get; set; } = "";
    public string ModoFavoritoNome { get; set; } = "";
    public List<AppRapido> Apps { get; set; } = new()
    {
        new AppRapido { Nome = "Discord", Exe = "Discord" },
        new AppRapido { Nome = "Spotify", Exe = "Spotify" },
        new AppRapido { Nome = "Navegador", Exe = "chrome" },
    };
    public List<string> Historico { get; set; } = new();
    public List<Cena> Cenas { get; set; } = new()
    {
        new Cena { Nome = "Filme", Icone = "🎬", Passos = { new Passo { Tipo = "volume", Valor = "30", Rotulo = "Volume 30%" }, new Passo { Tipo = "midia", Valor = "playpause", Rotulo = "Tocar / pausar" } } },
        new Cena { Nome = "Dormir", Icone = "🌙", Passos = { new Passo { Tipo = "midia", Valor = "playpause", Rotulo = "Pausar mídia" }, new Passo { Tipo = "volume", Valor = "10", Rotulo = "Volume 10%" }, new Passo { Tipo = "timer", Valor = "suspender:10", Rotulo = "Suspender em 10 min" } } },
    };
}

/// <summary>Configurações salvas no celular (JSON nas SharedPreferences).</summary>
public static class Prefs
{
    private static ConfigMobile _c;
    private static Context _ctx;
    private static readonly object _lock = new();
    private static readonly JsonSerializerOptions Opt = new() { PropertyNameCaseInsensitive = true };

    public static ConfigMobile C
    {
        get
        {
            lock (_lock)
            {
                if (_c != null) return _c;
                try
                {
                    var sp = _ctx?.GetSharedPreferences("gmh", FileCreationMode.Private);
                    var json = sp?.GetString("config", null);
                    _c = string.IsNullOrEmpty(json) ? new ConfigMobile() : JsonSerializer.Deserialize<ConfigMobile>(json, Opt) ?? new ConfigMobile();
                }
                catch (Exception ex) { Diag.Log("Config inválida, usando padrão: " + ex.Message); _c = new ConfigMobile(); }
                _c.Pcs ??= new(); _c.Apps ??= new(); _c.Historico ??= new(); _c.Cenas ??= new();
                return _c;
            }
        }
    }

    public static void Iniciar(Context ctx) { _ctx = ctx.ApplicationContext; }

    public static void Salvar()
    {
        lock (_lock)
        {
            try
            {
                var sp = _ctx.GetSharedPreferences("gmh", FileCreationMode.Private);
                sp.Edit().PutString("config", JsonSerializer.Serialize(C, Opt)).Apply();
            }
            catch (Exception ex) { Diag.Log("Falha ao salvar: " + ex.Message); }
        }
    }

    public static PcInfo PcAtual => C.Pcs.FirstOrDefault(p => p.Id == C.PcAtivo) ?? C.Pcs.FirstOrDefault();
}

/// <summary>Painel de diagnóstico: guarda os últimos erros/eventos (Ajustes → Diagnóstico). Substitui os "catch {}" mudos.</summary>
public static class Diag
{
    private static readonly LinkedList<string> _linhas = new();
    public static void Log(string m)
    {
        lock (_linhas)
        {
            _linhas.AddLast($"{DateTime.Now:HH:mm:ss}  {m}");
            while (_linhas.Count > 150) _linhas.RemoveFirst();
        }
        Android.Util.Log.Info("GMH", m);
    }
    public static string Tudo() { lock (_linhas) return string.Join("\n", _linhas.Reverse()); }
}
