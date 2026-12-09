// ======================================================================================================
//  ARQUIVO: (app Android) CompartilharActivity.cs
//  Recebe arquivos/textos compartilhados de outros apps do celular (menu Compartilhar) e envia ao PC (rota /arquivo e /clipboard do ControlServer).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using Android.Widget;
using AndroidX.AppCompat.App;
using Google.Android.Material.Dialog;
using GameModeHubMobile.Core;

namespace GameModeHubMobile;

/// <summary>NOVO: "Compartilhar → Enviar para o PC" em qualquer app (links, textos, fotos, vídeos, arquivos).</summary>
[Activity(Label = "@string/compartilhar", Exported = true, Theme = "@style/Tema.Gmh.Transparente", NoHistory = true, ExcludeFromRecents = true)]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "*/*")]
public class CompartilharActivity : AppCompatActivity
{
    protected override void OnCreate(Bundle savedInstanceState)
    {
        Prefs.Iniciar(this);
        Temas.AplicarCor(this);
        base.OnCreate(savedInstanceState);
        var info = Prefs.PcAtual;
        if (info == null) { Toast.MakeText(this, "Abra o GameModeHub e pareie o PC primeiro", ToastLength.Long)?.Show(); Finish(); return; }

        var texto = Intent.GetStringExtra(Intent.ExtraText);
#pragma warning disable CA1422
        var arquivo = Intent.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri;
#pragma warning restore CA1422
        if (arquivo != null) { EnviarArquivo(info, arquivo); return; }
        if (string.IsNullOrWhiteSpace(texto)) { Finish(); return; }

        bool link = Uri.TryCreate(texto.Trim(), UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https");
        var opcoes = link ? new[] { "Abrir no navegador do PC", "Copiar no PC", "Digitar no PC" } : new[] { "Copiar no PC", "Digitar no PC" };
        new MaterialAlertDialogBuilder(this).SetTitle("Enviar para " + info.Nome)
            .SetItems(opcoes, async (s, e) =>
            {
                var escolha = opcoes[e.Which];
                using var pc = new PcClient(info);
                Resposta r = escolha.StartsWith("Digitar")
                    ? await pc.Get("/teclado?texto=" + Uri.EscapeDataString(texto))
                    : await pc.Post("/clipboard", new() { ["texto"] = texto, ["abrir"] = escolha.StartsWith("Abrir") ? "1" : "0" });
                Toast.MakeText(this, r.Ok ? "Enviado para o PC ✅" : "⚠ " + r.Erro, ToastLength.Short)?.Show();
                Finish();
            })
            .SetOnCancelListener(new Cancelou(Finish))
            .Show();
    }

    private async void EnviarArquivo(PcInfo info, Android.Net.Uri uri)
    {
        string nome = "arquivo";
        try
        {
            using var c = ContentResolver.Query(uri, new[] { IOpenableColumns.DisplayName }, null, null, null);
            if (c != null && c.MoveToFirst()) nome = c.GetString(0) ?? nome;
        }
        catch { }
        Toast.MakeText(this, "Enviando " + nome + " para o PC…", ToastLength.Short)?.Show();
        try
        {
            using var st = ContentResolver.OpenInputStream(uri);
            using var pc = new PcClient(info);
            var r = await pc.EnviarArquivo(st, nome);
            Toast.MakeText(this, r.Ok ? "Salvo no PC em Downloads\\GameModeHub ✅" : "⚠ " + r.Erro, ToastLength.Long)?.Show();
        }
        catch (Exception ex) { Diag.Log("Compartilhar: " + ex.Message); Toast.MakeText(this, "Não consegui enviar o arquivo", ToastLength.Long)?.Show(); }
        Finish();
    }

    private sealed class Cancelou : Java.Lang.Object, IDialogInterfaceOnCancelListener
    {
        private readonly Action _a;
        public Cancelou(Action a) { _a = a; }
        public void OnCancel(IDialogInterface dialog) => _a();
    }
}
