// ======================================================================================================
//  ARQUIVO: (app Android) Abas/AjustesAba.cs
//  Aba Ajustes: pareamento com o PC, testar conexao (mostra versao e edicao do PC), PCs encontrados na rede, notificacoes, tema do app.
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Dialog;
using Google.Android.Material.MaterialSwitch;
using Google.Android.Material.TextField;
using GameModeHubMobile.Core;
using GameModeHubMobile.Servicos;
using GameModeHubMobile.Ui;

namespace GameModeHubMobile.Abas;

/// <summary>Ajustes: PCs, aparência, trackpad, atalhos fora do app, diagnóstico.</summary>
public class AjustesAba : Aba
{
    private readonly LinearLayout _pcs;
    private readonly TextView _txtFavorito;

    public AjustesAba(MainActivity a) : base(a)
    {
        var (sv, corpo) = Pagina();
        Raiz = sv;
        var c = Prefs.C;

        // ---- PCs ----
        corpo.AddView(U.Rotulo(C, "PCs"));
        _pcs = U.V(C);
        corpo.AddView(U.Cartao(C, _pcs));
        MontarPcs();

        // ---- aparência ----
        corpo.AddView(U.Rotulo(C, "Aparência"));
        var ap = U.V(C);
        ap.AddView(U.Texto(C, "Tema", 14, true));
        var gTema = U.Grupo(C);
        foreach (var (id, nome) in new[] { ("auto", "Automático"), ("claro", "Claro"), ("escuro", "Escuro") })
        {
            var ch = U.Chip(C, nome, null, true); ch.Checkable = true; ch.Checked = c.Tema == id;
            ch.Click += (s, e) => { c.Tema = id; Prefs.Salvar(); Temas.AplicarModoNoturno(); A.Recreate(); };
            gTema.AddView(ch);
        }
        ap.AddView(gTema);
        ap.AddView(U.Texto(C, "Cor de destaque", 14, true));
        var gCor = U.Grupo(C);
        foreach (var (id, nome, hex) in Temas.Cores)
        {
            if (id == "sistema" && !Google.Android.Material.Color.DynamicColors.IsDynamicColorAvailable) continue;
            var ch = U.Chip(C, nome, null, true); ch.Checkable = true; ch.Checked = c.Cor == id;
            if (hex.Length > 0) ch.ChipIconTint = Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.ParseColor(hex));
            if (hex.Length > 0) { ch.ChipIcon = AndroidX.Core.Content.ContextCompat.GetDrawable(C, Resource.Drawable.ic_raio); ch.ChipIconVisible = true; }
            ch.Click += (s, e) => { c.Cor = id; Prefs.Salvar(); A.Recreate(); };
            gCor.AddView(ch);
        }
        ap.AddView(gCor);
        corpo.AddView(U.Cartao(C, ap));

        // ---- trackpad ----
        corpo.AddView(U.Rotulo(C, "Trackpad"));
        var tp = U.V(C);
        var txtSens = U.Texto(C, $"Velocidade do ponteiro: {c.Sensibilidade:0.0}x", 14, true);
        tp.AddView(txtSens);
        var sens = new SeekBar(C) { Max = 35, Progress = (int)Math.Round((c.Sensibilidade - 0.5f) * 10) };
        sens.ProgressChanged += (s, e) => { c.Sensibilidade = 0.5f + e.Progress / 10f; txtSens.Text = $"Velocidade do ponteiro: {c.Sensibilidade:0.0}x"; };
        sens.StopTrackingTouch += (s, e) => Prefs.Salvar();
        tp.AddView(sens);
        var txtRol = U.Texto(C, $"Velocidade da rolagem: {c.VelocidadeRolagem:0.0}x", 14, true);
        tp.AddView(txtRol);
        var rol = new SeekBar(C) { Max = 25, Progress = (int)Math.Round((c.VelocidadeRolagem - 0.5f) * 10) };
        rol.ProgressChanged += (s, e) => { c.VelocidadeRolagem = 0.5f + e.Progress / 10f; txtRol.Text = $"Velocidade da rolagem: {c.VelocidadeRolagem:0.0}x"; };
        rol.StopTrackingTouch += (s, e) => Prefs.Salvar();
        tp.AddView(rol);
        tp.AddView(Chave("Aceleração (movimento rápido vai mais longe)", c.Aceleracao, v => c.Aceleracao = v));
        tp.AddView(Chave("Rolagem natural (o conteúdo segue o dedo)", c.RolagemNatural, v => c.RolagemNatural = v));
        corpo.AddView(U.Cartao(C, tp));

