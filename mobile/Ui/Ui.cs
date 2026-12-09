// ======================================================================================================
//  ARQUIVO: (app Android) Ui/Ui.cs
//  Ajudantes de interface construida em codigo (classe U): botoes de varios estilos, cartoes, textos, tamanhos em dp.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using Google.Android.Material.Button;
using Google.Android.Material.Card;
using Google.Android.Material.Chip;
using Google.Android.Material.Color;

namespace GameModeHubMobile.Ui;

/// <summary>Peças de interface (Material 3) montadas por código, com o mesmo visual em todas as telas.</summary>
public static class U
{
    public static int Dp(Context c, float dp) => (int)(dp * c.Resources.DisplayMetrics.Density + 0.5f);

    public static int Cor(View v, int attr) => MaterialColors.GetColor(v, attr);
    public static int Cor(Context c, int attr, int padrao = 0) => MaterialColors.GetColor(c, attr, padrao);

    public static LinearLayout.LayoutParams LP(int w = ViewGroup.LayoutParams.MatchParent, int h = ViewGroup.LayoutParams.WrapContent, float peso = 0, int top = 0, int bottom = 0, int left = 0, int right = 0)
        => new LinearLayout.LayoutParams(w, h, peso) { TopMargin = top, BottomMargin = bottom, LeftMargin = left, RightMargin = right };

    public static LinearLayout V(Context c, int padDp = 0)
    {
        var l = new LinearLayout(c) { Orientation = Orientation.Vertical };
        if (padDp > 0) l.SetPadding(Dp(c, padDp), Dp(c, padDp), Dp(c, padDp), Dp(c, padDp));
        return l;
    }

    public static LinearLayout H(Context c, GravityFlags g = GravityFlags.CenterVertical)
    {
        var l = new LinearLayout(c) { Orientation = Orientation.Horizontal };
        l.SetGravity(g);
        return l;
    }

    public static TextView Texto(Context c, string t, float sp = 15, bool negrito = false, int? corAttr = null)
    {
        var tv = new TextView(c) { Text = t };
        tv.SetTextSize(ComplexUnitType.Sp, sp);
        if (negrito) tv.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        tv.SetTextColor(new Android.Graphics.Color(Cor(c, corAttr ?? Resource.Attribute.colorOnSurface)));
        return tv;
    }

    public static TextView Sub(Context c, string t) => Texto(c, t, 13, false, Resource.Attribute.colorOnSurfaceVariant);

    public static TextView Rotulo(Context c, string t)
    {
        var tv = Texto(c, t.ToUpperInvariant(), 12, true, Resource.Attribute.colorPrimary);
        tv.LetterSpacing = 0.06f;
        tv.LayoutParameters = LP(top: Dp(c, 18), bottom: Dp(c, 8), left: Dp(c, 4));
        return tv;
    }

    public static MaterialCardView Cartao(Context c, View conteudo, int padDp = 16)
    {
        var card = new MaterialCardView(c, null, Resource.Attribute.gmhCartao) { Radius = Dp(c, 22) };
        var w = new FrameLayout(c);
        w.SetPadding(Dp(c, padDp), Dp(c, padDp), Dp(c, padDp), Dp(c, padDp));
        w.AddView(conteudo);
        card.AddView(w);
        card.LayoutParameters = LP(bottom: Dp(c, 12));
        return card;
    }

    public enum Estilo { Cheio, Tonal, Contorno, Texto }

    public static MaterialButton Botao(Context c, string t, Estilo e = Estilo.Tonal, int icone = 0, Action clique = null)
    {
        int attr = e switch
        {
            Estilo.Cheio => Resource.Attribute.materialButtonStyle,
            Estilo.Contorno => Resource.Attribute.gmhContorno,
            Estilo.Texto => Resource.Attribute.gmhTexto,
            _ => Resource.Attribute.gmhTonal
        };
        var b = new MaterialButton(c, null, attr) { Text = t };
        b.SetAllCaps(false);
        if (icone != 0) { b.Icon = ContextCompat.GetDrawable(c, icone); b.IconGravity = MaterialButton.IconGravityTextStart; }
        if (clique != null) b.Click += (s, a) => { Toque(b); clique(); };
        return b;
    }

