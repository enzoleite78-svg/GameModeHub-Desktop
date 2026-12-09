// ======================================================================================================
//  ARQUIVO: (app Android) Abas/TecladoAba.cs
//  Aba Teclado: digitar no PC, teclas especiais, atalhos e area de transferencia (/teclado, /clipboard).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using Android.Content;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Google.Android.Material.Button;
using Google.Android.Material.Chip;
using Google.Android.Material.MaterialSwitch;
using Google.Android.Material.TextField;
using GameModeHubMobile.Core;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile.Abas;

/// <summary>
/// Teclado: texto com Enter de verdade, modo "ao vivo", histórico, teclas especiais, F1–F12,
/// Ctrl/Alt/Shift/Win "pegajosos", atalhos prontos e área de transferência.
/// CORREÇÃO: o campo antigo apagava a cada letra e não tinha como mandar Enter.
/// </summary>
public class TecladoAba : Aba
{
    private readonly TextInputEditText _campo;
    private readonly ChipGroup _historico;
    private readonly Dictionary<string, MaterialButton> _mods = new();
    private string _anterior = "";
    private bool _ignorar;

    public TecladoAba(MainActivity a) : base(a)
    {
        var (sv, corpo) = Pagina();
        Raiz = sv;

        // ---- digitar ----
        var dig = U.V(C);
        var til = new TextInputLayout(C, null, Resource.Attribute.textInputOutlinedStyle) { Hint = "Escreva aqui e toque em Enviar" };
        _campo = new TextInputEditText(til.Context) { ImeOptions = ImeAction.Send };
        _campo.InputType = InputTypes.ClassText | InputTypes.TextFlagMultiLine | InputTypes.TextFlagCapSentences;
        _campo.SetMaxLines(4);
        til.AddView(_campo);
        til.EndIconMode = TextInputLayout.EndIconCustom;
        til.EndIconDrawable = AndroidX.Core.Content.ContextCompat.GetDrawable(C, Resource.Drawable.ic_mic);
        til.EndIconContentDescription = "Ditar por voz";
        til.SetEndIconOnClickListener(new U.Clique(() => A.Ouvir("Fale o texto para digitar no PC", t => { Enviar(t); })));
        dig.AddView(til);
        _campo.EditorAction += (s, e) => { if (e.ActionId == ImeAction.Send) { EnviarCampo(); e.Handled = true; } };
        _campo.AfterTextChanged += (s, e) => AoMudarTexto();

        var linha = U.H(C);
        linha.LayoutParameters = U.LP(top: U.Dp(C, 8));
        var sw = new MaterialSwitch(C) { Text = "Ao vivo", Checked = Prefs.C.DigitarAoVivo };
        sw.CheckedChange += (s, e) => { Prefs.C.DigitarAoVivo = e.IsChecked; Prefs.Salvar(); _anterior = _campo.Text ?? ""; A.Avisar(e.IsChecked ? "Cada letra vai direto para o PC" : "O texto vai quando tocar em Enviar"); };
        linha.AddView(sw, U.LP(0, -2, 1));
        var swEnter = new MaterialSwitch(C) { Text = "Enter no fim", Checked = Prefs.C.EnterAoEnviar };
        swEnter.CheckedChange += (s, e) => { Prefs.C.EnterAoEnviar = e.IsChecked; Prefs.Salvar(); };
        linha.AddView(swEnter, U.LP(0, -2, 1));
        dig.AddView(linha);
        var env = U.Botao(C, "Enviar", U.Estilo.Cheio, 0, EnviarCampo);
        env.LayoutParameters = U.LP(top: U.Dp(C, 6));
        dig.AddView(env);
        corpo.AddView(U.Cartao(C, dig));

        corpo.AddView(U.Rotulo(C, "Enviados recentemente"));
        _historico = U.Grupo(C);
        corpo.AddView(U.Cartao(C, _historico));
        MontarHistorico();

        // ---- modificadores ----
        corpo.AddView(U.Rotulo(C, "Modificadores (valem para a próxima tecla)"));
        var mods = U.Grade(C, 4);
        foreach (var m in new[] { "ctrl", "alt", "shift", "win" })
        {
            var b = U.Botao(C, m == "win" ? "Win" : char.ToUpper(m[0]) + m[1..], U.Estilo.Contorno);
            b.Checkable = true;
            b.Click += (s, e) => U.Toque(b);
            _mods[m] = b;
            U.NaGrade(mods, b, 3);
        }
        corpo.AddView(U.Cartao(C, mods, 10));

        // ---- teclas ----
        corpo.AddView(U.Rotulo(C, "Teclas"));
        var teclas = U.Grade(C, 4);
        foreach (var (rot, nome) in new[] {
            ("Esc", "esc"), ("Tab", "tab"), ("⌫", "backspace"), ("Enter", "enter"),
            ("Home", "home"), ("▲", "up"), ("End", "end"), ("Del", "delete"),
            ("◀", "left"), ("▼", "down"), ("▶", "right"), ("Espaço", "space"),
            ("PgUp", "pgup"), ("PgDn", "pgdn"), ("Win", "win"), ("PrtSc", "printscreen") })
            U.NaGrade(teclas, BotaoTecla(rot, nome), 3);
        corpo.AddView(U.Cartao(C, teclas, 10));

        var fs = new HorizontalScrollView(C) { HorizontalScrollBarEnabled = false };
        var lf = U.H(C);
        for (int i = 1; i <= 12; i++) { var b = BotaoTecla("F" + i, "f" + i); lf.AddView(b, U.LP(-2, -2, right: U.Dp(C, 6))); }
        fs.AddView(lf);
        corpo.AddView(U.Cartao(C, fs, 10));

        // ---- atalhos ----
        corpo.AddView(U.Rotulo(C, "Atalhos prontos"));
        var at = U.Grupo(C);
        foreach (var (rot, cmd) in new[] {
            ("Copiar", "copiar"), ("Colar", "colar"), ("Recortar", "recortar"), ("Desfazer", "desfazer"), ("Selecionar tudo", "tudo"),
            ("Área de trabalho (Win+D)", "desktop"), ("Visão de tarefas", "wintab"), ("Alt + Tab", "alttab"), ("Explorador", "explorer"),
            ("Game Bar", "gamebar"), ("Gerenciador de tarefas", "taskmgr") })
            at.AddView(U.Chip(C, rot, () => { Pc?.Comando("k " + cmd); U.Piscar(at); }));
        at.AddView(U.Chip(C, "Alt + F4 (fechar janela)", () => A.Confirmar("Fechar a janela em foco?", "Envia Alt + F4 para o PC.", "Fechar", () => Pc?.Comando("k altf4"))));
        corpo.AddView(U.Cartao(C, at));

        // ---- área de transferência ----
        corpo.AddView(U.Rotulo(C, "Área de transferência"));
        var clip = U.V(C);
        clip.AddView(U.Botao(C, "Mandar o que copiei no celular para o PC", U.Estilo.Tonal, 0, () => MandarClipboard(false)));
        clip.AddView(U.Botao(C, "Abrir no PC o link que copiei", U.Estilo.Tonal, 0, () => MandarClipboard(true)));
        clip.AddView(U.Botao(C, "Trazer o texto copiado no PC", U.Estilo.Tonal, 0, TrazerClipboard));
        clip.AddView(U.Sub(C, "Dica: em qualquer app, use “Compartilhar → Enviar para o PC” para mandar links, textos, fotos e arquivos."));
        corpo.AddView(U.Cartao(C, clip));
    }