        // ---- controle ----
        corpo.AddView(U.Rotulo(C, "Controle"));
        var ct = U.V(C);
        ct.AddView(Chave("Botões de volume do celular mudam o volume do PC (com o app aberto)", c.VolumeBotoes, v => c.VolumeBotoes = v));
        ct.AddView(Chave("Vibrar ao tocar nos botões", c.Vibrar, v => c.Vibrar = v));
        ct.AddView(Chave("Notificação com controles de mídia e volume", c.Notificacao, v =>
        {
            c.Notificacao = v;
            if (v && Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu) A.RequestPermissions(new[] { Manifest.Permission.PostNotifications }, 7);
            if (!v) Notificacao.Remover(A); else Notificacao.AoMidia(A, null, "", false, true);
        }));
        _txtFavorito = U.Sub(C, "");
        var fav = U.Botao(C, "Modo favorito (bloco rápido e widget)", U.Estilo.Tonal, Resource.Drawable.ic_tv, EscolherFavorito);
        fav.LayoutParameters = U.LP(top: U.Dp(C, 8));
        ct.AddView(fav);
        ct.AddView(_txtFavorito);
        AtualizarFavorito();
        corpo.AddView(U.Cartao(C, ct));

        // ---- fora do app ----
        corpo.AddView(U.Rotulo(C, "Atalhos fora do app"));
        var fa = U.V(C);
        fa.AddView(U.Sub(C,
            "• Blocos rápidos: puxe a barra de notificações, toque no lápis e arraste “Ligar PC” e “Modo favorito”.\n" +
            "• Widget: segure na tela inicial → Widgets → GameModeHub.\n" +
            "• Segure o ícone do app para atalhos (Ligar PC, Trackpad, Restaurar…).\n" +
            "• Tags NFC / Rotinas / Tasker / chegar em casa: use os links abaixo (toque para copiar)."));
        var links = U.Grupo(C);
        foreach (var (rot, url) in new[] { ("Ligar PC", "gamemodehub://ligar"), ("Modo favorito", "gamemodehub://favorito"), ("Restaurar", "gamemodehub://restaurar"), ("Modo TV", "gamemodehub://tv"), ("Trackpad", "gamemodehub://trackpad") })
            links.AddView(U.Chip(C, rot, () =>
            {
                ((ClipboardManager)C.GetSystemService(Context.ClipboardService)).PrimaryClip = ClipData.NewPlainText("link", url);
                A.Avisar("Copiado: " + url);
            }));
        fa.AddView(links);
        fa.AddView(U.Sub(C, "Para uma cena: gamemodehub://cena/Nome-da-cena · para um modo: gamemodehub://modo/id-do-modo"));
        corpo.AddView(U.Cartao(C, fa));

