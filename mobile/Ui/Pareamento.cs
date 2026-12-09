// ======================================================================================================
//  ARQUIVO: (app Android) Ui/Pareamento.cs
//  Dialogo de pareamento: pede o codigo de 6 digitos do PC (POST /pair) e guarda o token.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.Gms.Tasks;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using Google.Android.Material.Dialog;
using Google.Android.Material.TextField;
using GameModeHubMobile.Core;
using Xamarin.Google.MLKit.Vision.Barcode.Common;
using Xamarin.Google.MLKit.Vision.CodeScanner;

namespace GameModeHubMobile.Ui;

/// <summary>
/// Adicionar um PC: ler o QR da tela "Celular" do GameModeHub, escolher um PC achado na rede, ou digitar IP + código.
/// O leitor de QR é o do Google (não pede permissão de câmera). Substitui o Google Vision, que foi descontinuado.
/// </summary>
public static class Pareamento
{
    public static void Abrir(MainActivity a)
    {
        var corpo = U.V(a, 20);
        corpo.AddView(U.Sub(a, "No PC, abra o GameModeHub → Celular. Celular e PC precisam estar na mesma Wi-Fi."));

        var qr = U.Botao(a, "Ler o QR do PC", U.Estilo.Cheio, Resource.Drawable.ic_pc);
        qr.LayoutParameters = U.LP(top: U.Dp(a, 16));
        corpo.AddView(qr);

        corpo.AddView(U.Rotulo(a, "PCs encontrados na rede"));
        var lista = U.V(a);
        var procurando = U.Sub(a, "Procurando…");
        lista.AddView(procurando);
        corpo.AddView(lista);

        var manual = U.Botao(a, "Digitar IP e código", U.Estilo.Texto);
        manual.LayoutParameters = U.LP(top: U.Dp(a, 8));
        corpo.AddView(manual);

        var dlg = new MaterialAlertDialogBuilder(a).SetTitle("Adicionar PC").SetView(corpo).SetNegativeButton("Fechar", (s, e) => { }).Create();
        var cts = new System.Threading.CancellationTokenSource();
        var vistos = new HashSet<string>();
        dlg.DismissEvent += (s, e) => cts.Cancel();

        qr.Click += (s, e) => { dlg.Dismiss(); LerQr(a); };
        manual.Click += (s, e) => { dlg.Dismiss(); Digitar(a, "", 5050, "", ""); };

        _ = System.Threading.Tasks.Task.Run(() => Descoberta.Ouvir(a, pc =>
        {
            if (!vistos.Add(pc.Ip + ":" + pc.Porta)) return;
            a.UI(() =>
            {
                if (procurando.Parent != null) lista.RemoveView(procurando);
                var b = U.Botao(a, $"{pc.Nome}   ·   {pc.Ip}", U.Estilo.Tonal, Resource.Drawable.ic_pc);
                b.LayoutParameters = U.LP(bottom: U.Dp(a, 6));
                b.Click += (s2, e2) => { dlg.Dismiss(); PedirCodigo(a, pc.Ip, pc.Porta, pc.Mac, pc.Nome); };
                lista.AddView(b);
            });
        }, cts.Token));
        new Handler(Looper.MainLooper).PostDelayed(() =>
        {
            if (procurando.Parent != null) procurando.Text = "Nenhum PC encontrado ainda. Libere o firewall no PC (tela Celular) ou use o QR / IP.";
        }, 6000);
        dlg.Show();
    }

