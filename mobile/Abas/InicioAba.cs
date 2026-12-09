// ======================================================================================================
//  ARQUIVO: (app Android) Abas/InicioAba.cs
//  Aba Inicio: estado do PC (CPU/RAM/audio), modos, perfis, cenas/atalhos rapidos, energia (desligar, suspender, Wake-on-LAN), midia e volume.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Button;
using Google.Android.Material.Dialog;
using Google.Android.Material.ProgressIndicator;
using GameModeHubMobile.Core;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile.Abas;

/// <summary>Início: modos (vêm do PC), áudio, tocando agora, cenas, desempenho e energia.</summary>
public class InicioAba : Aba
{
    private readonly LinearLayout _corpo;
    private GridLayout _gradeModos;
    private TextView _txtAgora, _txtFoco, _txtSaida, _txtVol, _txtMidiaTitulo, _txtMidiaSub, _txtTimer;
    private SeekBar _volume;
    private MaterialButton _btnMudo, _btnPlay, _btnTimer;
    private ImageView _capa;
    private View _cardMidia;
    private Google.Android.Material.Chip.ChipGroup _cenas;
    private LinearProgressIndicator _cpu, _ram, _gpu;
    private TextView _txtCpu, _txtRam, _txtGpu;
    private bool _mexendoVolume;
    private string _assinaturaModos = "", _tituloMidia = null;
    private CancellationTokenSource _loop;
    private int _timerSeg;

