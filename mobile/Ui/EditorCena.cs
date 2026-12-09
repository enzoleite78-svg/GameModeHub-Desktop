// ======================================================================================================
//  ARQUIVO: (app Android) Ui/EditorCena.cs
//  Editor de cenas (criar/editar passos).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Text.Json;
using Android.Text;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Dialog;
using Google.Android.Material.TextField;
using GameModeHubMobile.Core;

namespace GameModeHubMobile.Ui;

/// <summary>Criar/editar uma cena: nome, ícone e a lista de passos.</summary>
public static class EditorCena
{
    public static void Abrir(MainActivity a, Cena original, Action aoSalvar)
    {
        var cena = original == null ? new Cena { Nome = "", Icone = "⭐" } : JsonSerializer.Deserialize<Cena>(JsonSerializer.Serialize(original));
        var corpo = U.V(a, 20);
        var linha = U.H(a);
        var tilI = new TextInputLayout(a) { Hint = "Ícone" };
        var eIcone = new TextInputEditText(tilI.Context) { Text = cena.Icone };
        eIcone.SetFilters(new IInputFilter[] { new InputFilterLengthFilter(4) });
        tilI.AddView(eIcone);
        linha.AddView(tilI, U.LP(U.Dp(a, 72), -2, right: U.Dp(a, 8)));
        var tilN = new TextInputLayout(a) { Hint = "Nome (ex.: Filme)" };
        var eNome = new TextInputEditText(tilN.Context) { Text = cena.Nome };
        tilN.AddView(eNome);
        linha.AddView(tilN, U.LP(0, -2, 1));
        corpo.AddView(linha);
        corpo.AddView(U.Rotulo(a, "Passos (rodam em ordem)"));
        var lista = U.V(a);
        corpo.AddView(lista);

        void Montar()
        {
            lista.RemoveAllViews();
            if (cena.Passos.Count == 0) lista.AddView(U.Sub(a, "Nenhum passo ainda."));
            for (int i = 0; i < cena.Passos.Count; i++)
            {
                int idx = i;
                var l = U.H(a);
                l.AddView(U.Texto(a, $"{i + 1}.  {cena.Passos[i].Rotulo}", 14), U.LP(0, -2, 1));
                l.AddView(U.Botao(a, "✕", U.Estilo.Texto, 0, () => { cena.Passos.RemoveAt(idx); Montar(); }));
                lista.AddView(l);
            }
        }
        Montar();
        corpo.AddView(U.Botao(a, "＋ Adicionar passo", U.Estilo.Tonal, 0, () => NovoPasso(a, p => { cena.Passos.Add(p); Montar(); })));

        var sv = new ScrollView(a); sv.AddView(corpo);
        var b = new MaterialAlertDialogBuilder(a).SetTitle(original == null ? "Nova cena" : "Editar cena").SetView(sv)
            .SetPositiveButton("Salvar", (s, e) =>
            {
                cena.Nome = string.IsNullOrWhiteSpace(eNome.Text) ? "Cena" : eNome.Text.Trim();
                cena.Icone = string.IsNullOrWhiteSpace(eIcone.Text) ? "⭐" : eIcone.Text.Trim();
                var lst = Prefs.C.Cenas;
                int pos = original == null ? -1 : lst.FindIndex(c => c.Id == original.Id);
                if (pos >= 0) lst[pos] = cena; else lst.Add(cena);
                Prefs.Salvar(); aoSalvar?.Invoke();
                a.Avisar("Cena salva");
            })
            .SetNegativeButton("Cancelar", (s, e) => { });
        if (original != null)
            b.SetNeutralButton("Excluir", (s, e) => { Prefs.C.Cenas.RemoveAll(c => c.Id == original.Id); Prefs.Salvar(); aoSalvar?.Invoke(); a.Avisar("Cena excluída"); });
        b.Show();
    }