    private static void LerQr(MainActivity a)
    {
        try
        {
            var opt = new GmsBarcodeScannerOptions.Builder().SetBarcodeFormats(Barcode.FormatQrCode).Build();
            var scanner = GmsBarcodeScanning.GetClient(a, opt);
            scanner.StartScan()
                .AddOnSuccessListener(new Ouvinte(o =>
                {
                    var bc = o as Barcode;
                    var texto = bc?.RawValue ?? "";
                    try
                    {
                        using var d = JsonDocument.Parse(texto);
                        var r = d.RootElement;
                        string S(string k) => r.TryGetProperty(k, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText()) : "";
                        var ip = S("ip"); int porta = int.TryParse(S("porta"), out var p) ? p : 5050;
                        var code = S("code");
                        if (ip.Length == 0) throw new Exception();
                        if (code.Length == 6) Concluir(a, ip, porta, code, S("mac"), S("pc"));
                        else PedirCodigo(a, ip, porta, S("mac"), S("pc"));
                    }
                    catch { a.Avisar("Esse QR não é do GameModeHub. Use o da tela Celular do PC."); }
                }))
                .AddOnFailureListener(new Ouvinte(o => a.Avisar("Leitor de QR indisponível. Use “Digitar IP e código”.")));
        }
        catch (Exception ex) { Diag.Log("QR: " + ex.Message); a.Avisar("Leitor de QR indisponível. Use “Digitar IP e código”."); }
    }

    private static void PedirCodigo(MainActivity a, string ip, int porta, string mac, string nome) => Digitar(a, ip, porta, mac, nome);

    private static void Digitar(MainActivity a, string ip, int porta, string mac, string nome)
    {
        var corpo = U.V(a, 20);
        TextInputEditText Campo(string dica, string valor, InputTypes tipo)
        {
            var til = new TextInputLayout(a) { Hint = dica };
            var et = new TextInputEditText(til.Context) { Text = valor, InputType = tipo };
            til.AddView(et);
            til.LayoutParameters = U.LP(bottom: U.Dp(a, 10));
            corpo.AddView(til);
            return et;
        }
        var eIp = Campo("IP do PC (ex.: 192.168.0.10)", ip, InputTypes.ClassText);
        var ePorta = Campo("Porta", porta.ToString(), InputTypes.ClassNumber);
        var eCod = Campo("Código de 6 números (tela Celular do PC)", "", InputTypes.ClassNumber);
        if (ip.Length > 0) { ((View)eIp.Parent.Parent).Visibility = ViewStates.Gone; ((View)ePorta.Parent.Parent).Visibility = ViewStates.Gone; }
        new MaterialAlertDialogBuilder(a).SetTitle(string.IsNullOrEmpty(nome) ? "Parear com o PC" : "Parear com " + nome).SetView(corpo)
            .SetPositiveButton("Parear", (s, e) =>
            {
                var cod = (eCod.Text ?? "").Replace(" ", "");
                if (cod.Length != 6) { a.Avisar("O código tem 6 números"); return; }
                Concluir(a, (eIp.Text ?? "").Trim(), int.TryParse(ePorta.Text, out var p) ? p : 5050, cod, mac, nome);
            })
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
        eCod.RequestFocus();
    }

    private static async void Concluir(MainActivity a, string ip, int porta, string codigo, string mac, string nome)
    {
        a.Avisar("Pareando…");
        var nomeCel = (Build.Manufacturer + " " + Build.Model).Trim();
        var (pc, erro) = await PcClient.Parear(ip, porta, codigo, nomeCel, mac, nome);
        if (pc == null) { a.Avisar("⚠ " + erro, 6000); return; }
        var c = Prefs.C;
        // mesmo PC (mesmo MAC ou IP): substitui em vez de duplicar
        var antigo = c.Pcs.FirstOrDefault(x => (!string.IsNullOrEmpty(pc.Mac) && x.Mac == pc.Mac) || x.Ip == pc.Ip);
        if (antigo != null) { pc.Id = antigo.Id; pc.IpRemoto = antigo.IpRemoto; c.Pcs[c.Pcs.IndexOf(antigo)] = pc; }
        else c.Pcs.Add(pc);
        c.PcAtivo = pc.Id;
        Prefs.Salvar();
        a.ConectarPcAtual();
        Servicos.Atalhos.Atualizar(a);
        a.Avisar($"Pareado com {pc.Nome} ✅");
    }

    private sealed class Ouvinte : Java.Lang.Object, IOnSuccessListener, IOnFailureListener
    {
        private readonly Action<Java.Lang.Object> _a;
        public Ouvinte(Action<Java.Lang.Object> a) { _a = a; }
        public void OnSuccess(Java.Lang.Object result) => _a(result);
        public void OnFailure(Java.Lang.Exception e) { Diag.Log("QR: " + e?.Message); _a(null); }
    }
}
