// ======================================================================================================
//  ARQUIVO: (app Android) Abas/JogosAba.cs
//  Aba Jogos: lista os jogos instalados no PC (Steam/Epic/GOG, rota /jogos) e abre pelo celular (/jogo/abrir).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Card;
using Google.Android.Material.Chip;
using Google.Android.Material.Dialog;
using Google.Android.Material.TextField;
using GameModeHubMobile.Core;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile.Abas;

public class JogoItem { public string Id = "", Nome = "", Loja = "", Capa = ""; }

/// <summary>NOVO: biblioteca de jogos do PC (Steam, Epic, GOG) com capa — abre com um toque. E os "apps rápidos" da versão antiga.</summary>
public class JogosAba : Aba
{
    public static List<JogoItem> Cache { get; private set; } = new();
    private readonly ChipGroup _apps;
    private readonly GridLayout _grade;
    private readonly TextView _info;
    private readonly TextInputEditText _busca;
    private bool _carregou;
    private static readonly HttpClient Imagens = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly ConcurrentDictionary<string, Bitmap> Memoria = new();

    public JogosAba(MainActivity a) : base(a)
    {
        var (sv, corpo) = Pagina();
        Raiz = sv;

        corpo.AddView(U.Rotulo(C, "Apps rápidos"));
        _apps = U.Grupo(C);
        corpo.AddView(U.Cartao(C, _apps));
        MontarApps();

        var cab = U.H(C);
        cab.AddView(U.Rotulo(C, "Jogos instalados no PC"), U.LP(0, -2, 1));
        cab.AddView(U.Icone(C, Resource.Drawable.ic_atualizar, "Atualizar lista", () => _ = Carregar(true)));
        corpo.AddView(cab);
        var til = new TextInputLayout(C, null, Resource.Attribute.textInputOutlinedStyle) { Hint = "Buscar jogo" };
        _busca = new TextInputEditText(til.Context) { InputType = Android.Text.InputTypes.ClassText };
        _busca.SetSingleLine(true);
        til.AddView(_busca);
        til.LayoutParameters = U.LP(bottom: U.Dp(C, 8));
        corpo.AddView(til);
        _busca.AfterTextChanged += (s, e) => Montar();
        _info = U.Sub(C, "Conecte ao PC para ver os jogos.");
        corpo.AddView(_info);
        _grade = U.Grade(C, 2);
        corpo.AddView(_grade);
    }

    public override void AoMostrar() { if (!_carregou && Online) _ = Carregar(false); }
    public override void AoConexao(Conexao c) { if (c == Conexao.Online && !_carregou && Raiz.Visibility == ViewStates.Visible) _ = Carregar(false); }
    public override void AoTrocarPc() { _carregou = false; Cache = new(); A.UI(Montar); }

    private async Task Carregar(bool forcar)
    {
        if (Pc == null) return;
        _carregou = true;
        A.UI(() => _info.Text = "Procurando jogos no PC…");
        var r = await Pc.Get("/jogos" + (forcar ? "?atualizar=1" : ""));
        if (!r.Ok || !r.Json.TryGetProperty("jogos", out var arr)) { _carregou = false; A.UI(() => _info.Text = "⚠ " + r.Erro); return; }
        Cache = arr.EnumerateArray().Select(j => new JogoItem
        {
            Id = j.GetProperty("id").GetString(), Nome = j.GetProperty("nome").GetString(),
            Loja = j.GetProperty("loja").GetString(), Capa = j.GetProperty("capa").GetString()
        }).ToList();
        A.UI(Montar);
    }

    private void Montar()
    {
        _grade.RemoveAllViews();
        var filtro = Voz.SemAcento(_busca.Text ?? "");
        var lista = Cache.Where(j => filtro.Length == 0 || Voz.SemAcento(j.Nome).Contains(filtro)).ToList();
        _info.Text = Cache.Count == 0 ? (_carregou ? "Nenhum jogo da Steam, Epic ou GOG encontrado no PC." : "Conecte ao PC para ver os jogos.")
                   : $"{lista.Count} jogo(s) · toque para abrir no PC";
        foreach (var j in lista.Take(200)) U.NaGrade(_grade, Cartao(j), 4);
    }

