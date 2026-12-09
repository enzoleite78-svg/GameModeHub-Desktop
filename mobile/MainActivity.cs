// ======================================================================================================
//  ARQUIVO: (app Android) MainActivity.cs
//  Tela principal do app: barra de abas (Inicio, Mouse, Teclado, Jogos, Ajustes), conexao com o PC (PcClient), atualizacao periodica do estado e troca de abas.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Speech;
using Android.Views;
using Android.Widget;
using AndroidX.Activity.Result;
using AndroidX.Activity.Result.Contract;
using AndroidX.AppCompat.App;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.Dialog;
using Google.Android.Material.Snackbar;
using GameModeHubMobile.Abas;
using GameModeHubMobile.Core;
using GameModeHubMobile.Servicos;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile;

[Activity(Label = "@string/app_name", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    WindowSoftInputMode = SoftInput.AdjustResize,
    // CORREÇÃO: girar a tela não recria a tela (antes perdia o estado)
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable }, DataScheme = "gamemodehub")]
public class MainActivity : AppCompatActivity
{
    public PcClient Pc { get; private set; }
    private Aba[] _abas;
    private int _aba = -1;
    private FrameLayout _conteudo;
    private BottomNavigationView _nav;
    private TextView _txtPc, _txtStatus;
    private View _ponto;
    private CancellationTokenSource _descoberta;
    private ActivityResultLauncher _voz;
    private Action<string> _aoOuvir;
    private bool _visivel;

    public static readonly string[] NomesAbas = { "Início", "Mouse", "Teclado", "Jogos", "Ajustes" };
    private static readonly int[] IconesAbas = { Resource.Drawable.ic_inicio, Resource.Drawable.ic_mouse, Resource.Drawable.ic_teclado, Resource.Drawable.ic_jogos, Resource.Drawable.ic_ajustes };

    protected override void OnCreate(Bundle savedInstanceState)
    {
        Prefs.Iniciar(this);
        Temas.AplicarCor(this);
        base.OnCreate(savedInstanceState);

        _voz = RegisterForActivityResult(new ActivityResultContracts.StartActivityForResult(), new Retorno(r =>
        {
            if (r is not ActivityResult ar || ar.ResultCode != (int)Result.Ok || ar.Data == null) return;
            var lista = ar.Data.GetStringArrayListExtra(RecognizerIntent.ExtraResults);
            var texto = lista?.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(texto)) _aoOuvir?.Invoke(texto);
        }));

