// ======================================================================================================
//  ARQUIVO: (app Android) App.cs
//  Aplicativo Android (Application): inicializacao e a classe Temas (cores claro/escuro e destaque do app).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using Android.App;
using Android.Content;
using Android.Content.Res;
using Android.Runtime;
using AndroidX.AppCompat.App;
using Google.Android.Material.Color;
using GameModeHubMobile.Core;
using GameModeHubMobile.Servicos;

namespace GameModeHubMobile;

[Application]
public class App : Application
{
    public App(IntPtr h, JniHandleOwnership t) : base(h, t) { }

    public override void OnCreate()
    {
        base.OnCreate();
        Crash.Iniciar(this);
        Prefs.Iniciar(this);
        try { Temas.AplicarModoNoturno(); } catch (Exception ex) { Crash.Salvar(ex, "tema", false); }
        try { Notificacao.CriarCanais(this); } catch (Exception ex) { Crash.Salvar(ex, "canais", false); }
    }
}

/// <summary>
/// Tema: Automático (segue o sistema) / Claro / Escuro + cor de destaque.
/// "Cor do sistema" usa o Material You (cores do papel de parede, Android 12+).
/// Substitui os 8 temas fixos da versão antiga.
/// </summary>
public static class Temas
{
    public static readonly (string id, string nome, string hex)[] Cores =
    {
        ("sistema", "Do sistema (Material You)", ""), ("verde", "Verde", "#2BBF73"), ("azul", "Azul", "#3B82F6"),
        ("laranja", "Laranja", "#F56A0E"), ("roxo", "Roxo", "#8B5CF6"), ("rosa", "Rosa", "#E5487F"), ("ciano", "Ciano", "#0EA5C6")
    };

    public static void AplicarCor(Activity a)
    {
        var c = Prefs.C.Cor;
        if (c == "sistema" && DynamicColors.IsDynamicColorAvailable) { DynamicColors.ApplyToActivityIfAvailable(a); return; }
        int estilo = c switch
        {
            "azul" => Resource.Style.Cor_Azul, "laranja" => Resource.Style.Cor_Laranja, "roxo" => Resource.Style.Cor_Roxo,
            "rosa" => Resource.Style.Cor_Rosa, "ciano" => Resource.Style.Cor_Ciano, _ => Resource.Style.Cor_Verde
        };
        a.Theme.ApplyStyle(estilo, true);
    }

    public static void AplicarModoNoturno()
    {
        AppCompatDelegate.DefaultNightMode = Prefs.C.Tema switch
        {
            "claro" => AppCompatDelegate.ModeNightNo,
            "escuro" => AppCompatDelegate.ModeNightYes,
            _ => AppCompatDelegate.ModeNightFollowSystem
        };
    }

    public static bool Escuro(Context c) => (c.Resources.Configuration.UiMode & UiMode.NightMask) == UiMode.NightYes;
}