    public InicioAba(MainActivity a) : base(a)
    {
        var (sv, corpo) = Pagina();
        _corpo = corpo; Raiz = sv;

        // ---- AGORA + MODOS ----
        var agora = U.V(C);
        _txtAgora = U.Texto(C, "Desktop normal", 20, true);
        _txtFoco = U.Sub(C, "");
        agora.AddView(_txtAgora); agora.AddView(_txtFoco);
        _gradeModos = U.Grade(C, 2);
        _gradeModos.LayoutParameters = U.LP(top: U.Dp(C, 12));
        agora.AddView(_gradeModos);
        var linhaAgora = U.H(C);
        linhaAgora.LayoutParameters = U.LP(top: U.Dp(C, 6));
        var restaurar = U.Botao(C, "Restaurar desktop", U.Estilo.Contorno, Resource.Drawable.ic_restaurar);
        restaurar.Click += (s, e) => A.Executar(() => Pc?.Post("/restaurar"), "Desktop restaurado", restaurar);
        linhaAgora.AddView(restaurar, U.LP(0, -2, 1, right: U.Dp(C, 6)));
        var tv = U.Botao(C, "Modo TV no PC", U.Estilo.Contorno, Resource.Drawable.ic_tv);
        tv.Click += (s, e) => A.Executar(() => Pc?.Post("/tv"), "Modo TV aberto no PC", tv);
        linhaAgora.AddView(tv, U.LP(0, -2, 1, left: U.Dp(C, 6)));
        agora.AddView(linhaAgora);
        corpo.AddView(U.Cartao(C, agora));

        // ---- ÁUDIO ----
        corpo.AddView(U.Rotulo(C, "Áudio"));
        var aud = U.V(C);
        var linhaVol = U.H(C);
        _btnMudo = U.Icone(C, Resource.Drawable.ic_volume, "Mudo", async () =>
        {
            var r = await (Pc?.Get("/audio/mudo") ?? Task.FromResult(new Resposta()));
            if (r.Ok) AtualizarMudo(r.Texto("mudo") == "true"); else A.Avisar("⚠ " + r.Erro);
        });
        linhaVol.AddView(_btnMudo);
        _volume = new SeekBar(C) { Max = 100 };
        DateTime ultimoEnvio = DateTime.MinValue;
        _volume.ProgressChanged += (s, e) =>
        {
            _txtVol.Text = e.Progress + "%";
            if (!e.FromUser) return;
            if ((DateTime.UtcNow - ultimoEnvio).TotalMilliseconds < 120) return;
            ultimoEnvio = DateTime.UtcNow;
            _ = Pc?.Get("/audio/volume?v=" + e.Progress);
        };
        _volume.StartTrackingTouch += (s, e) => _mexendoVolume = true;
        _volume.StopTrackingTouch += (s, e) => { _mexendoVolume = false; _ = Pc?.Get("/audio/volume?v=" + _volume.Progress); U.Toque(_volume); };
        linhaVol.AddView(_volume, U.LP(0, -2, 1));
        _txtVol = U.Texto(C, "—", 15, true);
        _txtVol.SetMinWidth(U.Dp(C, 44));
        _txtVol.Gravity = GravityFlags.End;
        linhaVol.AddView(_txtVol);
        aud.AddView(linhaVol);
        _txtSaida = U.Sub(C, "Saída: —");
        _txtSaida.LayoutParameters = U.LP(top: U.Dp(C, 6), left: U.Dp(C, 4));
        aud.AddView(_txtSaida);
        var linhaAud = U.H(C);
        linhaAud.LayoutParameters = U.LP(top: U.Dp(C, 8));
        linhaAud.AddView(U.Compacto(U.Botao(C, "A ⇄ B", U.Estilo.Tonal, 0, () => A.Executar(() => Pc?.Get("/audio/toggle"), "Saída trocada"))), U.LP(0, -2, 1, right: U.Dp(C, 4)));
        linhaAud.AddView(U.Compacto(U.Botao(C, "Saídas", U.Estilo.Tonal, 0, EscolherSaida)), U.LP(0, -2, 1, left: U.Dp(C, 4), right: U.Dp(C, 4)));
        linhaAud.AddView(U.Compacto(U.Botao(C, "Mixer", U.Estilo.Tonal, 0, AbrirMixer)), U.LP(0, -2, 1, left: U.Dp(C, 4)));
        aud.AddView(linhaAud);
        corpo.AddView(U.Cartao(C, aud));

        // ---- TOCANDO AGORA ----
        var midia = U.H(C);
        _capa = new ImageView(C);
        _capa.SetScaleType(ImageView.ScaleType.CenterCrop);
        _capa.ClipToOutline = true;
        _capa.Background = U.Fundo(U.Cor(C, Resource.Attribute.colorSurfaceVariant), U.Dp(C, 12));
        midia.AddView(_capa, new LinearLayout.LayoutParams(U.Dp(C, 64), U.Dp(C, 64)) { RightMargin = U.Dp(C, 12) });
        var txtM = U.V(C);
        _txtMidiaTitulo = U.Texto(C, "Nada tocando", 15, true); _txtMidiaTitulo.SetMaxLines(1); _txtMidiaTitulo.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        _txtMidiaSub = U.Sub(C, ""); _txtMidiaSub.SetMaxLines(1); _txtMidiaSub.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        txtM.AddView(_txtMidiaTitulo); txtM.AddView(_txtMidiaSub);
        midia.AddView(txtM, U.LP(0, -2, 1));
        var ctl = U.V(C);
        var botoesM = U.H(C, GravityFlags.Center);
        botoesM.AddView(U.Icone(C, Resource.Drawable.ic_anterior, "Anterior", () => Midia("prev")));
        _btnPlay = U.Icone(C, Resource.Drawable.ic_play, "Tocar/pausar", () => Midia("playpause"));
        botoesM.AddView(_btnPlay, U.LP(-2, -2, left: U.Dp(C, 4), right: U.Dp(C, 4)));
        botoesM.AddView(U.Icone(C, Resource.Drawable.ic_proxima, "Próxima", () => Midia("next")));
        var midiaTudo = U.V(C);
        midiaTudo.AddView(midia);
        botoesM.LayoutParameters = U.LP(top: U.Dp(C, 8));
        midiaTudo.AddView(botoesM);
        _cardMidia = U.Cartao(C, midiaTudo);
        corpo.AddView(U.Rotulo(C, "Tocando agora"));
        corpo.AddView(_cardMidia);

        // ---- CENAS ----
        corpo.AddView(U.Rotulo(C, "Cenas (vários comandos de uma vez)"));
        _cenas = U.Grupo(C);
        corpo.AddView(U.Cartao(C, _cenas));
        MontarCenas();

        // ---- DESEMPENHO ----
        corpo.AddView(U.Rotulo(C, "Desempenho do PC"));
        var des = U.V(C);
        (_cpu, _txtCpu) = Barra(des, "CPU");
        (_gpu, _txtGpu) = Barra(des, "GPU");
        (_ram, _txtRam) = Barra(des, "RAM");
        corpo.AddView(U.Cartao(C, des));

        // ---- ENERGIA ----
        corpo.AddView(U.Rotulo(C, "Energia"));
        var en = U.V(C);
        var ligar = U.Botao(C, "Ligar o PC (Wake-on-LAN)", U.Estilo.Cheio, Resource.Drawable.ic_raio, () => Acoes.LigarPc(A));
        en.AddView(ligar);
        var grade = U.Grade(C, 3);
        grade.LayoutParameters = U.LP(top: U.Dp(C, 8));
        U.NaGrade(grade, Segurar("Suspender", () => A.Executar(() => Pc?.Post("/suspender"), "PC suspendendo…")), 3);
        U.NaGrade(grade, Segurar("Reiniciar", () => A.Executar(() => Pc?.Post("/reiniciar"), "PC reiniciando…")), 3);
        U.NaGrade(grade, Segurar("Desligar", () => A.Executar(() => Pc?.Post("/desligar"), "PC desligando…")), 3);
        en.AddView(grade);
        en.AddView(U.Sub(C, "Segure o botão por 1 segundo para confirmar (evita desligar sem querer)."));
        _btnTimer = U.Botao(C, "Timer: desligar/suspender depois", U.Estilo.Tonal, 0, AbrirTimer);
        _btnTimer.LayoutParameters = U.LP(top: U.Dp(C, 10));
        en.AddView(_btnTimer);
        _txtTimer = U.Sub(C, ""); _txtTimer.Visibility = ViewStates.Gone;
        en.AddView(_txtTimer);
        var avancado = U.Botao(C, "Avançado…", U.Estilo.Texto, 0, Avancado);
        en.AddView(avancado);
        corpo.AddView(U.Cartao(C, en));
    }

