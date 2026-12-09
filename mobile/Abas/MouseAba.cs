// ======================================================================================================
//  ARQUIVO: (app Android) Abas/MouseAba.cs
//  Aba Mouse: trackpad (TrackpadView), giro do celular como mouse (GiroMouse), cliques, rolagem e zoom, enviados as rotas /mouse/*.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using Android.Content;
using Android.Graphics;
using Android.Hardware;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Button;
using Google.Android.Material.Chip;
using GameModeHubMobile.Core;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile.Abas;

/// <summary>Mouse: trackpad com gestos, botões físicos, giroscópio (mouse no ar) e prévia da tela do PC (toque direto na tela).</summary>
public class MouseAba : Aba
{
    private readonly TrackpadView _pad;
    private readonly ImageView _tela;
    private readonly FrameLayout _area;
    private readonly Chip _chipGiro, _chipTela;
    private GiroMouse _giro;
    private CancellationTokenSource _loopTela;

    public MouseAba(MainActivity a) : base(a)
    {
        var raiz = U.V(C);
        raiz.SetPadding(U.Dp(C, 14), U.Dp(C, 4), U.Dp(C, 14), U.Dp(C, 10));
        Raiz = raiz;

        var chips = U.Grupo(C);
        _chipGiro = U.Chip(C, "Mouse no ar (giroscópio)", null, true); _chipGiro.Checkable = true;
        _chipTela = U.Chip(C, "Ver a tela do PC", null, true); _chipTela.Checkable = true;
        chips.AddView(_chipGiro); chips.AddView(_chipTela);
        raiz.AddView(chips);

        _area = new FrameLayout(C);
        _pad = new TrackpadView(C, () => A.Pc);
        _pad.Background = U.Fundo(U.Cor(C, Resource.Attribute.colorSurfaceContainerHigh), U.Dp(C, 24));
        _area.AddView(_pad, new FrameLayout.LayoutParams(-1, -1));
        var dica = U.Sub(C,
            "1 dedo: mover · toque: clique\n" +
            "Segurar e arrastar: arrastar janelas/arquivos\n" +
            "2 dedos: rolar · toque com 2: clique direito · pinça: zoom\n" +
            "3 dedos: ▲ visão de tarefas · ▼ área de trabalho · ◀ ▶ trocar janela · toque: botão do meio");
        dica.Gravity = GravityFlags.Center;
        dica.Alpha = 0.7f;
        dica.Clickable = false; dica.Focusable = false;
        _area.AddView(dica, new FrameLayout.LayoutParams(-1, -2, GravityFlags.Center) { LeftMargin = U.Dp(C, 20), RightMargin = U.Dp(C, 20) });
        _tela = new ImageView(C) { Visibility = ViewStates.Gone };
        _tela.SetScaleType(ImageView.ScaleType.FitCenter);
        _tela.SetBackgroundColor(Android.Graphics.Color.Black);
        _area.AddView(_tela, new FrameLayout.LayoutParams(-1, -1));
        raiz.AddView(_area, U.LP(-1, 0, 1, top: U.Dp(C, 6)));

        // botões físicos: segurar = arrastar
        var botoes = U.H(C);
        botoes.LayoutParameters = U.LP(top: U.Dp(C, 10));
        botoes.AddView(BotaoFisico("Esquerdo", "left"), U.LP(0, U.Dp(C, 64), 2, right: U.Dp(C, 4)));
        botoes.AddView(BotaoFisico("Meio", "middle"), U.LP(0, U.Dp(C, 64), 1, left: U.Dp(C, 4), right: U.Dp(C, 4)));
        botoes.AddView(BotaoFisico("Direito", "right"), U.LP(0, U.Dp(C, 64), 2, left: U.Dp(C, 4)));
        raiz.AddView(botoes);

        _chipGiro.CheckedChange += (s, e) => { if (e.IsChecked) LigarGiro(); else DesligarGiro(); };
        _chipTela.CheckedChange += (s, e) => { if (e.IsChecked) LigarTela(); else DesligarTela(); };
        ConfigurarToqueTela();
    }