    private MaterialButton BotaoTecla(string rotulo, string nome)
    {
        var b = U.Botao(C, rotulo, U.Estilo.Tonal);
        b.SetMinWidth(U.Dp(C, 56));
        U.Compacto(b);
        b.Click += (s, e) => { U.Toque(b); Tecla(nome); };
        return b;
    }

    /// <summary>Manda a tecla com os modificadores marcados e depois solta os modificadores (são "pegajosos").</summary>
    private void Tecla(string nome)
    {
        var ativos = _mods.Where(kv => kv.Value.Checked).Select(kv => kv.Key).ToList();
        Pc?.Comando("k " + nome + (ativos.Count > 0 ? " " + string.Join(",", ativos) : ""));
        foreach (var b in _mods.Values) b.Checked = false;
    }

    private void EnviarCampo()
    {
        var t = _campo.Text ?? "";
        if (Prefs.C.DigitarAoVivo)
        {
            if (Prefs.C.EnterAoEnviar || t.Length == 0) Pc?.Comando("k enter");
            Limpar();
            return;
        }
        if (t.Length == 0) { Pc?.Comando("k enter"); return; }
        Enviar(t);
        Limpar();
    }

    private void Enviar(string t)
    {
        if (Pc == null) { A.Avisar("Sem PC conectado"); return; }
        Pc.Comando("t " + t.Replace("\n", " "));
        if (Prefs.C.EnterAoEnviar) Pc.Comando("k enter");
        var h = Prefs.C.Historico;
        h.Remove(t); h.Insert(0, t);
        while (h.Count > 12) h.RemoveAt(h.Count - 1);
        Prefs.Salvar();
        MontarHistorico();
        U.Toque(_campo);
    }