    private (LinearProgressIndicator, TextView) Barra(LinearLayout pai, string nome)
    {
        var l = U.H(C);
        l.LayoutParameters = U.LP(bottom: U.Dp(C, 8));
        var t = U.Texto(C, nome, 13, true); t.SetMinWidth(U.Dp(C, 44));
        l.AddView(t);
        var p = new LinearProgressIndicator(C) { Max = 100, TrackCornerRadius = U.Dp(C, 4), TrackThickness = U.Dp(C, 8) };
        l.AddView(p, U.LP(0, -2, 1));
        var v = U.Sub(C, "—"); v.SetMinWidth(U.Dp(C, 64)); v.Gravity = GravityFlags.End;
        l.AddView(v);
        pai.AddView(l);
        return (p, v);
    }

    /// <summary>Botão que só dispara se segurar 1 s (CORREÇÃO: antes um toque sem querer desligava o PC).</summary>
    private MaterialButton Segurar(string texto, Action acao)
    {
        var b = U.Botao(C, texto, U.Estilo.Tonal);
        var h = new Handler(Looper.MainLooper);
        bool disparou = false;
        var r = new Java.Lang.Runnable(() => { disparou = true; U.Toque(b, true); b.Text = texto; acao(); });
        b.Touch += (s, e) =>
        {
            switch (e.Event.Action)
            {
                case MotionEventActions.Down: disparou = false; b.Text = "Segure…"; b.Pressed = true; h.PostDelayed(r, 1000); break;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    h.RemoveCallbacks(r); b.Pressed = false; b.Text = texto;
                    if (!disparou && e.Event.Action == MotionEventActions.Up) A.Avisar("Segure “" + texto + "” por 1 segundo para confirmar");
                    break;
            }
            e.Handled = true;
        };
        return b;
    }

