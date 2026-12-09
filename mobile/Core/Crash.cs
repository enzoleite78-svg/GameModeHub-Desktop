// ======================================================================================================
//  ARQUIVO: (app Android) Core/Crash.cs
//  Guarda qualquer erro grave em ultimo-erro.txt; se o app fechar, na proxima abertura mostra o erro com botao Copiar (em vez de fechar sem explicacao).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using Android.Content;
using Android.OS;

namespace GameModeHubMobile.Core;

/// <summary>
/// 5.1: guarda qualquer erro grave num arquivo. Se o app chegar a fechar, na próxima abertura ele mostra o erro
/// com um botão "Copiar" (para mandar para o suporte), em vez de fechar sem explicação.
/// </summary>
public static class Crash
{
    private static string _arquivo;

    public static void Iniciar(Context c)
    {
        _arquivo = Path.Combine(c.FilesDir.AbsolutePath, "ultimo-erro.txt");
        // erro em código .NET na thread da tela: registra e NÃO derruba o app
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (s, e) => { Salvar(e.Exception, "tela"); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Salvar(e.ExceptionObject as Exception, "fatal");
        TaskScheduler.UnobservedTaskException += (s, e) => { Salvar(e.Exception?.InnerException ?? e.Exception, "tarefa", false); e.SetObserved(); };
        // erro do lado Java (Android): registra antes de o sistema fechar o app
        var anterior = Java.Lang.Thread.DefaultUncaughtExceptionHandler;
        Java.Lang.Thread.DefaultUncaughtExceptionHandler = new Pegador(anterior);
    }

    /// <summary>grave = vira aviso na próxima abertura; senão vai só para o Diagnóstico.</summary>
    public static void Salvar(Exception ex, string onde, bool grave = true)
    {
        if (ex == null) return;
        Diag.Log($"ERRO ({onde}): {ex.GetType().Name}: {ex.Message}");
        if (!grave || _arquivo == null) return;
        try
        {
            var txt = $"GameModeHub Mobile · {DateTime.Now:dd/MM/yyyy HH:mm:ss} · {onde}\n" +
                      $"{Build.Manufacturer} {Build.Model} · Android {Build.VERSION.Release} (API {(int)Build.VERSION.SdkInt})\n\n" + ex;
            File.WriteAllText(_arquivo, txt.Length > 6000 ? txt[..6000] : txt);
        }
        catch { }
    }

    public static string LerEApagar()
    {
        try
        {
            if (_arquivo == null || !File.Exists(_arquivo)) return null;
            var t = File.ReadAllText(_arquivo);
            File.Delete(_arquivo);
            return t;
        }
        catch { return null; }
    }

    private sealed class Pegador : Java.Lang.Object, Java.Lang.Thread.IUncaughtExceptionHandler
    {
        private readonly Java.Lang.Thread.IUncaughtExceptionHandler _anterior;
        public Pegador(Java.Lang.Thread.IUncaughtExceptionHandler anterior) { _anterior = anterior; }
        public void UncaughtException(Java.Lang.Thread t, Java.Lang.Throwable e)
        {
            try
            {
                if (_arquivo != null)
                    File.WriteAllText(_arquivo, $"GameModeHub Mobile · {DateTime.Now:dd/MM/yyyy HH:mm:ss} · java ({t?.Name})\n" +
                        $"{Build.Manufacturer} {Build.Model} · Android {Build.VERSION.Release}\n\n{e}\n{string.Join("\n", e?.GetStackTrace()?.Take(25).Select(x => "  at " + x) ?? Array.Empty<string>())}");
            }
            catch { }
            _anterior?.UncaughtException(t, e);
        }
    }
}
