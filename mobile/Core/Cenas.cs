// ======================================================================================================
//  ARQUIVO: (app Android) Core/Cenas.cs
//  Cenas = sequencias de passos (modo, programa, tecla, espera...) que o celular executa no PC; tambem Voz (comandos de voz).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GameModeHubMobile.Core;

/// <summary>NOVO: cenas/macros ("Filme", "Dormir"…): vários comandos em sequência com um toque.</summary>
public static class Cenas
{
    public static readonly (string tipo, string nome)[] Tipos =
    {
        ("modo", "Ativar um modo do PC"), ("restaurar", "Restaurar desktop"), ("volume", "Volume (0-100)"), ("mudo", "Mudo liga/desliga"),
        ("midia", "Mídia (tocar/pausar, próxima)"), ("abrir", "Abrir/focar programa"), ("jogo", "Abrir jogo"), ("tecla", "Apertar tecla/atalho"),
        ("texto", "Digitar texto"), ("timer", "Timer de energia"), ("tv", "Abrir Modo TV no PC"), ("esperar", "Esperar (segundos)")
    };

    public static async Task Executar(MainActivity a, Cena c)
    {
        var pc = a.Pc;
        if (pc == null || pc.Estado != Conexao.Online) { a.Avisar("PC offline — não dá para rodar a cena"); return; }
        a.Avisar($"{c.Icone} {c.Nome}…");
        int erros = 0;
        foreach (var p in c.Passos)
        {
            Resposta r = null;
            switch (p.Tipo)
            {
                case "modo": r = await pc.Post("/modo/" + Uri.EscapeDataString(p.Valor)); break;
                case "restaurar": r = await pc.Post("/restaurar"); break;
                case "volume": r = await pc.Get("/audio/volume?v=" + p.Valor); break;
                case "mudo": r = await pc.Get("/audio/mudo" + (p.Valor.Length > 0 ? "?v=" + p.Valor : "")); break;
                case "midia": r = await pc.Get("/midia/acao?a=" + p.Valor); break;
                case "abrir": r = await pc.Get("/janela/focar?exe=" + Uri.EscapeDataString(p.Valor)); break;
                case "jogo": r = await pc.Post("/jogo/abrir", new() { ["id"] = p.Valor }); break;
                case "tecla": { var x = p.Valor.Split(' ', 2); r = await pc.Get($"/teclado?tecla={Uri.EscapeDataString(x[0])}&mods={(x.Length > 1 ? Uri.EscapeDataString(x[1]) : "")}"); break; }
                case "texto": r = await pc.Get("/teclado?texto=" + Uri.EscapeDataString(p.Valor)); break;
                case "timer": { var x = p.Valor.Split(':'); r = await pc.Post("/timer", new() { ["acao"] = x[0], ["min"] = x.Length > 1 ? x[1] : "30" }); break; }
                case "tv": r = await pc.Post("/tv"); break;
                case "esperar": await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(double.TryParse(p.Valor, out var sg) ? sg : 1, 0, 120))); break;
            }
            if (r != null && !r.Ok) { erros++; Diag.Log($"Cena {c.Nome}: passo {p.Rotulo} falhou: {r.Erro}"); }
            await Task.Delay(250);
        }
        a.UI(() => a.Avisar(erros == 0 ? $"{c.Icone} {c.Nome} pronta ✅" : $"{c.Nome}: {erros} passo(s) não funcionaram (veja Ajustes → Diagnóstico)"));
    }
}