    // ================= ATUALIZAÇÃO =================
    public override void AoStatus(JsonElement s)
    {
        var modos = s.TryGetProperty("modos", out var ms) ? ms.EnumerateArray().ToList() : new List<JsonElement>();
        var ativo = modos.FirstOrDefault(m => Bool(m, "ativo"));
        _txtAgora.Text = ativo.ValueKind == JsonValueKind.Object ? "Modo: " + Str(ativo, "nome") : "Desktop normal";
        var foco = Str(s, "janela");
        _txtFoco.Text = (foco.Length > 0 ? "Em foco: " + foco + "   ·   " : "") + "Perfil: " + Str(s, "perfilNome", "—");

        var assinatura = string.Join("|", modos.Select(m => Str(m, "id") + Str(m, "nome") + Str(m, "cor") + Bool(m, "ativo")));
        if (assinatura != _assinaturaModos)
        {
            _assinaturaModos = assinatura;
            _gradeModos.RemoveAllViews();
            foreach (var m in modos)
            {
                var id = Str(m, "id"); var nome = Str(m, "nome");
                var b = U.Botao(C, nome, Bool(m, "ativo") ? U.Estilo.Cheio : U.Estilo.Tonal);
                var cor = U.Hex(Str(m, "cor"), Android.Graphics.Color.Gray);
                if (Bool(m, "ativo")) { b.BackgroundTintList = Android.Content.Res.ColorStateList.ValueOf(cor); b.SetTextColor(Brilho(cor) > 0.6 ? Android.Graphics.Color.Black : Android.Graphics.Color.White); }
                else { b.StrokeColor = Android.Content.Res.ColorStateList.ValueOf(cor); b.StrokeWidth = U.Dp(C, 2); }
                b.SetMinHeight(U.Dp(C, 56));
                b.Click += (s2, e2) => { U.Toque(b); A.Executar(() => Pc?.Post("/modo/" + Uri.EscapeDataString(id)), nome + " ativado", b); };
                U.NaGrade(_gradeModos, b);
            }
            if (modos.Count == 0) U.NaGrade(_gradeModos, U.Sub(C, "Nenhum modo neste perfil do PC."));
        }

        if (!_mexendoVolume)
        {
            var v = Int(s, "volume", -1);
            if (v >= 0) _volume.Progress = v;
        }
        AtualizarMudo(Bool(s, "mudo"));
        var slot = Str(s, "slotAudio", "A");
        _txtSaida.Text = $"Saída {slot}: " + (slot == "B" ? Str(s, "saidaB") : Str(s, "saidaA"));

        _timerSeg = Int(s, "timerSeg");
        var acao = Str(s, "timer");
        _txtTimer.Visibility = acao.Length > 0 ? ViewStates.Visible : ViewStates.Gone;
        _txtTimer.Text = acao.Length > 0 ? $"⏰ {Primeira(acao)} em {_timerSeg / 60} min {_timerSeg % 60:00} s" : "";
    }