        MontarTela();
        _abas = new Aba[] { new InicioAba(this), new MouseAba(this), new TecladoAba(this), new JogosAba(this), new AjustesAba(this) };
        foreach (var a in _abas) { a.Raiz.Visibility = ViewStates.Gone; _conteudo.AddView(a.Raiz, new FrameLayout.LayoutParams(-1, -1)); }
        MostrarAba(0);              // CORREÇÃO: a aba inicial já aparece marcada
        ConectarPcAtual();
        try { Atalhos.Atualizar(this); } catch (Exception ex) { Crash.Salvar(ex, "atalhos", false); }
        TratarIntent(Intent);
        var erro = Crash.LerEApagar();
        if (erro != null) _conteudo.Post(() => MostrarErroAnterior(erro));
        else if (Prefs.C.Pcs.Count == 0) _conteudo.Post(() => Pareamento.Abrir(this));
    }

    /// <summary>5.1: se o app fechou por um erro, mostra o que aconteceu (com botão Copiar para mandar ao suporte).</summary>
    private void MostrarErroAnterior(string erro)
    {
        try
        {
            var tv = U.Texto(this, erro, 11);
            tv.SetTextIsSelectable(true);
            tv.SetPadding(U.Dp(this, 22), U.Dp(this, 8), U.Dp(this, 22), 0);
            var sv = new ScrollView(this); sv.AddView(tv);
            new MaterialAlertDialogBuilder(this).SetTitle("O app teve um erro da última vez")
                .SetMessage("Se ele fechou sozinho, foi por isto. Toque em Copiar e mande para quem dá suporte ao app.")
                .SetView(sv)
                .SetPositiveButton("Copiar", (s, e) =>
                {
                    ((Android.Content.ClipboardManager)GetSystemService(ClipboardService)).PrimaryClip = Android.Content.ClipData.NewPlainText("erro", erro);
                    Avisar("Erro copiado");
                })
                .SetNegativeButton("Fechar", (s, e) => { }).Show();
        }
        catch { }
    }

    /// <summary>
    /// 5.1: roda na thread da tela, só se a tela ainda existir, e sem derrubar o app se algo der errado.
    /// (Antes, uma resposta que chegava depois da tela fechar — ex.: o "Ligar o PC" espera até 90 s — podia fechar o app.)
    /// </summary>
    public void UI(Action a)
    {
        if (a == null || IsFinishing || IsDestroyed) return;
        RunOnUiThread(() =>
        {
            if (IsFinishing || IsDestroyed) return;
            try { a(); } catch (Exception ex) { Crash.Salvar(ex, "tela", false); }
        });
    }

    private void MontarTela()
    {
        var raiz = U.V(this);
        raiz.SetFitsSystemWindows(true);
        raiz.SetBackgroundColor(new Android.Graphics.Color(U.Cor(this, Resource.Attribute.colorSurface)));
        Window.SetStatusBarColor(new Android.Graphics.Color(U.Cor(this, Resource.Attribute.colorSurface)));
        Window.SetNavigationBarColor(new Android.Graphics.Color(U.Cor(this, Resource.Attribute.colorSurfaceContainer)));
        if (!Temas.Escuro(this))
        {
            Window.DecorView.SystemUiFlags = (SystemUiFlags)((int)SystemUiFlags.LightStatusBar | (int)SystemUiFlags.LightNavigationBar);
        }

        // ---- cabeçalho: PC + status + microfone ----
        var cab = U.H(this);
        cab.SetPadding(U.Dp(this, 18), U.Dp(this, 12), U.Dp(this, 10), U.Dp(this, 8));
        var info = U.V(this);
        var linha1 = U.H(this);
        _ponto = new View(this);
        _ponto.Background = U.Fundo(Android.Graphics.Color.Gray, U.Dp(this, 6));
        linha1.AddView(_ponto, new LinearLayout.LayoutParams(U.Dp(this, 10), U.Dp(this, 10)) { RightMargin = U.Dp(this, 8) });
        _txtPc = U.Texto(this, "GameModeHub", 20, true);
        linha1.AddView(_txtPc);
        info.AddView(linha1);
        _txtStatus = U.Sub(this, "Conectando…");
        _txtStatus.SetMaxLines(1); _txtStatus.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        info.AddView(_txtStatus);
        info.Click += (s, e) => EscolherPc();
        cab.AddView(info, U.LP(0, -2, 1));
        cab.AddView(U.Icone(this, Resource.Drawable.ic_mic, "Comando de voz", OuvirComando));
        raiz.AddView(cab);

        _conteudo = new FrameLayout(this);
        raiz.AddView(_conteudo, U.LP(-1, 0, 1));

        _nav = new BottomNavigationView(this);
        for (int i = 0; i < NomesAbas.Length; i++) _nav.Menu.Add(0, i + 1, i, NomesAbas[i]).SetIcon(IconesAbas[i]);
        _nav.LabelVisibilityMode = 1;     // sempre mostrar o nome
        _nav.ItemSelected += (s, e) => { MostrarAba(e.Item.ItemId - 1); e.Handled = true; };
        raiz.AddView(_nav, U.LP());
        SetContentView(raiz);
    }

    public void MostrarAba(int i)
    {
        if (i == _aba) return;
        if (_aba >= 0) { _abas[_aba].AoEsconder(); _abas[_aba].Raiz.Visibility = ViewStates.Gone; }
        _aba = i;
        _abas[i].Raiz.Visibility = ViewStates.Visible;
        if (_nav.SelectedItemId != i + 1) _nav.SelectedItemId = i + 1;
        if (_visivel) _abas[i].AoMostrar();
    }

    // ================= CONEXÃO =================
    public void ConectarPcAtual()
    {
        // CORREÇÃO 5.1: podia ser chamado de outra thread (depois do Wake-on-LAN) e mexer na tela fora da hora
        if (Looper.MyLooper() != Looper.MainLooper) { UI(ConectarPcAtual); return; }
        if (Pc != null)
        {
            Pc.EstadoMudou -= AoEstado; Pc.StatusRecebido -= AoStatus; Pc.Evento -= AoEvento;
            Pc.Dispose(); Pc = null;
        }
        var info = Prefs.PcAtual;
        if (info == null) { AoEstado(Conexao.SemPc); return; }
        Pc = new PcClient(info);
        Pc.EstadoMudou += AoEstado; Pc.StatusRecebido += AoStatus; Pc.Evento += AoEvento;
        UI(() => _txtPc.Text = info.Nome);
        if (_visivel) Pc.Iniciar();
        foreach (var a in _abas ?? Array.Empty<Aba>()) a.AoTrocarPc();
    }

    private void AoEstado(Conexao e) => UI(() =>
    {
        var (cor, txt) = e switch
        {
            Conexao.Online => (Android.Graphics.Color.ParseColor("#2BBF73"), "Online"),
            Conexao.Conectando => (Android.Graphics.Color.ParseColor("#F5B70E"), "Conectando…"),
            Conexao.Reconectando => (Android.Graphics.Color.ParseColor("#F5B70E"), "Reconectando…"),
            Conexao.Offline => (Android.Graphics.Color.ParseColor("#E5484D"), "Offline — PC desligado ou fora da rede"),
            Conexao.NaoAutorizado => (Android.Graphics.Color.ParseColor("#E5484D"), "Pareamento removido no PC — toque para parear de novo"),
            _ => (Android.Graphics.Color.Gray, "Nenhum PC — toque para adicionar")
        };
        _ponto.Background = U.Fundo(cor, U.Dp(this, 6));
        if (e != Conexao.Online) _txtStatus.Text = txt;
        if (e == Conexao.SemPc) _txtPc.Text = "GameModeHub";
        foreach (var a in _abas ?? Array.Empty<Aba>()) a.AoConexao(e);
    });

    private void AoStatus(JsonElement s) => UI(() =>
    {
        string T(string k) => s.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        var modo = s.TryGetProperty("modos", out var ms) ? ms.EnumerateArray().FirstOrDefault(m => m.GetProperty("ativo").GetBoolean()) : default;
        var partes = new List<string> { Pc?.TempoReal == true ? "Online ⚡" : "Online" };
        partes.Add(modo.ValueKind == JsonValueKind.Object ? "Modo: " + modo.GetProperty("nome").GetString() : "Desktop normal");
        if (T("janela").Length > 0) partes.Add("Em foco: " + T("janela"));
        _txtStatus.Text = string.Join(" · ", partes);
        foreach (var a in _abas) a.AoStatus(s);
        Notificacao.AoStatus(this, s);
    });

    /// <summary>Avisos do PC (troca de modo, timer) pelo tempo real.</summary>
    private void AoEvento(JsonElement e) => UI(() =>
    {
        var tipo = e.TryGetProperty("tipo", out var t) ? t.GetString() : "";
        string msg = tipo switch
        {
            "modo" => "PC: " + (e.TryGetProperty("nome", out var n) ? n.GetString() : "modo trocado"),
            "timer" => e.TryGetProperty("acao", out var a) && a.GetString() != "" ? $"PC: {a.GetString()} agendado" : "PC: timer cancelado",
            _ => null
        };
        if (msg == null) return;
        if (_visivel) Avisar(msg); else Notificacao.Aviso(this, msg);
    });

    // ================= CICLO DE VIDA =================
    protected override void OnResume()
    {
        base.OnResume();
        _visivel = true;
        Pc?.Iniciar();
        _abas[_aba].AoMostrar();
        // descoberta em segundo plano: se o PC mudou de IP (roteador reiniciou), atualiza sozinho
        _descoberta?.Cancel();
        _descoberta = new CancellationTokenSource();
        var ct = _descoberta.Token;
        _ = Task.Run(() => Descoberta.Ouvir(this, achado =>
        {
            var pc = Pc?.Info;
            if (pc == null || achado.Ip == pc.Ip) return;
            bool mesmo = (!string.IsNullOrEmpty(pc.Mac) && string.Equals(pc.Mac, achado.Mac, StringComparison.OrdinalIgnoreCase)) || pc.Nome == achado.Nome;
            if (!mesmo) return;
            Pc.TrocarIp(achado.Ip);
            if (string.IsNullOrEmpty(pc.Mac) && achado.Mac.Length > 0) { pc.Mac = achado.Mac; Prefs.Salvar(); }
            UI(() => Avisar($"O PC mudou de endereço ({achado.Ip}). Atualizado sozinho."));
        }, ct));
    }

    protected override void OnPause()
    {
        base.OnPause();
        _visivel = false;
        // CORREÇÃO: para tudo ao sair (antes a busca na rede continuava rodando)
        _abas[_aba].AoEsconder();
        Pc?.Parar();
        _descoberta?.Cancel();
    }

    protected override void OnDestroy()
    {
        _descoberta?.Cancel();
        Pc?.Dispose();
        base.OnDestroy();
    }

    protected override void OnNewIntent(Intent intent)
    {
        base.OnNewIntent(intent);
        TratarIntent(intent);
    }

    /// <summary>Links gamemodehub:// (atalhos do ícone, tags NFC, Rotinas/Tasker).</summary>
    private void TratarIntent(Intent i)
    {
        var u = i?.Data;
        if (u == null || u.Scheme != "gamemodehub") return;
        i.SetData(null);
        var host = u.Host ?? "";
        var resto = u.Path?.Trim('/') ?? "";
        _conteudo.PostDelayed(() =>
        {
            switch (host)
            {
                case "ligar": Acoes.LigarPc(this); break;
                case "trackpad": MostrarAba(1); break;
                case "teclado": MostrarAba(2); break;
                case "jogos": MostrarAba(3); break;
                case "restaurar": Executar(() => Pc?.Post("/restaurar"), "Desktop restaurado"); break;
                case "tv": Executar(() => Pc?.Post("/tv"), "Modo TV aberto no PC"); break;
                case "modo": if (resto.Length > 0) Executar(() => Pc?.Post("/modo/" + Uri.EscapeDataString(resto)), "Modo ativado"); break;
                case "favorito":
                    if (Prefs.C.ModoFavorito.Length > 0) Executar(() => Pc?.Post("/modo/" + Uri.EscapeDataString(Prefs.C.ModoFavorito)), "Modo ativado");
                    else Avisar("Escolha o modo favorito em Ajustes");
                    break;
                case "cena":
                    var cena = Prefs.C.Cenas.FirstOrDefault(c => c.Id == resto || c.Nome.Equals(Uri.UnescapeDataString(resto), StringComparison.OrdinalIgnoreCase));
                    if (cena != null) _ = Cenas.Executar(this, cena);
                    break;
            }
        }, 600);
    }

    // ================= BOTÕES DE VOLUME DO CELULAR → PC =================
    public override bool DispatchKeyEvent(KeyEvent e)
    {
        if (Prefs.C.VolumeBotoes && Pc?.Estado == Conexao.Online && (e.KeyCode == Keycode.VolumeUp || e.KeyCode == Keycode.VolumeDown))
        {
            if (e.Action == KeyEventActions.Down)
            {
                int d = e.KeyCode == Keycode.VolumeUp ? 4 : -4;
                _ = Pc.Get("/audio/volume?d=" + d).ContinueWith(t => { if (t.Result.Ok) UI(() => Avisar("Volume do PC: " + t.Result.Texto("volume") + "%")); });
            }
            return true;
        }
        return base.DispatchKeyEvent(e);
    }

    // ================= UTILITÁRIOS =================
    public void Avisar(string texto, int duracao = 0)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        // CORREÇÃO 5.1: aviso que chega com a tela fechada/em segundo plano virava erro e podia fechar o app
        if (Looper.MyLooper() != Looper.MainLooper) { UI(() => Avisar(texto, duracao)); return; }
        try
        {
            if (IsFinishing || IsDestroyed || _conteudo == null || !_conteudo.IsAttachedToWindow)
            {
                Toast.MakeText(ApplicationContext, texto, ToastLength.Short)?.Show();
                return;
            }
            var sb = Snackbar.Make(_conteudo, texto, duracao == 0 ? Snackbar.LengthShort : duracao);
            if (_nav != null && _nav.IsAttachedToWindow) sb.SetAnchorView(_nav);
            sb.Show();
        }
        catch (Exception ex) { Crash.Salvar(ex, "aviso", false); }
    }

    /// <summary>Roda um comando e mostra o resultado REAL que o PC respondeu (não só "Comando executado").</summary>
    public async void Executar(Func<Task<Resposta>> acao, string sucesso, View origem = null)
    {
        if (Pc == null) { Avisar("Adicione um PC em Ajustes"); return; }
        U.Piscar(origem);
        var t = acao();
        if (t == null) return;
        var r = await t;
        if (r.Ok)
        {
            var resumo = r.Texto("resumo");
            Avisar(string.IsNullOrEmpty(resumo) ? sucesso : resumo);
        }
        else Avisar("⚠ " + (string.IsNullOrEmpty(r.Erro) ? "Não deu certo" : r.Erro), Snackbar.LengthLong);
    }

    public void Confirmar(string titulo, string mensagem, string botao, Action sim)
    {
        new MaterialAlertDialogBuilder(this).SetTitle(titulo).SetMessage(mensagem)
            .SetPositiveButton(botao, (s, e) => sim())
            .SetNegativeButton("Cancelar", (s, e) => { })
            .Show();
    }

    public void EscolherPc()
    {
        var c = Prefs.C;
        if (c.Pcs.Count == 0 || Pc?.Estado == Conexao.NaoAutorizado) { Pareamento.Abrir(this); return; }
        var nomes = c.Pcs.Select(p => p.Nome + "  (" + p.Ip + ")").Append("➕  Adicionar outro PC").ToArray();
        new MaterialAlertDialogBuilder(this).SetTitle("Qual PC controlar?")
            .SetItems(nomes, (s, e) =>
            {
                if (e.Which >= c.Pcs.Count) { Pareamento.Abrir(this); return; }
                c.PcAtivo = c.Pcs[e.Which].Id; Prefs.Salvar(); ConectarPcAtual();
                Atalhos.Atualizar(this);
            }).Show();
    }

    // ================= VOZ =================
    public void Ouvir(string dica, Action<string> aoOuvir)
    {
        _aoOuvir = aoOuvir;
        var i = new Intent(RecognizerIntent.ActionRecognizeSpeech);
        i.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
        i.PutExtra(RecognizerIntent.ExtraLanguage, "pt-BR");
        i.PutExtra(RecognizerIntent.ExtraPrompt, dica);
        try { _voz.Launch(i); }
        catch { Avisar("Este celular não tem reconhecimento de voz instalado"); }
    }

    private void OuvirComando() =>
        Ouvir("Ex.: “volume 20”, “abrir Discord”, “modo TV”, “pausar”", texto => _ = Voz.Executar(this, texto));

    private sealed class Retorno : Java.Lang.Object, IActivityResultCallback
    {
        private readonly Action<Java.Lang.Object> _a;
        public Retorno(Action<Java.Lang.Object> a) { _a = a; }
        public void OnActivityResult(Java.Lang.Object result) => _a(result);
    }
}
