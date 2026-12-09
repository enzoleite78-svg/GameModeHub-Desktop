// ======================================================================================================
//  ARQUIVO: (app Android) Servicos/Servicos.cs
//  Servicos Android: Notificacao (fixa com volume e midia, mais avisos do PC), AcaoReceiver (recebe os botoes da notificacao), WidgetGmh (widget da tela inicial) e TileLigar (botao nas configuracoes rapidas para ligar o PC).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Service.QuickSettings;
using Android.Widget;
using GameModeHubMobile.Core;

namespace GameModeHubMobile.Servicos;

/// <summary>Notificação fixa com volume e mídia, e avisos do PC.</summary>
public static class Notificacao
{
    private const string Canal = "controle", CanalAvisos = "avisos";
    private const int IdFixa = 42;
    private static string _titulo = "\u0001", _modo = "";
    private static bool _tocando;

    public static void CriarCanais(Context c)
    {
        var nm = (NotificationManager)c.GetSystemService(Context.NotificationService);
        nm?.CreateNotificationChannel(new NotificationChannel(Canal, c.GetString(Resource.String.canal_controle), NotificationImportance.Low) { Description = "Volume e mídia do PC na barra de notificações" });
        nm?.CreateNotificationChannel(new NotificationChannel(CanalAvisos, c.GetString(Resource.String.canal_avisos), NotificationImportance.Default) { Description = "Troca de modo e timer de energia" });
    }

    private static bool Permitido(Context c) =>
        Build.VERSION.SdkInt < BuildVersionCodes.Tiramisu || c.CheckSelfPermission(Manifest.Permission.PostNotifications) == Permission.Granted;

    public static void AoStatus(Context c, JsonElement s)
    {
        if (!Prefs.C.Notificacao) return;
        var modo = s.TryGetProperty("modos", out var ms) ? ms.EnumerateArray().FirstOrDefault(m => m.GetProperty("ativo").GetBoolean()) : default;
        var nome = modo.ValueKind == JsonValueKind.Object ? modo.GetProperty("nome").GetString() : "Desktop normal";
        if (nome == _modo) return;
        _modo = nome;
        Mostrar(c);
    }

    public static void AoMidia(Context c, string titulo, string sub, bool tocando, bool forcar = false)
    {
        if (!Prefs.C.Notificacao) return;
        var t = titulo ?? "";
        if (!forcar && t == _titulo && tocando == _tocando) return;
        _titulo = t; _tocando = tocando;
        Mostrar(c, sub);
    }

    private static void Mostrar(Context c, string sub = null)
    {
        try { MostrarInterno(c, sub); }
        catch (Exception ex) { Crash.Salvar(ex, "notificação", false); }
    }