    private static double Brilho(Android.Graphics.Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
    private static string Primeira(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1);

    private void AtualizarMudo(bool mudo)
    {
        _btnMudo.Icon = AndroidX.Core.Content.ContextCompat.GetDrawable(C, mudo ? Resource.Drawable.ic_mudo : Resource.Drawable.ic_volume);
        _txtVol.Alpha = mudo ? 0.4f : 1f;
    }

    public override void AoMostrar()
    {
        _loop?.Cancel();
        _loop = new CancellationTokenSource();
        var ct = _loop.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { if (Online) { await AtualizarMidia(); await AtualizarDesempenho(); } }
                catch (Exception ex) { Crash.Salvar(ex, "início", false); }
                try { await Task.Delay(3000, ct); } catch { break; }
            }
        });
        MontarCenas();
    }

    public override void AoEsconder() => _loop?.Cancel();

    public override void AoTrocarPc() { _assinaturaModos = ""; _tituloMidia = null; A.UI(() => { _gradeModos.RemoveAllViews(); _txtAgora.Text = "—"; }); }

    private async Task AtualizarMidia()
    {
        var r = await Pc.Get("/midia");
        if (!r.Ok) return;
        bool tem = r.Texto("tem") == "true";
        var titulo = r.Texto("titulo");
        var sub = string.Join(" · ", new[] { r.Texto("artista"), r.Texto("app") }.Where(x => !string.IsNullOrWhiteSpace(x)));
        bool tocando = r.Texto("tocando") == "true";
        Bitmap capa = null;
        bool trocouCapa = tem && titulo != _tituloMidia;
        if (trocouCapa && r.Texto("capa") == "true")
        {
            var b = await Pc.Bytes("/midia/capa");
            if (b != null) capa = BitmapFactory.DecodeByteArray(b, 0, b.Length, new BitmapFactory.Options { InSampleSize = 2 });
        }
        A.UI(() =>
        {
            _txtMidiaTitulo.Text = tem ? (titulo.Length > 0 ? titulo : "Mídia sem título") : "Nada tocando";
            _txtMidiaSub.Text = tem ? sub : "Abra o Spotify, YouTube etc. no PC";
            _btnPlay.Icon = AndroidX.Core.Content.ContextCompat.GetDrawable(C, tocando ? Resource.Drawable.ic_pause : Resource.Drawable.ic_play);
            if (trocouCapa) { _capa.SetImageBitmap(capa); _tituloMidia = titulo; }
        });
        Servicos.Notificacao.AoMidia(A, tem ? titulo : null, sub, tocando);
    }

    private async Task AtualizarDesempenho()
    {
        var r = await Pc.Get("/desempenho");
        if (!r.Ok) return;
        int cpu = int.TryParse(r.Texto("cpu"), out var c) ? c : 0, ram = int.TryParse(r.Texto("ram"), out var m) ? m : 0, gpu = int.TryParse(r.Texto("gpu"), out var g) ? g : -1;
        A.UI(() =>
        {
            _cpu.SetProgressCompat(cpu, true); _txtCpu.Text = cpu + "%";
            _ram.SetProgressCompat(ram, true); _txtRam.Text = $"{r.Texto("ramUsada")}/{r.Texto("ramTotal")} GB";
            if (gpu >= 0) { _gpu.SetProgressCompat(gpu, true); _txtGpu.Text = gpu + "%"; } else _txtGpu.Text = "—";
        });
    }

    private void Midia(string acao)
    {
        A.Executar(() => Pc?.Get("/midia/acao?a=" + acao), acao == "playpause" ? "Tocar/pausar" : acao == "next" ? "Próxima" : "Anterior");
        _ = Task.Run(async () => { await Task.Delay(700); if (Online) await AtualizarMidia(); });
    }

    // ================= DIÁLOGOS =================
    private async void EscolherSaida()
    {
        if (Pc == null) return;
        var r = await Pc.Get("/audio/saidas");
        if (!r.Ok || !r.Json.TryGetProperty("saidas", out var arr)) { A.Avisar("⚠ " + r.Erro); return; }
        var lista = arr.EnumerateArray().ToList();
        var nomes = lista.Select(s => (Str(s, "slot").Length > 0 ? $"[{Str(s, "slot")}] " : "") + Str(s, "nome")).ToArray();
        int atual = lista.FindIndex(s => Bool(s, "padrao"));
        new MaterialAlertDialogBuilder(C).SetTitle("Tocar o som do PC em…")
            .SetSingleChoiceItems(nomes, atual, (s, e) =>
            {
                var id = Str(lista[e.Which], "id");
                A.Executar(() => Pc.Get("/audio/definir?id=" + Uri.EscapeDataString(id)), "Saída trocada");
                ((Android.App.Dialog)s).Dismiss();
            }).SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }

    /// <summary>NOVO: volume de cada programa (Spotify, Discord, jogo…).</summary>
    private async void AbrirMixer()
    {
        if (Pc == null) return;
        var r = await Pc.Get("/audio/apps");
        if (!r.Ok || !r.Json.TryGetProperty("apps", out var arr)) { A.Avisar("⚠ " + r.Erro); return; }
        var corpo = U.V(C, 20);
        var apps = arr.EnumerateArray().ToList();
        if (apps.Count == 0) corpo.AddView(U.Sub(C, "Nenhum programa tocando som agora."));
        foreach (var app in apps)
        {
            int pid = Int(app, "pid");
            corpo.AddView(U.Texto(C, Str(app, "nome"), 14, true));
            var l = U.H(C);
            bool mudo = Bool(app, "mudo");
            var bm = U.Icone(C, mudo ? Resource.Drawable.ic_mudo : Resource.Drawable.ic_volume, "Mudo");
            bm.Click += async (s, e) =>
            {
                mudo = !mudo;
                bm.Icon = AndroidX.Core.Content.ContextCompat.GetDrawable(C, mudo ? Resource.Drawable.ic_mudo : Resource.Drawable.ic_volume);
                await Pc.Get($"/audio/app?pid={pid}&mudo={(mudo ? 1 : 0)}");
            };
            l.AddView(bm);
            var sb = new SeekBar(C) { Max = 100, Progress = Int(app, "volume", 100) };
            sb.StopTrackingTouch += (s, e) => _ = Pc.Get($"/audio/app?pid={pid}&v={sb.Progress}");
            l.AddView(sb, U.LP(0, -2, 1));
            l.LayoutParameters = U.LP(bottom: U.Dp(C, 10));
            corpo.AddView(l);
        }
        var sv = new ScrollView(C); sv.AddView(corpo);
        new MaterialAlertDialogBuilder(C).SetTitle("Mixer do PC").SetView(sv).SetPositiveButton("Fechar", (s, e) => { }).Show();
    }

    private void AbrirTimer()
    {
        if (_timerSeg > 0)
        {
            A.Confirmar("Timer ativo", $"Faltam {_timerSeg / 60} min. Cancelar?", "Cancelar timer",
                () => A.Executar(() => Pc?.Post("/timer", new() { ["acao"] = "cancelar" }), "Timer cancelado"));
            return;
        }
        var acoes = new[] { "suspender", "desligar", "reiniciar" };
        var nomesA = new[] { "Suspender", "Desligar", "Reiniciar" };
        int escolhida = 0;
        new MaterialAlertDialogBuilder(C).SetTitle("O que fazer?")
            .SetSingleChoiceItems(nomesA, 0, (s, e) => escolhida = e.Which)
            .SetPositiveButton("Próximo", (s, e) =>
            {
                var mins = new[] { 15, 30, 45, 60, 90, 120, 180 };
                new MaterialAlertDialogBuilder(C).SetTitle(nomesA[escolhida] + " em…")
                    .SetItems(mins.Select(m => m < 60 ? m + " minutos" : (m / 60.0).ToString("0.#") + " hora(s)").ToArray(), (s2, e2) =>
                        A.Executar(() => Pc?.Post("/timer", new() { ["acao"] = acoes[escolhida], ["min"] = mins[e2.Which].ToString() }), $"{nomesA[escolhida]} em {mins[e2.Which]} min"))
                    .Show();
            })
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }

    /// <summary>MELHORIA: "Fechar jogo travado" saiu do lado do botão Novo e ficou aqui, com confirmação.</summary>
    private void Avancado()
    {
        new MaterialAlertDialogBuilder(C).SetTitle("Avançado")
            .SetItems(new[] { "Fechar o jogo/programa travado em foco", "Alt + Tab", "Gerenciador de tarefas" }, (s, e) =>
            {
                switch (e.Which)
                {
                    case 0: A.Confirmar("Fechar o programa em foco?", "Use quando um jogo travar. O que não foi salvo será perdido.", "Fechar",
                        () => A.Executar(() => Pc?.Post("/kill/ativo"), "Programa fechado e mouse destravado")); break;
                    case 1: A.Executar(() => Pc?.Get("/alttab"), "Alt + Tab"); break;
                    case 2: Pc?.Comando("k taskmgr"); A.Avisar("Gerenciador de tarefas"); break;
                }
            }).Show();
    }

    // ================= CENAS =================
    public void MontarCenas()
    {
        _cenas.RemoveAllViews();
        foreach (var c in Prefs.C.Cenas.ToList())
        {
            var ch = U.Chip(C, c.Icone + "  " + c.Nome, () => _ = Cenas.Executar(A, c));
            ch.LongClick += (s, e) => EditorCena.Abrir(A, c, MontarCenas);
            _cenas.AddView(ch);
        }
        var nova = U.Chip(C, "＋ Nova cena", () => EditorCena.Abrir(A, null, MontarCenas));
        _cenas.AddView(nova);
        if (Prefs.C.Cenas.Count > 0)
        {
            var dica = U.Sub(C, "Toque para rodar · segure para editar");
            _cenas.AddView(dica);
        }
    }
}