/// <summary>NOVO: comandos de voz em português.</summary>
public static class Voz
{
    public static string SemAcento(string s)
    {
        var n = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in n) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().ToLowerInvariant().Trim();
    }

    private static int? Numero(string t)
    {
        var m = System.Text.RegularExpressions.Regex.Match(t, @"\d+");
        return m.Success ? int.Parse(m.Value) : null;
    }

    public static async Task Executar(MainActivity a, string falado)
    {
        var pc = a.Pc;
        var t = SemAcento(falado);
        a.Avisar("🎙 “" + falado + "”");
        if (t.Contains("ligar") && (t.Contains("pc") || t.Contains("computador"))) { Acoes.LigarPc(a); return; }
        if (pc == null || pc.Estado != Conexao.Online) { a.Avisar("PC offline"); return; }

        if (t.StartsWith("volume") || t.Contains("volume para") || t.Contains("volume em"))
        {
            if (Numero(t) is int v) { a.Executar(() => pc.Get("/audio/volume?v=" + Math.Clamp(v, 0, 100)), "Volume " + v + "%"); return; }
            if (t.Contains("aument") || t.Contains("mais") || t.Contains("sobe")) { a.Executar(() => pc.Get("/audio/volume?d=10"), "Volume +10"); return; }
            if (t.Contains("abaix") || t.Contains("menos") || t.Contains("diminu")) { a.Executar(() => pc.Get("/audio/volume?d=-10"), "Volume −10"); return; }
        }
        if (t.Contains("aumentar") || t.Contains("mais alto")) { a.Executar(() => pc.Get("/audio/volume?d=10"), "Volume +10"); return; }
        if (t.Contains("abaixar") || t.Contains("mais baixo")) { a.Executar(() => pc.Get("/audio/volume?d=-10"), "Volume −10"); return; }
        if (t.Contains("tirar o mudo") || t.Contains("desmut")) { a.Executar(() => pc.Get("/audio/mudo?v=0"), "Som ligado"); return; }
        if (t.Contains("mudo") || t.Contains("silencia")) { a.Executar(() => pc.Get("/audio/mudo?v=1"), "Mudo"); return; }
        if (t.StartsWith("pausa") || t.StartsWith("pause") || t.StartsWith("tocar") || t.StartsWith("play") || t.StartsWith("continuar")) { a.Executar(() => pc.Get("/midia/acao?a=playpause"), "Tocar/pausar"); return; }
        if (t.StartsWith("proxima") || t.Contains("pular")) { a.Executar(() => pc.Get("/midia/acao?a=next"), "Próxima"); return; }
        if (t.StartsWith("anterior") || t.Contains("voltar musica")) { a.Executar(() => pc.Get("/midia/acao?a=prev"), "Anterior"); return; }
        if (t.StartsWith("restaurar") || t.Contains("desktop normal")) { a.Executar(() => pc.Post("/restaurar"), "Desktop restaurado"); return; }
        if (t.StartsWith("digitar ") || t.StartsWith("escrever ")) { var txt = falado.Substring(falado.IndexOf(' ') + 1); a.Executar(() => pc.Get("/teclado?texto=" + Uri.EscapeDataString(txt)), "Digitado"); return; }
        if (t.StartsWith("desligar") || t.StartsWith("suspender") || t.StartsWith("reiniciar"))
        {
            var acao = t.StartsWith("desligar") ? "desligar" : t.StartsWith("suspender") ? "suspender" : "reiniciar";
            if (Numero(t) is int min) { a.Executar(() => pc.Post("/timer", new() { ["acao"] = acao, ["min"] = min.ToString() }), $"{acao} em {min} min"); return; }
            a.UI(() => a.Confirmar(char.ToUpper(acao[0]) + acao[1..] + " o PC?", "Você pediu por voz. Confirma?", "Sim", () => a.Executar(() => pc.Post("/" + acao), "Feito")));
            return;
        }
        // modos do PC ("modo TV", "ativar jogar no monitor")
        if (pc.UltimoStatus.ValueKind == JsonValueKind.Object && pc.UltimoStatus.TryGetProperty("modos", out var modos))
        {
            var alvo = t.Replace("ativar", "").Replace("modo", "").Trim();
            foreach (var m in modos.EnumerateArray())
            {
                var nome = SemAcento(m.GetProperty("nome").GetString() ?? "");
                if (alvo.Length > 1 && (nome.Contains(alvo) || alvo.Contains(nome)))
                { var id = m.GetProperty("id").GetString(); a.Executar(() => pc.Post("/modo/" + Uri.EscapeDataString(id)), "Modo ativado"); return; }
            }
        }
        // cenas
        var cena = Prefs.C.Cenas.FirstOrDefault(c => t.Contains(SemAcento(c.Nome)));
        if (cena != null) { await Cenas.Executar(a, cena); return; }
        // abrir jogo ou programa
        if (t.StartsWith("abrir ") || t.StartsWith("abre ") || t.StartsWith("jogar "))
        {
            var nome = t.Substring(t.IndexOf(' ') + 1).Trim();
            var jogo = Abas.JogosAba.Cache.FirstOrDefault(j => SemAcento(j.Nome).Contains(nome));
            if (jogo != null) { a.Executar(() => pc.Post("/jogo/abrir", new() { ["id"] = jogo.Id }), "Abrindo " + jogo.Nome); return; }
            var app = Prefs.C.Apps.FirstOrDefault(x => SemAcento(x.Nome).Contains(nome));
            var exe = app?.Exe ?? nome.Replace(" ", "");
            a.Executar(() => pc.Get("/janela/focar?exe=" + Uri.EscapeDataString(exe)), "Abrindo " + nome);
            return;
        }
        a.Avisar("Não entendi. Tente: “volume 30”, “abrir Discord”, “modo TV”, “pausar”, “desligar em 30 minutos”.", 5000);
    }
}