    /// <summary>Botão só com ícone, redondo.</summary>
    public static MaterialButton Icone(Context c, int icone, string descricao, Action clique = null)
    {
        var b = new MaterialButton(c, null, Resource.Attribute.gmhIcone)
        {
            Icon = ContextCompat.GetDrawable(c, icone), ContentDescription = descricao,
            IconGravity = MaterialButton.IconGravityTextStart, IconPadding = 0
        };
        b.SetPadding(Dp(c, 12), Dp(c, 12), Dp(c, 12), Dp(c, 12));
        b.IconSize = Dp(c, 24);
        if (clique != null) b.Click += (s, a) => { Toque(b); clique(); };
        return b;
    }

    public static Chip Chip(Context c, string t, Action clique = null, bool filtro = false)
    {
        var ch = new Chip(c, null, filtro ? Resource.Attribute.gmhChipFiltro : Resource.Attribute.gmhChip) { Text = t };
        if (clique != null) ch.Click += (s, a) => { Toque(ch); clique(); };
        return ch;
    }

    /// <summary>Linha que quebra sozinha (chips, botões pequenos).</summary>
    public static Google.Android.Material.Chip.ChipGroup Grupo(Context c)
    {
        var g = new ChipGroup(c);
        g.ChipSpacingHorizontal = Dp(c, 8);
        return g;
    }

    /// <summary>Grade de N colunas (botões do mesmo tamanho).</summary>
    public static GridLayout Grade(Context c, int colunas)
    {
        var g = new GridLayout(c) { ColumnCount = colunas, UseDefaultMargins = false };
        g.LayoutParameters = LP();
        return g;
    }

    public static void NaGrade(GridLayout g, View v, int marginDp = 4)
    {
        var lp = new GridLayout.LayoutParams(GridLayout.InvokeSpec(GridLayout.Undefined), GridLayout.InvokeSpec(GridLayout.Undefined, 1f))
        { Width = 0, Height = ViewGroup.LayoutParams.WrapContent };
        if (v is MaterialButton mb) Compacto(mb);
        int m = Dp(g.Context, marginDp);
        lp.SetMargins(m, m, m, m);
        g.AddView(v, lp);
    }

    /// <summary>Menos margem lateral dentro do botão (para caber em colunas estreitas sem quebrar a palavra).</summary>
    public static MaterialButton Compacto(MaterialButton b)
    {
        int h = Dp(b.Context, 4);
        b.SetPaddingRelative(h, b.PaddingTop, h, b.PaddingBottom);
        b.SetMaxLines(2);
        return b;
    }

    /// <summary>Retorno tátil curto (ligado em Ajustes).</summary>
    public static void Toque(View v, bool forte = false)
    {
        if (!Core.Prefs.C.Vibrar || v == null) return;
        v.PerformHapticFeedback(forte ? FeedbackConstants.LongPress : FeedbackConstants.VirtualKey);
    }

    /// <summary>"Pisca" o botão para mostrar que o comando foi.</summary>
    public static void Piscar(View v)
    {
        if (v == null) return;
        v.Animate().Alpha(0.45f).SetDuration(90).WithEndAction(new Java.Lang.Runnable(() => v.Animate().Alpha(1f).SetDuration(160).Start())).Start();
    }

    public sealed class Clique : Java.Lang.Object, View.IOnClickListener
    {
        private readonly Action _a;
        public Clique(Action a) { _a = a; }
        public void OnClick(View v) => _a();
    }

    public static GradientDrawable Fundo(int cor, float raioPx)
    {
        var d = new GradientDrawable();
        d.SetColor(cor);
        d.SetCornerRadius(raioPx);
        return d;
    }

    public static Android.Graphics.Color Hex(string hex, Android.Graphics.Color padrao)
    {
        try { return Android.Graphics.Color.ParseColor(hex); } catch { return padrao; }
    }
}