    private View Cartao(JogoItem j)
    {
        var card = new MaterialCardView(C, null, Resource.Attribute.gmhCartao) { Radius = U.Dp(C, 16) };
        var v = U.V(C);
        var img = new ImageView(C);
        img.SetScaleType(ImageView.ScaleType.CenterCrop);
        img.SetBackgroundColor(new Android.Graphics.Color(U.Cor(C, Resource.Attribute.colorSurfaceVariant)));
        v.AddView(img, new LinearLayout.LayoutParams(-1, U.Dp(C, 78)));
        var letra = U.Texto(C, j.Nome.Length > 0 ? j.Nome[..1].ToUpper() : "?", 28, true);
        var txt = U.V(C);
        txt.SetPadding(U.Dp(C, 10), U.Dp(C, 8), U.Dp(C, 10), U.Dp(C, 10));
        var nome = U.Texto(C, j.Nome, 13, true); nome.SetMaxLines(2); nome.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        txt.AddView(nome);
        txt.AddView(U.Sub(C, j.Loja));
        v.AddView(txt);
        card.AddView(v);
        card.Click += (s, e) =>
        {
            U.Toque(card);
            A.Confirmar("Abrir " + j.Nome + "?", "O jogo abre no PC pela " + j.Loja + ".", "Jogar",
                () => A.Executar(() => Pc?.Post("/jogo/abrir", new() { ["id"] = j.Id }), "Abrindo " + j.Nome + " no PC 🎮", card));
        };
        if (!string.IsNullOrEmpty(j.Capa)) _ = CarregarCapa(j.Capa, img);
        else
        {
            var f = new FrameLayout(C);
            ((ViewGroup)img.Parent).RemoveView(img);
            f.AddView(img, new FrameLayout.LayoutParams(-1, U.Dp(C, 78)));
            letra.Gravity = GravityFlags.Center;
            f.AddView(letra, new FrameLayout.LayoutParams(-1, U.Dp(C, 78)));
            v.AddView(f, 0);
        }
        return card;
    }

    /// <summary>Capa com cache em memória e em disco (reduzida para não gastar memória).</summary>
    private async Task CarregarCapa(string url, ImageView img)
    {
        try
        {
            if (Memoria.TryGetValue(url, out var bm)) { img.SetImageBitmap(bm); return; }
            var nome = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url))) + ".jpg";
            var arq = System.IO.Path.Combine(C.CacheDir.AbsolutePath, "capas", nome);
            byte[] dados;
            if (File.Exists(arq)) dados = await File.ReadAllBytesAsync(arq);
            else
            {
                dados = await Imagens.GetByteArrayAsync(url);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(arq));
                await File.WriteAllBytesAsync(arq, dados);
            }
            var b = await Task.Run(() => BitmapFactory.DecodeByteArray(dados, 0, dados.Length, new BitmapFactory.Options { InSampleSize = 2 }));
            if (b == null) return;
            if (Memoria.Count < 120) Memoria[url] = b;
            img.SetImageBitmap(b);
        }
        catch (Exception ex) { Diag.Log("Capa: " + ex.Message); }
    }

    // ================= APPS RÁPIDOS =================
    private void MontarApps()
    {
        _apps.RemoveAllViews();
        foreach (var app in Prefs.C.Apps.ToList())
        {
            var ch = U.Chip(C, app.Nome, () => A.Executar(() => Pc?.Get("/janela/focar?exe=" + Uri.EscapeDataString(app.Exe)), app.Nome + " no PC"));
            // MELHORIA: segurar o atalho exclui (o botão "Remover" separado saiu)
            ch.LongClick += (s, e) => A.Confirmar("Tirar " + app.Nome + "?", "O atalho some só do celular.", "Tirar", () => { Prefs.C.Apps.Remove(app); Prefs.Salvar(); MontarApps(); });
            _apps.AddView(ch);
        }
        _apps.AddView(U.Chip(C, "＋ Adicionar", Adicionar));
        _apps.AddView(U.Sub(C, "Toque: traz para a frente (ou abre, se estiver fechado) · segure: tirar"));
    }

    private async void Adicionar()
    {
        var opcoes = new List<(string nome, string exe)>();
        if (Pc != null)
        {
            var r = await Pc.Get("/apps");
            if (r.Ok && r.Json.TryGetProperty("apps", out var arr))
                foreach (var x in arr.EnumerateArray())
                {
                    var exe = x.GetProperty("exe").GetString();
                    if (!opcoes.Any(o => o.exe == exe)) opcoes.Add((exe, exe));
                }
        }
        var nomes = opcoes.Select(o => "🪟 " + o.nome).Append("✏ Digitar o nome do programa").ToArray();
        new MaterialAlertDialogBuilder(C).SetTitle("Adicionar app rápido")
            .SetItems(nomes, (s, e) =>
            {
                if (e.Which < opcoes.Count) Salvar(opcoes[e.Which].nome, opcoes[e.Which].exe);
                else Digitar();
            }).Show();
    }

    private void Digitar()
    {
        var corpo = U.V(C, 20);
        var tn = new TextInputLayout(C) { Hint = "Nome (ex.: Discord)" }; var en = new TextInputEditText(tn.Context); tn.AddView(en); corpo.AddView(tn);
        var te = new TextInputLayout(C) { Hint = "Programa no PC (ex.: Discord, spotify, chrome)" }; var ee = new TextInputEditText(te.Context); te.AddView(ee); corpo.AddView(te);
        new MaterialAlertDialogBuilder(C).SetTitle("Novo app rápido").SetView(corpo)
            .SetPositiveButton("Adicionar", (s, e) => { if (!string.IsNullOrWhiteSpace(ee.Text)) Salvar(string.IsNullOrWhiteSpace(en.Text) ? ee.Text : en.Text, ee.Text); })
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }

    private void Salvar(string nome, string exe)
    {
        Prefs.C.Apps.Add(new AppRapido { Nome = nome.Trim(), Exe = exe.Trim() });
        Prefs.Salvar(); MontarApps();
    }
}