        // ---- diagnóstico ----
        corpo.AddView(U.Rotulo(C, "Diagnóstico"));
        var dg = U.V(C);
        dg.AddView(U.Botao(C, "Testar conexão", U.Estilo.Tonal, 0, Testar));
        dg.AddView(U.Botao(C, "Ver registro de erros", U.Estilo.Tonal, 0, () =>
        {
            var tv = U.Texto(C, Diag.Tudo().Length == 0 ? "Nada registrado." : Diag.Tudo(), 12);
            tv.SetTextIsSelectable(true);
            tv.SetPadding(U.Dp(C, 20), U.Dp(C, 10), U.Dp(C, 20), 0);
            var s = new ScrollView(C); s.AddView(tv);
            new MaterialAlertDialogBuilder(C).SetTitle("Registro").SetView(s)
                .SetPositiveButton("Copiar", (s2, e2) => ((ClipboardManager)C.GetSystemService(Context.ClipboardService)).PrimaryClip = ClipData.NewPlainText("log", Diag.Tudo()))
                .SetNegativeButton("Fechar", (s2, e2) => { }).Show();
        }));
        var versao = C.PackageManager.GetPackageInfo(C.PackageName, 0)?.VersionName ?? "";
        dg.AddView(U.Sub(C, "GameModeHub Mobile " + versao + " · funciona com o GameModeHub Padrão e Lite no PC"));
        corpo.AddView(U.Cartao(C, dg));
    }

    private View Chave(string texto, bool valor, Action<bool> mudar)
    {
        var sw = new MaterialSwitch(C) { Text = texto, Checked = valor };
        sw.SetPadding(0, U.Dp(C, 6), 0, U.Dp(C, 6));
        sw.CheckedChange += (s, e) => { mudar(e.IsChecked); Prefs.Salvar(); U.Toque(sw); };
        return sw;
    }

    public override void AoMostrar() { MontarPcs(); AtualizarFavorito(); }
    public override void AoConexao(Conexao c) { if (Raiz.Visibility == ViewStates.Visible) MontarPcs(); }

    private void MontarPcs()
    {
        _pcs.RemoveAllViews();
        var c = Prefs.C;
        if (c.Pcs.Count == 0) _pcs.AddView(U.Sub(C, "Nenhum PC pareado."));
        foreach (var pc in c.Pcs.ToList())
        {
            var linha = U.H(C);
            linha.SetPadding(0, U.Dp(C, 4), 0, U.Dp(C, 4));
            var info = U.V(C);
            bool ativo = pc.Id == Prefs.PcAtual?.Id;
            info.AddView(U.Texto(C, (ativo ? "● " : "") + pc.Nome, 15, true));
            var est = ativo && Pc != null ? Pc.Estado switch { Conexao.Online => "online", Conexao.Offline => "offline", Conexao.NaoAutorizado => "pareamento removido no PC", _ => "conectando" } : "";
            info.AddView(U.Sub(C, $"{pc.Ip}:{pc.Porta}" + (pc.IpRemoto.Length > 0 ? " · VPN " + pc.IpRemoto : "") + (est.Length > 0 ? " · " + est : "") + (pc.Mac.Length == 0 ? " · sem MAC (não liga pela rede)" : "")));
            linha.AddView(info, U.LP(0, -2, 1));
            linha.AddView(U.Botao(C, "Editar", U.Estilo.Texto, 0, () => Editar(pc)));
            if (!ativo) linha.AddView(U.Botao(C, "Usar", U.Estilo.Tonal, 0, () => { c.PcAtivo = pc.Id; Prefs.Salvar(); A.ConectarPcAtual(); Atalhos.Atualizar(A); MontarPcs(); }));
            _pcs.AddView(linha);
        }
        var add = U.Botao(C, "Adicionar PC", U.Estilo.Cheio, Resource.Drawable.ic_mais, () => Pareamento.Abrir(A));
        add.LayoutParameters = U.LP(top: U.Dp(C, 8));
        _pcs.AddView(add);
    }

    private void Editar(PcInfo pc)
    {
        var corpo = U.V(C, 20);
        TextInputEditText Campo(string dica, string valor)
        {
            var til = new TextInputLayout(C) { Hint = dica };
            var et = new TextInputEditText(til.Context) { Text = valor };
            til.AddView(et); til.LayoutParameters = U.LP(bottom: U.Dp(C, 8));
            corpo.AddView(til); return et;
        }
        var eNome = Campo("Nome", pc.Nome);
        var eIp = Campo("IP na rede de casa", pc.Ip);
        var eRem = Campo("IP fora de casa (Tailscale/ZeroTier, opcional)", pc.IpRemoto);
        var eMac = Campo("MAC (para ligar pela rede)", pc.Mac);
        corpo.AddView(U.Sub(C, "Para usar fora de casa: ligue “Permitir pela VPN” no PC (tela Celular) e instale o Tailscale nos dois aparelhos."));
        new MaterialAlertDialogBuilder(C).SetTitle("Editar PC").SetView(corpo)
            .SetPositiveButton("Salvar", (s, e) =>
            {
                var ip = (eIp.Text ?? "").Trim(); var rem = (eRem.Text ?? "").Trim();
                if (!PcClient.EnderecoPermitido(ip)) { A.Avisar("IP inválido: use o da rede local"); return; }
                if (rem.Length > 0 && !PcClient.EnderecoPermitido(rem)) { A.Avisar("IP da VPN inválido"); return; }
                pc.Nome = string.IsNullOrWhiteSpace(eNome.Text) ? pc.Nome : eNome.Text.Trim();
                pc.Ip = ip; pc.IpRemoto = rem; pc.Mac = (eMac.Text ?? "").Trim().ToUpperInvariant();
                Prefs.Salvar(); A.ConectarPcAtual(); MontarPcs();
            })
            .SetNeutralButton("Remover", (s, e) => A.Confirmar("Remover " + pc.Nome + "?", "Para controlar de novo, será preciso parear outra vez.", "Remover", () =>
            {
                Prefs.C.Pcs.Remove(pc); if (Prefs.C.PcAtivo == pc.Id) Prefs.C.PcAtivo = Prefs.C.Pcs.FirstOrDefault()?.Id ?? "";
                Prefs.Salvar(); A.ConectarPcAtual(); MontarPcs();
            }))
            .SetNegativeButton("Cancelar", (s, e) => { }).Show();
    }

    private void EscolherFavorito()
    {
        var st = Pc?.UltimoStatus ?? default;
        if (st.ValueKind != JsonValueKind.Object || !st.TryGetProperty("modos", out var ms)) { A.Avisar("Conecte ao PC para ver os modos"); return; }
        var modos = ms.EnumerateArray().ToList();
        new MaterialAlertDialogBuilder(C).SetTitle("Modo favorito")
            .SetItems(modos.Select(m => m.GetProperty("nome").GetString()).ToArray(), (s, e) =>
            {
                Prefs.C.ModoFavorito = modos[e.Which].GetProperty("id").GetString();
                Prefs.C.ModoFavoritoNome = modos[e.Which].GetProperty("nome").GetString();
                Prefs.Salvar(); AtualizarFavorito(); Atalhos.Atualizar(A);
            }).Show();
    }

    private void AtualizarFavorito() =>
        _txtFavorito.Text = Prefs.C.ModoFavorito.Length > 0 ? "Atual: " + Prefs.C.ModoFavoritoNome : "Nenhum escolhido ainda";

    private async void Testar()
    {
        var pc = Prefs.PcAtual;
        if (pc == null) { A.Avisar("Nenhum PC"); return; }
        A.Avisar("Testando…");
        bool ping = await PcClient.Ping(pc.Ip, pc.Porta, 3000);
        if (!ping) { A.Avisar($"⚠ {pc.Ip}:{pc.Porta} não respondeu. PC ligado? Mesma Wi-Fi? Firewall liberado?", 7000); return; }
        var r = await (A.Pc?.Get("/status") ?? Task.FromResult(new Resposta()));
        var edicao = r.Texto("edicao");
        var pcInfo = r.Ok && r.Texto("versao").Length > 0 ? $" · PC: GameModeHub {r.Texto("versao")}" + (edicao.Length > 0 ? " " + edicao : "") : "";
        A.Avisar(r.Ok ? "✅ Tudo certo" + pcInfo + (A.Pc.TempoReal ? " · tempo real ativo" : " · tempo real indisponível (usando modo normal)")
                      : r.Status == 401 ? "⚠ O PC não reconhece este celular. Pareie de novo." : "⚠ " + r.Erro, 6000);
    }
}
