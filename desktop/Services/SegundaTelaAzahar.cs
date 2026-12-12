// ======================================================================================================
//  ARQUIVO: Services/SegundaTelaAzahar.cs
//  A parte do AZAHAR (Nintendo 3DS; tambem Lime3DS e Citra) na Segunda Tela. "Duas telas" = layout_option 4 (janelas separadas): a tela de cima fica na TV e a de baixo no monitor do Switch.
//  Tambem faz os botoes aceitarem QUALQUER controle durante o jogo (maptype:all), porque o controle que o Sunshine cria para o Switch nao e o mesmo em que o Azahar foi configurado.
//  So mexe em linhas do qt-config.ini, e elas voltam quando o emulador fecha (DesfazerArquivos). Nunca toca em saves.
//  Numeros do layout (src/common/settings.h do Azahar): 0 padrao, 1 uma so, 2 grande, 3 lado a lado, 4 janelas separadas, 5 hibrido, 6 personalizado.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    public sealed class EmuAzahar : EmuDuasTelas
    {
        public override string Id => "3ds";
        public override string Nome => "Azahar";
        public override bool Ativo { get => Cfg.Ativo3ds; set => Cfg.Ativo3ds = value; }
        public override string[] Processos { get; } = { "azahar", "lime3ds-gui", "lime3ds", "citra-qt" };
        public override string PastaTeste => Environment.GetEnvironmentVariable("GMH_AZAHAR_TESTE") ?? "";
        public override CartaoTela Uma => new("Só na TV", "As duas telas juntas", Cfg.Icone3dsUma, SegundaTelaDesenhos.TvDuasTelas, "Preparando as telas…");
        public override CartaoTela Duas => new("Segunda tela", "Cima na TV, baixo no Switch", Cfg.Icone3dsDuas, SegundaTelaDesenhos.Portatil3ds, "Preparando a segunda tela…");
        public override string NomeSegunda => "a tela de baixo do 3DS";
        public override string Fundo { get => Cfg.Fundo3ds ?? ""; set => Cfg.Fundo3ds = value; }
        public override string Musica { get => Cfg.Musica3ds ?? ""; set => Cfg.Musica3ds = value; }
        public override int Volume { get => Cfg.Volume3ds ?? Cfg.Volume; set => Cfg.Volume3ds = value; }
        public override TemaTela Tema { get; } = new(Color.FromRgb(0xD3, 0x14, 0x1B), Color.FromRgb(0xFF, 0x7F, 0x7A), Color.FromRgb(0x7E, 0x2A, 0x2C), Color.FromRgb(0xFB, 0xEB, 0xEA), () => SegundaTelaDesenhos.Fundo(true));
        public override void GuardarExe(string exe) { if (Cfg.AzaharExe != exe) { Cfg.AzaharExe = exe; ConfigService.Salvar(); } }

        static readonly Regex RxJogo = new(@"^(?:Azahar|Lime3DS|Citra)\b[^|]*\|\s*([^|]+?)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxDois = new(@"^(?:Azahar|Lime3DS|Citra)\b[^|]*\|.*\|[^|]+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>"Azahar 2126.2 | Nome do jogo" (sem jogo: "Azahar 2126.2").</summary>
        public override JogoAberto Jogo(int pid)
        {
            foreach (var j in SegundaTelaService.Janelas(pid))
            {
                var m = RxJogo.Match(j.Titulo);
                if (m.Success) return new JogoAberto(j.H, m.Groups[1].Value.ToLowerInvariant(), m.Groups[1].Value);
            }
            return null;
        }

        /// <summary>"Azahar 2126.2 | Nome do jogo | Janela Secundária" (o fim muda com o idioma).</summary>
        public override JanelaWin JanelaDois(int pid) => SegundaTelaService.Janelas(pid).FirstOrDefault(j => RxDois.IsMatch(j.Titulo));

        // ---------- plano ----------
        public override PlanoTela ReabrirIgual(int pid, string exe, JogoAberto jogo)
        {
            var arq = Config(exe); var jogoArq = ArquivoDoJogo(pid);
            if (jogoArq == "" || !File.Exists(arq)) return null;
            var linhas = File.ReadAllLines(arq).ToList(); var muda = new Dictionary<string, string>();
            Anotar(linhas, muda, "UI", "fullscreen");   // o "-f" ficaria gravado quando o Azahar fecha
            return new PlanoTela(() => Gravar(arq, muda), new List<string> { "-f", jogoArq });
        }

        public override PlanoTela Planejar(int pid, string exe, JogoAberto jogo, bool duas, int slot, string monitor)
        {
            var arq = Config(exe);
            if (!File.Exists(arq)) throw new InvalidOperationException("Não achei as configurações do Azahar. O jogo vai seguir como estava.");
            var linhas = File.ReadAllLines(arq).ToList();
            var muda = new Dictionary<string, string>();
            void Trocar(string secao, string chave, string valor)
            {
                if (Valor(linhas, secao, chave) == valor) return;
                muda[$"{secao}|{chave}\\default"] = $"{chave}\\default=false";
                muda[$"{secao}|{chave}"] = $"{chave}={valor}";
            }

            var layout = Valor(linhas, "Layout", "layout_option") ?? "0";
            if (duas) Trocar("Layout", "layout_option", "4");
            else if (Cfg.Layout3ds != "") Trocar("Layout", "layout_option", Cfg.Layout3ds);
            else if (layout == "4") Trocar("Layout", "layout_option", "2");   // sozinho: só mexe se estava em janelas separadas
            if (duas && Cfg.Controle3ds) QualquerControle(linhas, muda);
            if (muda.Count == 0) return null;

            var jogoArq = ArquivoDoJogo(pid);
            if (jogoArq == "") throw new InvalidOperationException("Não descobri qual arquivo é este jogo. Ele vai seguir como estava.");
            // o "-f" e a posição da segunda janela ficam gravados quando o Azahar fecha: anota para devolver
            foreach (var (s, c) in new[] { ("UI", "fullscreen"), ("UI", "UILayout\\geometrySecondaryWindow") }) Anotar(linhas, muda, s, c);
            return new PlanoTela(() => Gravar(arq, muda), new List<string> { "-f", jogoArq });
        }

        /// <summary>Guarda uma linha que nós não mudamos, mas que o emulador vai mudar (para devolver igual).</summary>
        static void Anotar(List<string> linhas, Dictionary<string, string> muda, string secao, string chave)
        {
            foreach (var c in new[] { chave, chave + "\\default" })
                if (Linha(linhas, secao, c) is { } l) muda[secao + "|" + c] = l;
        }

        static readonly (string botao, string texto)[] Padrao =
        {
            ("button_a", "button:1"), ("button_b", "button:0"), ("button_x", "button:3"), ("button_y", "button:2"), ("button_up", "button:11"), ("button_down", "button:12"),
            ("button_left", "button:13"), ("button_right", "button:14"), ("button_l", "button:9"), ("button_r", "button:10"), ("button_start", "button:6"), ("button_select", "button:4"),
            ("button_zl", "axis:4,direction:+,threshold:0.5"), ("button_zr", "axis:5,direction:+,threshold:0.5"), ("circle_pad", "axis_x:0,axis_y:1,deadzone:0.100000"), ("c_stick", "axis_x:2,axis_y:3,deadzone:0.100000"),
        };

        /// <summary>Faz o perfil em uso aceitar qualquer controle. Perfil só de teclado: usa os botões padrão de um controle.</summary>
        static void QualquerControle(List<string> linhas, Dictionary<string, string> muda)
        {
            int n = (int.TryParse(Valor(linhas, "Controls", "profile"), out var p) ? p : 0) + 1;
            var pre = $"profiles\\{n}\\";
            var botoes = Padrao.Select(b => (b.botao, b.texto, valor: Valor(linhas, "Controls", pre + b.botao) ?? "")).ToList();
            bool temControle = botoes.Any(b => b.valor.Contains("api:controller") && b.valor.Contains("engine:sdl"));
            // configurado com a entrada antiga (api:joystick) ou outra coisa: os números dos botões dependem do controle, melhor não mexer
            if (!temControle && botoes.Any(b => b.valor.Contains("engine:") && !b.valor.Contains("engine:keyboard") && !b.valor.Contains("engine:analog_from_button"))) return;
            foreach (var (botao, texto, valor) in botoes)
            {
                string novo;
                if (temControle)
                {
                    if (!valor.Contains("api:controller") || valor.Contains("maptype:all")) continue;
                    novo = valor.Contains("maptype:") ? Regex.Replace(valor, @"maptype:[^,""]+", "maptype:all") : valor.Trim('"') + ",maptype:all";
                }
                else novo = "api:controller," + texto + ",engine:sdl,guid:0,maptype:all,port:0";
                if (!novo.StartsWith('"')) novo = "\"" + novo.Trim('"') + "\"";
                muda[$"Controls|{pre}{botao}\\default"] = $"{pre}{botao}\\default=false";
                muda[$"Controls|{pre}{botao}"] = $"{pre}{botao}={novo}";
            }
        }

        static readonly string[] Extensoes = { ".3ds", ".cci", ".cxi", ".3dsx", ".app", ".zcci", ".zcxi", ".z3dsx", ".elf", ".axf" };
        static string ArquivoDoJogo(int pid)
        {
            var cmd = SegundaTelaService.LinhaDeComando(pid).Skip(1).LastOrDefault() ?? "";
            return cmd.Length > 0 && !cmd.StartsWith("-") && File.Exists(cmd) ? cmd : SegundaTelaService.ArquivoEmUso(pid, Extensoes);
        }

        // ---------- qt-config.ini ----------
        /// <summary>Onde estão as configurações: pasta "user" ao lado do .exe (portátil) ou %APPDATA%\Azahar (Lime3DS, Citra).</summary>
        public static string Config(string exe = null)
        {
            exe ??= Cfg.AzaharExe;
            var dir = string.IsNullOrEmpty(exe) ? "" : Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(Path.Combine(dir, "user"))) return Path.Combine(dir, "user", "config", "qt-config.ini");
            var nome = Path.GetFileNameWithoutExtension(exe ?? "").ToLowerInvariant();
            var pastas = nome.StartsWith("citra") ? new[] { "Citra" } : nome.StartsWith("lime") ? new[] { "Lime3DS" } : nome == "azahar" ? new[] { "Azahar" } : new[] { "Azahar", "Lime3DS", "Citra" };
            var todas = pastas.Select(p => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), p, "config", "qt-config.ini")).ToList();
            return todas.FirstOrDefault(File.Exists) ?? todas[0];
        }

        public static string LayoutAtual() { try { return Valor(File.ReadAllLines(Config()).ToList(), "Layout", "layout_option") ?? "0"; } catch { return ""; } }

        static string Linha(List<string> linhas, string secao, string chave) { int i = Indice(linhas, secao, chave); return i < 0 ? null : linhas[i]; }
        static string Valor(List<string> linhas, string secao, string chave) => Linha(linhas, secao, chave)?.Substring(chave.Length + 1);
        static int Indice(List<string> linhas, string secao, string chave)
        {
            bool dentro = false;
            for (int i = 0; i < linhas.Count; i++)
            {
                if (linhas[i].StartsWith('[')) { dentro = linhas[i].Trim() == "[" + secao + "]"; continue; }
                if (dentro && linhas[i].StartsWith(chave + "=", StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        static void Por(List<string> linhas, string secao, string chave, string linha)
        {
            int i = Indice(linhas, secao, chave);
            if (linha == "") { if (i >= 0) linhas.RemoveAt(i); return; }
            if (i >= 0) { linhas[i] = linha; return; }
            int s = linhas.FindIndex(l => l.Trim() == "[" + secao + "]");
            if (s < 0) { linhas.Add("[" + secao + "]"); s = linhas.Count - 1; }
            linhas.Insert(s + 1, linha);
        }

        static void Gravar(string arq, Dictionary<string, string> muda)
        {
            var linhas = File.ReadAllLines(arq).ToList();
            Directory.CreateDirectory(SegundaTelaService.Pasta);
            File.Copy(arq, Path.Combine(SegundaTelaService.Pasta, "qt-config-antes.ini"), true);
            Est.IniAntes = muda.Keys.ToDictionary(k => k, k => { var (s, c) = Partes(k); return Linha(linhas, s, c) ?? ""; });
            Est.IniNosso = new(muda); Est.Ini = arq; SegundaTelaService.Guardar();
            foreach (var kv in muda) { var (s, c) = Partes(kv.Key); Por(linhas, s, c, kv.Value); }
            File.WriteAllText(arq, string.Join("\n", linhas) + "\n", new UTF8Encoding(false));
        }

        static (string secao, string chave) Partes(string k) { int i = k.IndexOf('|'); return (k.Substring(0, i), k.Substring(i + 1)); }

        /// <summary>O Azahar regrava as linhas com as partes em outra ordem: compara sem olhar a ordem.</summary>
        static string Igualar(string linha) => string.Join(",", linha.Replace("\"", "").Split('=', 2).Last().Split(',').OrderBy(x => x, StringComparer.Ordinal));

        public override void DesfazerArquivos()
        {
            try
            {
                if (Est.Ini != "" && File.Exists(Est.Ini))
                {
                    var linhas = File.ReadAllLines(Est.Ini).ToList();
                    foreach (var kv in Est.IniAntes)
                    {
                        if (kv.Key.EndsWith("\\default")) continue;   // vai junto com a linha do valor, abaixo
                        var (s, c) = Partes(kv.Key);
                        var agora = Linha(linhas, s, c);
                        // controle ou layout que a pessoa mudou durante o jogo: fica o que ela fez
                        if (s is "Controls" or "Layout" && agora != null && Est.IniNosso.TryGetValue(kv.Key, out var nosso) && Igualar(agora) != Igualar(nosso)) continue;
                        Por(linhas, s, c, kv.Value);
                        if (Est.IniAntes.TryGetValue(kv.Key + "\\default", out var def)) Por(linhas, s, c + "\\default", def);
                    }
                    File.WriteAllText(Est.Ini, string.Join("\n", linhas) + "\n", new UTF8Encoding(false));
                }
                Est.Ini = ""; Est.IniAntes = new(); Est.IniNosso = new();
                SegundaTelaService.Guardar();
            }
            catch (Exception ex) { Log.Error("Segunda Tela: devolver a configuração do Azahar", ex); }
        }
    }
}