    private static void NovoPasso(MainActivity a, Action<Passo> pronto)
    {
        new MaterialAlertDialogBuilder(a).SetTitle("Tipo de passo")
            .SetItems(Cenas.Tipos.Select(t => t.nome).ToArray(), (s, e) =>
            {
                var tipo = Cenas.Tipos[e.Which].tipo;
                switch (tipo)
                {
                    case "restaurar": pronto(new Passo { Tipo = tipo, Rotulo = "Restaurar desktop" }); break;
                    case "tv": pronto(new Passo { Tipo = tipo, Rotulo = "Abrir Modo TV no PC" }); break;
                    case "mudo": pronto(new Passo { Tipo = tipo, Rotulo = "Mudo liga/desliga" }); break;
                    case "modo":
                        {
                            var st = a.Pc?.UltimoStatus ?? default;
                            if (st.ValueKind != JsonValueKind.Object || !st.TryGetProperty("modos", out var ms)) { a.Avisar("Conecte ao PC para ver os modos"); return; }
                            var modos = ms.EnumerateArray().ToList();
                            new MaterialAlertDialogBuilder(a).SetTitle("Qual modo?")
                                .SetItems(modos.Select(m => m.GetProperty("nome").GetString()).ToArray(), (s2, e2) =>
                                    pronto(new Passo { Tipo = tipo, Valor = modos[e2.Which].GetProperty("id").GetString(), Rotulo = "Modo " + modos[e2.Which].GetProperty("nome").GetString() }))
                                .Show();
                            break;
                        }
                    case "midia":
                        {
                            var v = new[] { "playpause", "next", "prev" }; var n = new[] { "Tocar / pausar", "Próxima", "Anterior" };
                            new MaterialAlertDialogBuilder(a).SetItems(n, (s2, e2) => pronto(new Passo { Tipo = tipo, Valor = v[e2.Which], Rotulo = n[e2.Which] })).Show();
                            break;
                        }
                    case "jogo":
                        {
                            var jogos = Abas.JogosAba.Cache;
                            if (jogos.Count == 0) { a.Avisar("Abra a aba Jogos uma vez para carregar a lista"); return; }
                            new MaterialAlertDialogBuilder(a).SetTitle("Qual jogo?")
                                .SetItems(jogos.Select(j => j.Nome).ToArray(), (s2, e2) => pronto(new Passo { Tipo = tipo, Valor = jogos[e2.Which].Id, Rotulo = "Abrir " + jogos[e2.Which].Nome }))
                                .Show();
                            break;
                        }
                    case "timer":
                        {
                            var v = new[] { "suspender:10", "suspender:30", "desligar:30", "desligar:60", "desligar:120" };
                            var n = new[] { "Suspender em 10 min", "Suspender em 30 min", "Desligar em 30 min", "Desligar em 1 h", "Desligar em 2 h" };
                            new MaterialAlertDialogBuilder(a).SetItems(n, (s2, e2) => pronto(new Passo { Tipo = tipo, Valor = v[e2.Which], Rotulo = n[e2.Which] })).Show();
                            break;
                        }
                    default:
                        {
                            var (dica, num) = tipo switch
                            {
                                "volume" => ("Volume (0 a 100)", true),
                                "esperar" => ("Segundos", true),
                                "abrir" => ("Nome do programa (ex.: Discord, chrome, spotify)", false),
                                "tecla" => ("Tecla e modificadores (ex.: f5 · enter · d win · tab alt)", false),
                                _ => ("Texto a digitar", false)
                            };
                            var til = new TextInputLayout(a) { Hint = dica };
                            var et = new TextInputEditText(til.Context) { InputType = num ? InputTypes.ClassNumber : InputTypes.ClassText };
                            til.AddView(et);
                            var box = U.V(a, 20); box.AddView(til);
                            new MaterialAlertDialogBuilder(a).SetTitle(Cenas.Tipos[e.Which].nome).SetView(box)
                                .SetPositiveButton("Adicionar", (s2, e2) =>
                                {
                                    var v = (et.Text ?? "").Trim();
                                    if (v.Length == 0) return;
                                    var rot = tipo switch { "volume" => $"Volume {v}%", "esperar" => $"Esperar {v} s", "abrir" => "Abrir " + v, "tecla" => "Tecla " + v, _ => "Digitar “" + v + "”" };
                                    pronto(new Passo { Tipo = tipo, Valor = v, Rotulo = rot });
                                })
                                .SetNegativeButton("Cancelar", (s2, e2) => { }).Show();
                            break;
                        }
                }
            }).Show();
    }
}