    private MaterialButton BotaoFisico(string nome, string btn)
    {
        var b = U.Botao(C, nome, U.Estilo.Tonal);
        b.CornerRadius = U.Dp(C, 18);
        U.Compacto(b);
        b.Touch += (s, e) =>
        {
            if (e.Event.Action == MotionEventActions.Down) { U.Toque(b); A.Pc?.Comando("d " + btn); b.Pressed = true; }
            else if (e.Event.Action == MotionEventActions.Up || e.Event.Action == MotionEventActions.Cancel) { A.Pc?.Comando("u " + btn); b.Pressed = false; }
            e.Handled = true;
        };
        return b;
    }

    public override void AoMostrar() { if (_chipTela.Checked) LigarTela(); if (_chipGiro.Checked) LigarGiro(); }
    public override void AoEsconder() { DesligarTela(); DesligarGiro(); }

    // ---- giroscópio ----
    private void LigarGiro()
    {
        var sm = (SensorManager)C.GetSystemService(Context.SensorService);
        var sensor = sm?.GetDefaultSensor(SensorType.Gyroscope);
        if (sensor == null) { A.Avisar("Este celular não tem giroscópio"); _chipGiro.Checked = false; return; }
        _giro ??= new GiroMouse(() => A.Pc);
        sm.RegisterListener(_giro, sensor, SensorDelay.Game);
        A.Avisar("Aponte o celular como um controle remoto. Toque no trackpad para clicar.");
    }

    private void DesligarGiro()
    {
        if (_giro == null) return;
        ((SensorManager)C.GetSystemService(Context.SensorService))?.UnregisterListener(_giro);
    }

    // ---- prévia da tela ----
    private void LigarTela()
    {
        _tela.Visibility = ViewStates.Visible;
        _loopTela?.Cancel();
        _loopTela = new CancellationTokenSource();
        var ct = _loopTela.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                var pc = A.Pc;
                if (pc != null && pc.Estado == Conexao.Online)
                {
                    var b = await pc.Bytes("/tela.jpg?w=1024&q=50", 4000);
                    if (b != null && !ct.IsCancellationRequested)
                    {
                        var bmp = BitmapFactory.DecodeByteArray(b, 0, b.Length);
                        A.UI(() => { if (!ct.IsCancellationRequested) _tela.SetImageBitmap(bmp); });
                    }
                }
                try { await Task.Delay(500, ct); } catch { break; }
            }
        });
        A.Avisar("Toque na imagem para clicar ali no PC · segure para clique direito");
    }

    private void DesligarTela()
    {
        _loopTela?.Cancel();
        _tela.Visibility = ViewStates.Gone;
    }

    /// <summary>Converte o toque na imagem (com bordas pretas do "encaixar") para a posição na tela do PC (0 a 1).</summary>
    private bool PosicaoNaTela(float x, float y, out double px, out double py)
    {
        px = py = 0;
        var d = _tela.Drawable;
        if (d == null) return false;
        float iw = d.IntrinsicWidth, ih = d.IntrinsicHeight, vw = _tela.Width, vh = _tela.Height;
        float esc = Math.Min(vw / iw, vh / ih);
        float ox = (vw - iw * esc) / 2, oy = (vh - ih * esc) / 2;
        px = (x - ox) / (iw * esc); py = (y - oy) / (ih * esc);
        return px >= 0 && px <= 1 && py >= 0 && py <= 1;
    }

    private void ConfigurarToqueTela()
    {
        var h = new Handler(Looper.MainLooper);
        float dx = 0, dy = 0; bool longo = false;
        var segurar = new Java.Lang.Runnable(() =>
        {
            longo = true;
            if (PosicaoNaTela(dx, dy, out var px, out var py))
            {
                U.Toque(_tela, true);
                A.Pc?.Comando(FormattableString.Invariant($"a {px:0.0000} {py:0.0000}"));
                A.Pc?.Comando("c right");
            }
        });
        _tela.Touch += (s, e) =>
        {
            var ev = e.Event;
            switch (ev.ActionMasked)
            {
                case MotionEventActions.Down: dx = ev.GetX(); dy = ev.GetY(); longo = false; h.PostDelayed(segurar, 550); break;
                case MotionEventActions.Move: if (Math.Abs(ev.GetX() - dx) > 25 || Math.Abs(ev.GetY() - dy) > 25) h.RemoveCallbacks(segurar); break;
                case MotionEventActions.Up:
                    h.RemoveCallbacks(segurar);
                    if (!longo && PosicaoNaTela(ev.GetX(), ev.GetY(), out var px, out var py))
                    {
                        U.Toque(_tela);
                        A.Pc?.Comando(FormattableString.Invariant($"a {px:0.0000} {py:0.0000}"));
                        A.Pc?.Comando("c left");
                    }
                    break;
                case MotionEventActions.Cancel: h.RemoveCallbacks(segurar); break;
            }
            e.Handled = true;
        };
    }
}