    private static void MostrarInterno(Context c, string sub)
    {
        if (!Permitido(c)) return;
        var pc = Prefs.PcAtual;
        var abrir = PendingIntent.GetActivity(c, 0, new Intent(c, typeof(MainActivity)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var titulo = string.IsNullOrEmpty(_titulo) || _titulo == "\u0001" ? (pc?.Nome ?? "GameModeHub") : _titulo;
        var texto = string.IsNullOrEmpty(sub) ? _modo : sub;
        var b = new Notification.Builder(c, Canal)
            .SetSmallIcon(Resource.Drawable.ic_jogos)
            .SetContentTitle(titulo)
            .SetContentText(string.IsNullOrEmpty(texto) ? "Controle rápido do PC" : texto)
            .SetOngoing(true).SetOnlyAlertOnce(true).SetShowWhen(false)
            .SetContentIntent(abrir)
            .AddAction(Acao(c, Resource.Drawable.ic_volmenos, "Volume −", AcaoReceiver.VolMenos))
            .AddAction(Acao(c, _tocando ? Resource.Drawable.ic_pause : Resource.Drawable.ic_play, "Tocar/pausar", AcaoReceiver.Play))
            .AddAction(Acao(c, Resource.Drawable.ic_volume, "Volume +", AcaoReceiver.VolMais))
            .AddAction(Acao(c, Resource.Drawable.ic_proxima, "Próxima", AcaoReceiver.Proxima))
            .SetStyle(new Notification.MediaStyle().SetShowActionsInCompactView(0, 1, 2));
        ((NotificationManager)c.GetSystemService(Context.NotificationService))?.Notify(IdFixa, b.Build());
    }

    private static Notification.Action Acao(Context c, int icone, string nome, string acao) =>
        new Notification.Action.Builder(Icon.CreateWithResource(c, icone), nome, AcaoReceiver.Intencao(c, acao)).Build();

    public static void Remover(Context c) => ((NotificationManager)c.GetSystemService(Context.NotificationService))?.Cancel(IdFixa);

    /// <summary>Aviso do PC quando o app está em segundo plano.</summary>
    public static void Aviso(Context c, string texto)
    {
        if (!Permitido(c)) return;
        var abrir = PendingIntent.GetActivity(c, 1, new Intent(c, typeof(MainActivity)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var n = new Notification.Builder(c, CanalAvisos).SetSmallIcon(Resource.Drawable.ic_jogos).SetContentTitle("GameModeHub")
            .SetContentText(texto).SetAutoCancel(true).SetContentIntent(abrir).Build();
        ((NotificationManager)c.GetSystemService(Context.NotificationService))?.Notify(100 + Math.Abs(texto.GetHashCode() % 50), n);
    }
}

/// <summary>Recebe os toques da notificação e do widget (funciona mesmo com o app fechado).</summary>
[BroadcastReceiver(Exported = false)]
public class AcaoReceiver : BroadcastReceiver
{
    public const string VolMais = "gmh.VOLMAIS", VolMenos = "gmh.VOLMENOS", Play = "gmh.PLAY", Proxima = "gmh.PROXIMA",
                        Ligar = "gmh.LIGAR", Favorito = "gmh.FAVORITO", Restaurar = "gmh.RESTAURAR";

    public static PendingIntent Intencao(Context c, string acao) =>
        PendingIntent.GetBroadcast(c, acao.GetHashCode(), new Intent(c, typeof(AcaoReceiver)).SetAction(acao), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

    public override void OnReceive(Context ctx, Intent intent)
    {
        Prefs.Iniciar(ctx);
        var acao = intent.Action;
        var pendente = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                switch (acao)
                {
                    case VolMais: { var r = await Acoes.Rapido(ctx, "/audio/volume?d=5"); if (r.Ok) Acoes.Mostrar(ctx, "Volume " + r.Texto("volume") + "%"); break; }
                    case VolMenos: { var r = await Acoes.Rapido(ctx, "/audio/volume?d=-5"); if (r.Ok) Acoes.Mostrar(ctx, "Volume " + r.Texto("volume") + "%"); break; }
                    case Play: await Acoes.Rapido(ctx, "/midia/acao?a=playpause"); break;
                    case Proxima: await Acoes.Rapido(ctx, "/midia/acao?a=next"); break;
                    case Restaurar: { var r = await Acoes.Rapido(ctx, "/restaurar", true); if (r.Ok) Acoes.Mostrar(ctx, "Desktop restaurado"); break; }
                    case Favorito:
                        if (Prefs.C.ModoFavorito.Length == 0) { Acoes.Mostrar(ctx, "Escolha o modo favorito no app (Ajustes)"); break; }
                        { var r = await Acoes.Rapido(ctx, "/modo/" + Uri.EscapeDataString(Prefs.C.ModoFavorito), true); if (r.Ok) Acoes.Mostrar(ctx, Prefs.C.ModoFavoritoNome + " ✅"); }
                        break;
                    case Ligar:
                        {
                            var pc = Prefs.PcAtual;
                            if (pc == null || pc.Mac.Length == 0) { Acoes.Mostrar(ctx, "Abra o app e pareie o PC primeiro"); break; }
                            Acoes.Mostrar(ctx, await Wol.Enviar(pc.Mac, pc.Ip) ? "Ligando " + pc.Nome + "…" : "Não consegui enviar o sinal");
                            break;
                        }
                }
            }
            catch (Exception ex) { Diag.Log("Ação rápida: " + ex.Message); }
            finally { pendente.Finish(); }
        });
    }
}

/// <summary>Widget da tela inicial: Ligar, Modo favorito, Volume −, Tocar/pausar, Volume +, Restaurar.</summary>
[BroadcastReceiver(Label = "@string/widget_nome", Exported = true)]
[IntentFilter(new[] { "android.appwidget.action.APPWIDGET_UPDATE" })]
[MetaData("android.appwidget.provider", Resource = "@xml/widget_info")]
public class WidgetGmh : AppWidgetProvider
{
    public override void OnUpdate(Context c, AppWidgetManager mgr, int[] ids)
    {
        var v = new RemoteViews(c.PackageName, Resource.Layout.widget);
        v.SetOnClickPendingIntent(Resource.Id.wLigar, AcaoReceiver.Intencao(c, AcaoReceiver.Ligar));
        v.SetOnClickPendingIntent(Resource.Id.wModo, AcaoReceiver.Intencao(c, AcaoReceiver.Favorito));
        v.SetOnClickPendingIntent(Resource.Id.wVolMenos, AcaoReceiver.Intencao(c, AcaoReceiver.VolMenos));
        v.SetOnClickPendingIntent(Resource.Id.wPlay, AcaoReceiver.Intencao(c, AcaoReceiver.Play));
        v.SetOnClickPendingIntent(Resource.Id.wVolMais, AcaoReceiver.Intencao(c, AcaoReceiver.VolMais));
        v.SetOnClickPendingIntent(Resource.Id.wRestaurar, AcaoReceiver.Intencao(c, AcaoReceiver.Restaurar));
        mgr.UpdateAppWidget(ids, v);
    }
}

/// <summary>Bloco rápido "Ligar PC" (barra de notificações).</summary>
[Service(Exported = true, Label = "@string/tile_ligar", Icon = "@drawable/ic_raio", Permission = "android.permission.BIND_QUICK_SETTINGS_TILE")]
[IntentFilter(new[] { "android.service.quicksettings.action.QS_TILE" })]
public class TileLigar : TileService
{
    public override void OnStartListening()
    {
        base.OnStartListening();
        if (QsTile == null) return;
        Prefs.Iniciar(this);
        QsTile.State = Prefs.PcAtual != null ? TileState.Inactive : TileState.Unavailable;
        QsTile.UpdateTile();
    }

    public override void OnClick()
    {
        base.OnClick();
        Prefs.Iniciar(this);
        _ = Acoes.LigarPcSemTela(this);
    }
}

/// <summary>Bloco rápido "Modo favorito" (ex.: Modo TV).</summary>
[Service(Exported = true, Label = "@string/tile_modo", Icon = "@drawable/ic_tv", Permission = "android.permission.BIND_QUICK_SETTINGS_TILE")]
[IntentFilter(new[] { "android.service.quicksettings.action.QS_TILE" })]
public class TileFavorito : TileService
{
    public override void OnStartListening()
    {
        base.OnStartListening();
        if (QsTile == null) return;
        Prefs.Iniciar(this);
        QsTile.Label = Prefs.C.ModoFavoritoNome.Length > 0 ? Prefs.C.ModoFavoritoNome : GetString(Resource.String.tile_modo);
        QsTile.State = Prefs.C.ModoFavorito.Length > 0 ? TileState.Inactive : TileState.Unavailable;
        QsTile.UpdateTile();
    }

    public override async void OnClick()
    {
        base.OnClick();
        Prefs.Iniciar(this);
        if (Prefs.C.ModoFavorito.Length == 0) { Acoes.Mostrar(this, "Escolha o modo favorito no app (Ajustes)"); return; }
        var r = await Acoes.Rapido(this, "/modo/" + Uri.EscapeDataString(Prefs.C.ModoFavorito), true);
        if (r.Ok) Acoes.Mostrar(this, Prefs.C.ModoFavoritoNome + " ✅");
    }
}

/// <summary>Atalhos ao segurar o ícone do app.</summary>
public static class Atalhos
{
    public static void Atualizar(Context c)
    {
        try
        {
            if (c.GetSystemService(Java.Lang.Class.FromType(typeof(ShortcutManager))) is not ShortcutManager sm) return;
            ShortcutInfo A(string id, string rotulo, int icone, string url) =>
                new ShortcutInfo.Builder(c, id).SetShortLabel(rotulo).SetIcon(Icon.CreateWithResource(c, icone))
                    .SetIntent(new Intent(c, typeof(MainActivity)).SetAction(Intent.ActionView).SetData(Android.Net.Uri.Parse(url))).Build();
            var lista = new List<ShortcutInfo>
            {
                A("ligar", "Ligar PC", Resource.Drawable.ic_raio, "gamemodehub://ligar"),
                A("trackpad", "Trackpad", Resource.Drawable.ic_mouse, "gamemodehub://trackpad"),
                A("restaurar", "Restaurar desktop", Resource.Drawable.ic_restaurar, "gamemodehub://restaurar"),
            };
            if (Prefs.C.ModoFavorito.Length > 0) lista.Insert(1, A("favorito", Prefs.C.ModoFavoritoNome, Resource.Drawable.ic_tv, "gamemodehub://favorito"));
            sm.SetDynamicShortcuts(lista);
        }
        catch (Exception ex) { Diag.Log("Atalhos do ícone: " + ex.Message); }
    }
}
