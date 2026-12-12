// ======================================================================================================
//  ARQUIVO: Services/SegundaTelaCemu.cs
//  A parte do CEMU (Wii U) na Segunda Tela: reconhece o jogo e a janela do GamePad, troca o perfil de controle (controller0.xml) e liga a segunda tela (open_pad no settings.xml).
//  Os dois arquivos voltam ao que eram quando o Cemu fecha (DesfazerArquivos). Parte comum e vigia: SegundaTelaService.cs.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    public sealed record PerfilCemu(string Nome, string Tipo, string Api)
    {
        public bool EhGamepad => Tipo.Contains("GamePad", StringComparison.OrdinalIgnoreCase);
        public bool EhPro => Tipo.Contains("Pro Controller", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class EmuCemu : EmuDuasTelas
    {
        public override string Id => "wiiu";
        public override string Nome => "Cemu";
        public override bool Ativo { get => Cfg.Ativo; set => Cfg.Ativo = value; }
        public override string[] Processos { get; } = { "cemu" };
        public override string PastaTeste => Environment.GetEnvironmentVariable("GMH_CEMU_TESTE") ?? "";
        public override CartaoTela Uma => new("Pro Controller", "Só a TV", Cfg.IconePro, SegundaTelaDesenhos.ProController, "Preparando o Pro Controller…");
        public override CartaoTela Duas => new("GamePad", "TV + segunda tela no Switch", Cfg.IconeGamepad, SegundaTelaDesenhos.GamePad, "Preparando o GamePad…");
        public override string NomeSegunda => "a tela do GamePad";
        public override string Fundo { get => Cfg.Fundo; set => Cfg.Fundo = value; }
        public override string Musica { get => Cfg.Musica; set => Cfg.Musica = value; }
        public override int Volume { get => Cfg.Volume; set => Cfg.Volume = value; }
        public override TemaTela Tema { get; } = new(Color.FromRgb(0x00, 0x9A, 0xC7), Color.FromRgb(0x4F, 0xD3, 0xF2), Color.FromRgb(0x2A, 0x6F, 0x86), Color.FromRgb(0xE6, 0xF3, 0xF8), () => SegundaTelaDesenhos.Fundo());
        public override void GuardarExe(string exe) { if (Cfg.CemuExe != exe) { Cfg.CemuExe = exe; ConfigService.Salvar(); } }

        static readonly Regex RxJogo = new(@"\[TitleId:\s*([0-9a-fA-F]{8})-([0-9a-fA-F]{8})\]\s*(.*)$", RegexOptions.Compiled);

        /// <summary>Com um jogo rodando, o título do Cemu ganha "[TitleId: 00050000-10144f00] Nome do jogo [US v304]".</summary>
        public override JogoAberto Jogo(int pid)
        {
            foreach (var j in SegundaTelaService.Janelas(pid))
            {
                var m = RxJogo.Match(j.Titulo);
                if (m.Success) return new JogoAberto(j.H, (m.Groups[1].Value + m.Groups[2].Value).ToLowerInvariant(), Regex.Replace(m.Groups[3].Value, @"\s*\[[^\]]*\]", "").Trim());
            }
            return null;
        }

        /// <summary>A segunda tela do Cemu. O título muda com o idioma ("GamePad View", "Tela do GamePad"…), mas sempre tem "- FPS:" e nunca o código do jogo.</summary>
        public override JanelaWin JanelaDois(int pid) => SegundaTelaService.Janelas(pid).FirstOrDefault(j => !j.Titulo.Contains("[TitleId") && !j.Titulo.StartsWith("Cemu ") && (j.Titulo.Contains("- FPS:") || j.Titulo.StartsWith("GamePad View")));

        public override PlanoTela ReabrirIgual(int pid, string exe, JogoAberto jogo) => new(() => { }, Argumentos(pid, jogo.Id));

        public override PlanoTela Planejar(int pid, string exe, JogoAberto jogo, bool duas, int slot, string monitor)
        {
            // precisa reabrir? só se o controle ou a segunda tela estiverem diferentes do que foi escolhido
            var pasta = PastaDoCemu(exe);
            var novo = MontarControle(pasta, duas, slot);
            var arq = Path.Combine(pasta, "controllerProfiles", "controller0.xml");
            bool mudaControle = novo != null && (!File.Exists(arq) || Igualar(File.ReadAllText(arq)) != Igualar(novo));
            bool aberta = JanelaDois(pid) != null;
            bool mudaTela = duas ? !aberta : aberta && Est.Settings != "";
            if (!mudaControle && !mudaTela) return null;
            return new PlanoTela(() =>
            {
                var settings = Path.Combine(pasta, "settings.xml");
                if (duas && File.Exists(settings)) LigarSegundaTela(settings, monitor);
                if (mudaControle) TrocarControle(arq, novo);
            }, Argumentos(pid, jogo.Id));
        }

        /// <summary>Mesmo comando de antes se o jogo veio no comando (-g); senão, abre pelo código do jogo (-t). Sempre em tela cheia (-f).</summary>
        static List<string> Argumentos(int pid, string id)
        {
            var antes = SegundaTelaService.LinhaDeComando(pid).Skip(1).ToList();
            bool temJogo = antes.Any(a => a == "-g" || a == "--game" || a.StartsWith("--game=") || a == "-t" || a == "--title-id" || a.StartsWith("--title-id="));
            if (!temJogo) { antes.Add("-t"); antes.Add(id); }
            if (!antes.Contains("-f") && !antes.Contains("--fullscreen")) antes.Add("-f");
            return antes;
        }

        // ---------- arquivos ----------
        /// <summary>Onde o Cemu guarda as configurações: pasta "portable" ao lado do .exe, ao lado do .exe (versões antigas) ou %APPDATA%\Cemu.</summary>
        public static string PastaDoCemu(string exe = null)
        {
            exe ??= Cfg.CemuExe;
            var dir = string.IsNullOrEmpty(exe) ? "" : Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "portable"))) return Path.Combine(dir, "portable");
                if (File.Exists(Path.Combine(dir, "settings.xml"))) return dir;
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cemu");
        }

        public static List<PerfilCemu> Perfis(string pasta = null)
        {
            var l = new List<PerfilCemu>();
            var dir = Path.Combine(pasta ?? PastaDoCemu(), "controllerProfiles");
            if (!Directory.Exists(dir)) return l;
            foreach (var f in Directory.GetFiles(dir, "*.xml"))
            {
                var nome = Path.GetFileNameWithoutExtension(f);
                if (Regex.IsMatch(nome, @"^controller\d$", RegexOptions.IgnoreCase)) continue;   // os controles em uso, não são perfis
                try
                {
                    var x = File.ReadAllText(f);
                    l.Add(new PerfilCemu(nome, Regex.Match(x, "<type>(.*?)</type>").Groups[1].Value, Regex.Match(x, "<api>(.*?)</api>").Groups[1].Value));
                }
                catch { }
            }
            return l.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>O perfil que será usado. null = não trocar o controle.</summary>
        public static PerfilCemu PerfilEscolhido(bool gamepad, string pasta = null)
        {
            var quer = gamepad ? Cfg.PerfilGamepad : Cfg.PerfilPro;
            if (quer == "-") return null;
            var todos = Perfis(pasta);
            var p = todos.FirstOrDefault(x => x.Nome.Equals(quer, StringComparison.OrdinalIgnoreCase));
            if (p != null) return p;
            // sozinho: para o GamePad prefere XInput (é o controle que o Sunshine cria quando o Switch conecta)
            return todos.Where(x => gamepad ? x.EhGamepad : x.EhPro).OrderBy(x => x.Api == "XInput" ? 0 : x.Api == "Keyboard" ? 2 : 1).FirstOrDefault();
        }

        static string MontarControle(string pasta, bool gamepad, int slot)
        {
            var p = PerfilEscolhido(gamepad, pasta);
            if (p == null) return null;
            var x = File.ReadAllText(Path.Combine(pasta, "controllerProfiles", p.Nome + ".xml"));
            // o controle do Switch pode não ser o "Controller 1": usa o número do controle que apertou A
            if (gamepad && slot >= 0 && p.Api == "XInput" && Regex.Matches(x, "<controller>").Count == 1)
            {
                x = Regex.Replace(x, @"<uuid>\d</uuid>", "<uuid>" + slot + "</uuid>");
                x = Regex.Replace(x, @"<display_name>Controller \d</display_name>", "<display_name>Controller " + (slot + 1) + "</display_name>");
            }
            return x;
        }

        static string Igualar(string s) => Regex.Replace(s, @"\s+", "");
        static readonly string[] NosDaTela = { "open_pad", "pad_position", "pad_size", "pad_maximized" };
        static string No(string xml, string nome) => Regex.Match(xml, $"<{nome}>.*?</{nome}>", RegexOptions.Singleline).Value;

        static void TrocarControle(string arq, string novo)
        {
            Directory.CreateDirectory(SegundaTelaService.Pasta);
            bool existia = File.Exists(arq);
            if (existia) File.Copy(arq, Path.Combine(SegundaTelaService.Pasta, "controller0-antes.xml"), true);
            Est.Controle = arq; Est.ControleExistia = existia; Est.ControleNosso = novo; SegundaTelaService.Guardar();
            File.WriteAllText(arq, novo);
        }

        static void LigarSegundaTela(string arq, string monitor)
        {
            var x = File.ReadAllText(arq);
            var antes = NosDaTela.Select(n => (n, v: No(x, n))).Where(t => t.v != "").ToDictionary(t => t.n, t => t.v);
            if (!antes.ContainsKey("open_pad")) { Log.Warn("Segunda Tela: settings.xml do Cemu sem open_pad"); return; }
            Directory.CreateDirectory(SegundaTelaService.Pasta);
            File.Copy(arq, Path.Combine(SegundaTelaService.Pasta, "settings-antes.xml"), true);
            Est.Settings = arq; Est.SettingsAntes = antes; SegundaTelaService.Guardar();
            var r = DisplayService.Retangulo(monitor) ?? (0, 0, 1280, 720);
            void Por(string no, string dentro) { if (antes.TryGetValue(no, out var v)) x = x.Replace(v, $"<{no}>{dentro}</{no}>"); }
            Por("open_pad", "true");
            Por("pad_position", $"<x>{r.x + 40}</x><y>{r.y + 40}</y>");
            Por("pad_size", $"<x>{Math.Min(1280, r.w - 80)}</x><y>{Math.Min(720, r.h - 80)}</y>");
            Por("pad_maximized", "false");
            File.WriteAllText(arq, x);
        }

        /// <summary>Devolve settings.xml (só o que trocamos) e controller0.xml.</summary>
        public override void DesfazerArquivos()
        {
            try
            {
                if (Est.Settings != "" && File.Exists(Est.Settings))
                {
                    var x = File.ReadAllText(Est.Settings);
                    foreach (var kv in Est.SettingsAntes) { var agora = No(x, kv.Key); if (agora != "") x = x.Replace(agora, kv.Value); }
                    File.WriteAllText(Est.Settings, x);
                }
                Est.Settings = ""; Est.SettingsAntes = new();
                if (Est.Controle != "")
                {
                    // se a pessoa mexeu nos controles dentro do Cemu durante o jogo, o que ela fez fica
                    bool nosso = File.Exists(Est.Controle) && Igualar(File.ReadAllText(Est.Controle)) == Igualar(Est.ControleNosso);
                    var antes = Path.Combine(SegundaTelaService.Pasta, "controller0-antes.xml");
                    if (nosso && Est.ControleExistia && File.Exists(antes)) File.Copy(antes, Est.Controle, true);
                    else if (nosso && !Est.ControleExistia) File.Delete(Est.Controle);
                }
                Est.Controle = ""; Est.ControleNosso = "";
                SegundaTelaService.Guardar();
            }
            catch (Exception ex) { Log.Error("Segunda Tela: devolver arquivos do Cemu", ex); }
        }
    }
}