/// <summary>Mouse no ar: a rotação do celular move o cursor (bom para apresentações/TV).</summary>
public class GiroMouse : Java.Lang.Object, ISensorEventListener
{
    private readonly Func<PcClient> _pc;
    public GiroMouse(Func<PcClient> pc) { _pc = pc; }
    public void OnAccuracyChanged(Sensor sensor, [GeneratedEnum] SensorStatus accuracy) { }
    public void OnSensorChanged(SensorEvent e)
    {
        float k = 18f * Prefs.C.Sensibilidade;
        float rx = e.Values[0], rz = e.Values[2];
        if (Math.Abs(rx) < 0.02f) rx = 0;
        if (Math.Abs(rz) < 0.02f) rz = 0;
        if (rx != 0 || rz != 0) _pc()?.Mover(-rz * k, -rx * k);
    }
}

/// <summary>
/// Trackpad estilo notebook.
/// CORREÇÃO: o texto antigo dizia "2 dedos = clique direito" mas o código usava "toque na metade direita". Agora é de verdade 2 dedos.
/// MELHORIA: aceleração do ponteiro, sensibilidade ajustável, rolagem horizontal, arrastar, gestos de 3 dedos, clique do meio.
/// </summary>
public class TrackpadView : View
{
    private readonly Func<PcClient> _pc;
    private readonly Handler _h = new(Looper.MainLooper);
    private readonly Java.Lang.Runnable _segurar;
    private float _ux, _uy;              // último ponto (1 dedo) ou centro (2+ dedos)
    private float _ix, _iy;              // ponto inicial
    private long _t0, _tUlt;
    private int _maxDedos;
    private bool _moveu, _arrastando;
    private float _distIni, _acumScrollY, _acumScrollX, _acumZoom, _acum3x, _acum3y;
    private bool _gesto3Feito, _modoZoom;
    private readonly float _slop;

    public TrackpadView(Context c, Func<PcClient> pc) : base(c)
    {
        _pc = pc;
        _slop = ViewConfiguration.Get(c).ScaledTouchSlop;
        _segurar = new Java.Lang.Runnable(() =>
        {
            if (_maxDedos == 1 && !_moveu) { _arrastando = true; U.Toque(this, true); _pc()?.Comando("d left"); }
        });
    }

    private static (float x, float y) Centro(MotionEvent e)
    {
        float x = 0, y = 0; int n = e.PointerCount;
        for (int i = 0; i < n; i++) { x += e.GetX(i); y += e.GetY(i); }
        return (x / n, y / n);
    }

    private static float Distancia(MotionEvent e) =>
        e.PointerCount < 2 ? 0 : (float)Math.Sqrt(Math.Pow(e.GetX(0) - e.GetX(1), 2) + Math.Pow(e.GetY(0) - e.GetY(1), 2));