    private void Limpar() { _ignorar = true; _campo.Text = ""; _anterior = ""; _ignorar = false; }

    /// <summary>Modo ao vivo: manda só a diferença (letras novas ou backspaces).</summary>
    private void AoMudarTexto()
    {
        if (_ignorar || !Prefs.C.DigitarAoVivo) return;
        var novo = _campo.Text ?? "";
        int comum = 0;
        while (comum < novo.Length && comum < _anterior.Length && novo[comum] == _anterior[comum]) comum++;
        for (int i = 0; i < _anterior.Length - comum; i++) Pc?.Comando("k backspace");
        if (novo.Length > comum) Pc?.Comando("t " + novo.Substring(comum));
        _anterior = novo;
    }

    private void MontarHistorico()
    {
        _historico.RemoveAllViews();
        if (Prefs.C.Historico.Count == 0) { _historico.AddView(U.Sub(C, "O que você enviar aparece aqui para mandar de novo.")); return; }
        foreach (var t in Prefs.C.Historico)
        {
            var ch = U.Chip(C, t.Length > 28 ? t[..27] + "…" : t, () => Enviar(t));
            ch.LongClick += (s, e) => { Prefs.C.Historico.Remove(t); Prefs.Salvar(); MontarHistorico(); };
            _historico.AddView(ch);
        }
    }

    private void MandarClipboard(bool abrir)
    {
        var cm = (Android.Content.ClipboardManager)C.GetSystemService(Context.ClipboardService);
        var texto = cm?.PrimaryClip?.ItemCount > 0 ? cm.PrimaryClip.GetItemAt(0).CoerceToText(C)?.ToString() : null;
        if (string.IsNullOrWhiteSpace(texto)) { A.Avisar("Não há texto copiado no celular"); return; }
        A.Executar(() => Pc?.Post("/clipboard", new() { ["texto"] = texto, ["abrir"] = abrir ? "1" : "0" }), abrir ? "Link aberto no PC" : "Copiado no PC — use Ctrl+V lá");
    }

    private async void TrazerClipboard()
    {
        if (Pc == null) return;
        var r = await Pc.Get("/clipboard");
        var t = r.Texto("texto");
        if (!r.Ok || string.IsNullOrEmpty(t)) { A.Avisar(r.Ok ? "Não há texto copiado no PC" : "⚠ " + r.Erro); return; }
        var cm = (Android.Content.ClipboardManager)C.GetSystemService(Context.ClipboardService);
        cm.PrimaryClip = ClipData.NewPlainText("PC", t);
        A.Avisar("Copiado do PC: " + (t.Length > 40 ? t[..39] + "…" : t));
    }
}
