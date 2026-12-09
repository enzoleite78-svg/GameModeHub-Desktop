// ======================================================================================================
//  ARQUIVO: (app Android) Abas/Aba.cs
//  Classe base das abas (antes tudo ficava num MainActivity gigante): guarda a MainActivity (A), o cliente do PC (Pc) e a View raiz; AoMostrar/AoEsconder sao chamados na troca de aba.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.Content;
using Android.Views;
using Android.Widget;
using GameModeHubMobile.Core;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile.Abas;

/// <summary>Base das abas (antes tudo ficava num MainActivity de 1.700 linhas).</summary>
public abstract class Aba
{
    protected readonly MainActivity A;
    protected Context C => A;
    protected PcClient Pc => A.Pc;
    public View Raiz { get; protected set; }

    protected Aba(MainActivity a) { A = a; }

    public virtual void AoMostrar() { }
    public virtual void AoEsconder() { }
    public virtual void AoStatus(JsonElement s) { }
    public virtual void AoConexao(Conexao c) { }
    public virtual void AoTrocarPc() { }

    protected bool Online => Pc?.Estado == Conexao.Online;

    /// <summary>Página rolável com margens padrão.</summary>
    protected (ScrollView rolagem, LinearLayout corpo) Pagina()
    {
        var sv = new ScrollView(C) { FillViewport = true };
        var corpo = U.V(C);
        corpo.SetPadding(U.Dp(C, 14), U.Dp(C, 4), U.Dp(C, 14), U.Dp(C, 24));
        sv.AddView(corpo);
        return (sv, corpo);
    }

    protected static string Str(JsonElement e, string k, string p = "") =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString() ?? p, JsonValueKind.True => "true", JsonValueKind.False => "false", JsonValueKind.Null => p, _ => v.GetRawText() }
            : p;
    protected static int Int(JsonElement e, string k, int p = 0) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.TryGetInt32(out var i) ? i : p;
    protected static bool Bool(JsonElement e, string k) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
}