    public override bool OnTouchEvent(MotionEvent e)
    {
        var pc = _pc();
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _ux = _ix = e.GetX(); _uy = _iy = e.GetY();
                _t0 = _tUlt = e.EventTime; _maxDedos = 1; _moveu = false; _arrastando = false;
                _acumScrollX = _acumScrollY = _acumZoom = _acum3x = _acum3y = 0; _gesto3Feito = false; _modoZoom = false;
                _h.PostDelayed(_segurar, 450);
                return true;

            case MotionEventActions.PointerDown:
                _maxDedos = Math.Max(_maxDedos, e.PointerCount);
                (_ux, _uy) = Centro(e);
                _distIni = Distancia(e);
                _h.RemoveCallbacks(_segurar);
                return true;

            case MotionEventActions.PointerUp:
                // recalcula o centro sem o dedo que saiu na próxima movimentação
                _ux = float.NaN;
                return true;

            case MotionEventActions.Move:
            {
                var (cx, cy) = e.PointerCount == 1 ? (e.GetX(), e.GetY()) : Centro(e);
                if (float.IsNaN(_ux)) { _ux = cx; _uy = cy; _distIni = Distancia(e); return true; }
                float dx = cx - _ux, dy = cy - _uy;
                long dt = Math.Max(1, e.EventTime - _tUlt);
                _ux = cx; _uy = cy; _tUlt = e.EventTime;
                if (!_moveu && (Math.Abs(e.GetX() - _ix) > _slop || Math.Abs(e.GetY() - _iy) > _slop || e.PointerCount > 1 && (Math.Abs(dx) + Math.Abs(dy)) > 2)) { _moveu = true; if (!_arrastando) _h.RemoveCallbacks(_segurar); }

                if (e.PointerCount == 1 && _maxDedos == 1)
                {
                    float sens = Prefs.C.Sensibilidade;
                    float fator = sens;
                    if (Prefs.C.Aceleracao)
                    {
                        float vel = (float)Math.Sqrt(dx * dx + dy * dy) / dt;        // px por ms
                        fator *= Math.Clamp(0.6f + vel * 0.9f, 0.6f, 3.2f);
                    }
                    pc?.Mover(dx * fator, dy * fator);
                }
                else if (e.PointerCount == 2)
                {
                    float dist = Distancia(e);
                    float dz = dist - _distIni;
                    if (!_modoZoom && Math.Abs(dz) > 90 && Math.Abs(dz) > Math.Abs(cy - _iy) * 1.5f) _modoZoom = true;
                    if (_modoZoom)
                    {
                        _acumZoom += dz; _distIni = dist;
                        while (Math.Abs(_acumZoom) >= 70) { int s = Math.Sign(_acumZoom); pc?.Comando("z " + s); _acumZoom -= s * 70; }
                    }
                    else
                    {
                        float passo = 38f / Math.Max(0.3f, Prefs.C.VelocidadeRolagem);
                        float sinal = Prefs.C.RolagemNatural ? 1 : -1;
                        _acumScrollY += dy; _acumScrollX += dx;
                        // natural = o conteúdo segue o dedo (como na tela do celular)
                        while (Math.Abs(_acumScrollY) >= passo) { int s = Math.Sign(_acumScrollY); pc?.Comando("s " + (int)(s * sinal)); _acumScrollY -= s * passo; }
                        while (Math.Abs(_acumScrollX) >= passo * 1.4f) { int s = Math.Sign(_acumScrollX); pc?.Comando("h " + (int)(-s * sinal)); _acumScrollX -= s * passo * 1.4f; }
                    }
                }
                else if (e.PointerCount >= 3 && !_gesto3Feito)
                {
                    _acum3x += dx; _acum3y += dy;
                    float lim = 110;
                    string g = null;
                    if (_acum3y < -lim) g = "k wintab";
                    else if (_acum3y > lim) g = "k desktop";
                    else if (_acum3x < -lim) g = "k janelaanterior";
                    else if (_acum3x > lim) g = "k proximajanela";
                    if (g != null) { _gesto3Feito = true; U.Toque(this, true); pc?.Comando(g); }
                }
                return true;
            }

            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                _h.RemoveCallbacks(_segurar);
                if (_arrastando) { pc?.Comando("u left"); _arrastando = false; return true; }
                if (e.ActionMasked == MotionEventActions.Up && !_moveu && e.EventTime - _t0 < 260)
                {
                    U.Toque(this);
                    pc?.Comando(_maxDedos >= 3 ? "c middle" : _maxDedos == 2 ? "c right" : "c left");
                }
                return true;
        }
        return base.OnTouchEvent(e);
    }
}
