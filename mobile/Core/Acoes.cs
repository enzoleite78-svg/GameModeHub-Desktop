// ======================================================================================================
//  ARQUIVO: (app Android) Core/Acoes.cs
//  Acoes do app que nao dependem de uma aba: LigarPc (Wake-on-LAN e espera o PC responder) e a versao sem tela (LigarPcSemTela) para widget, bloco rapido e notificacao.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.Content;
using Android.Widget;

namespace GameModeHubMobile.Core;

/// <summary>Ações usadas por vários lugares (app, bloco rápido, widget, notificação).</summary>
public static class Acoes
{
    /// <summary>Wake-on-LAN e confirma quando o PC responder ("PC ligou ✅").</summary>
    public static async void LigarPc(MainActivity a)
    {
        var pc = Prefs.PcAtual;
        if (pc == null) { a.Avisar("Adicione um PC primeiro"); return; }
        if (string.IsNullOrWhiteSpace(pc.Mac)) { a.Avisar("Falta o endereço MAC do PC. Pareie pelo QR ou preencha em Ajustes → PCs."); return; }
        if (!await Wol.Enviar(pc.Mac, pc.Ip)) { a.Avisar("Não consegui enviar o sinal (Wi-Fi ligado?)"); return; }
        a.Avisar("Sinal enviado. Esperando o PC ligar…", 8000);
        bool ok = await Wol.EsperarLigar(pc, CancellationToken.None);
        a.UI(() => a.Avisar(ok ? "PC ligou ✅" : "O PC não respondeu. Veja se o Wake-on-LAN está ativado na BIOS/placa de rede.", 6000));
        if (ok) a.ConectarPcAtual();
    }

    /// <summary>Versão para bloco rápido/widget/notificação (sem tela aberta).</summary>
    public static async Task LigarPcSemTela(Context c)
    {
        var pc = Prefs.PcAtual;
        if (pc == null || string.IsNullOrWhiteSpace(pc.Mac)) { Mostrar(c, "Abra o app e pareie o PC primeiro"); return; }
        var ok = await Wol.Enviar(pc.Mac, pc.Ip);
        Mostrar(c, ok ? "Ligando " + pc.Nome + "…" : "Não consegui enviar o sinal");
        if (ok && await Wol.EsperarLigar(pc, CancellationToken.None)) Mostrar(c, pc.Nome + " ligou ✅");
    }

    /// <summary>Comando rápido sem tela aberta (usa só HTTP).</summary>
    public static async Task<Resposta> Rapido(Context c, string rota, bool post = false, bool avisar = true)
    {
        var info = Prefs.PcAtual;
        if (info == null) { Mostrar(c, "Abra o app e pareie o PC primeiro"); return new Resposta(); }
        using var pc = new PcClient(info);
        var r = post ? await pc.Post(rota) : await pc.Get(rota);
        if (avisar && !r.Ok) Mostrar(c, "⚠ " + r.Erro);
        return r;
    }

    public static void Mostrar(Context c, string t) =>
        new Android.OS.Handler(Android.OS.Looper.MainLooper).Post(() => Toast.MakeText(c, t, ToastLength.Short)?.Show());
}
