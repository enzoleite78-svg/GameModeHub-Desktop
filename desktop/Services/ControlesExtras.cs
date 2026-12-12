// ======================================================================================================
//  ARQUIVO: Services/ControlesExtras.cs
//  Bateria dos controles e botoes extras (os de tras e os dois pequenos de cima) do menu HOME (3.4.38). Como no Switch 2: a pessoa escolhe o botao extra e aperta o botao que ele deve imitar; vale em todos os emuladores ou so naquele jogo.
//  A funcao e gravada dentro do controle (ControleG7Pro, ControleUltimate2) so ENQUANTO um emulador esta aberto (3.4.40): ao fechar, DEVOLVE o que estava (o que a pessoa fez no programa do fabricante). O que falta devolver fica em <dados>\controles\antes.json (o controle pode ter sido desligado antes).
//  Antes da primeira gravacao em cada perfil, a configuracao inteira do controle e copiada para <dados>\controles. Controle novo = outra classe que herda de ControleExtra.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>Um botão extra. Atras = nas costas do controle; senão, o pequeno ao lado do LB/RB.</summary>
    public sealed record BotaoExtra(string Id, bool Atras, bool Esquerda);

    public sealed record BateriaControle(string Nome, int Porcento, bool Carregando, string Texto);

    /// <summary>Um modelo de controle que conta a bateria e deixa programar os botões extras.</summary>
    public abstract class ControleExtra
    {
        /// <summary>Botões que um extra pode imitar (os mesmos nomes do enum Botao, mais LT e RT). "" = nenhum; "?" = algo feito no programa do fabricante (macro, tecla…).</summary>
        public abstract string Id { get; }
        public abstract string Nome { get; }
        /// <summary>Sempre nesta ordem: cima-esquerda, cima-direita, trás-esquerda, trás-direita.</summary>
        public abstract BotaoExtra[] Extras { get; }
        public int Bateria { get; protected set; } = -1;
        public bool Carregando { get; protected set; }
        public bool NoCabo { get; protected set; }
        public int Perfil { get; protected set; }
        /// <summary>O controle está no modo de fábrica, que não aceita mudanças (8BitDo).</summary>
        public bool SemPerfil { get; protected set; }
        public bool PodeProgramar { get; protected set; } = true;
        internal readonly Dictionary<string, byte[]> Bruto = new();
        internal string Caminho = "";

        public string Alvo(string extra) => Traduzir(extra, Bruto.TryGetValue(extra, out var b) ? b : null);
        public abstract string Traduzir(string extra, byte[] bruto);
        internal abstract byte[] Montar(string extra, string alvo);
        /// <summary>Lê bateria, perfil e funções. false = não respondeu (desligado).</summary>
        internal abstract bool Ler(ICanalHid c);
        /// <summary>Grava e confere. Erro = IOException.</summary>
        internal abstract void Gravar(ICanalHid c, int perfil, Dictionary<string, byte[]> novos);
        internal abstract byte[] Copia(ICanalHid c);
        /// <summary>Só para quem tem SemPerfil: prepara um perfil e devolve o que a pessoa precisa fazer.</summary>
        internal virtual string Preparar(ICanalHid c) => "";
    }

    public static class ControlesExtras
    {
        #region Windows
        [DllImport("xinput1_4.dll", EntryPoint = "#108")] static extern int XInputGetCapabilitiesEx(int um, int slot, int flags, byte[] caps);
        [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int slot, byte tipo, out ushort b);
        #endregion

        static string Pasta => Path.Combine(Paths.DataDir, "controles");
        static string ArqAntes => Path.Combine(Pasta, "antes.json");
        static Dictionary<string, Dictionary<string, string>> Funcoes => ConfigService.Atual.SegundaTela.BotoesExtras;
        static readonly object _trava = new();

        // ---------- achar e ler ----------
        static (ControleExtra c, Func<ICanalHid> abrir)? Reconhecer(string caminho) =>
            ControleG7Pro.Serve(caminho) ? (new ControleG7Pro(caminho), () => ControleG7Pro.Abrir(caminho)) :
            ControleUltimate2.Serve(caminho) ? (new ControleUltimate2(caminho), () => ControleUltimate2.Abrir(caminho)) : null;

        /// <summary>Os controles conhecidos que estão ligados e responderam. Demora até ~1 s: não chamar na linha da tela.</summary>
        public static List<ControleExtra> Procurar()
        {
            var l = new List<ControleExtra>();
            lock (_trava)
                foreach (var caminho in ControleDeArquivo.Arquivo != "" ? new List<string> { ControleDeArquivo.Caminho } : ControleHid.Caminhos())
                {
                    if (Reconhecer(caminho) is not { } r || l.Any(x => x.Id == r.c.Id)) continue;
                    try
                    {
                        using var canal = r.abrir();
                        if (canal == null || !r.c.Ler(canal)) continue;
                        r.c.Caminho = caminho; l.Add(r.c);
                    }
                    catch (Exception ex) { Log.Warn($"Controles: {r.c.Nome}: {ex.Message}"); }
                }
            return l;
        }

        static void ComCanal(ControleExtra c, Action<ICanalHid> f)
        {
            using var canal = Reconhecer(c.Caminho)?.abrir() ?? throw new IOException("não achei o controle");
            f(canal);
        }

        /// <summary>Bateria para mostrar no menu: a porcentagem dos conhecidos e o nível que o Windows sabe dos outros.</summary>
        public static List<BateriaControle> Baterias(List<ControleExtra> conhecidos)
        {
            var l = conhecidos.Select(c => new BateriaControle(c.Nome, c.Bateria, c.Carregando, c.Bateria >= 0 ? "" : c.NoCabo ? "no cabo" : "ligado")).ToList();
            for (int i = 0; i < 4; i++)
                try
                {
                    var k = new byte[40];
                    if (XInputGetCapabilitiesEx(1, i, 0, k) != 0) continue;
                    int vid = BitConverter.ToUInt16(k, 20), pid = BitConverter.ToUInt16(k, 22);
                    if (vid == 0x3537 && conhecidos.Any(c => c.Id == "g7pro") || vid == 0x2DC8 && pid != 0x3106 && conhecidos.Any(c => c.Id == "ultimate2")) continue;
                    // o Ultimate da primeira geração não manda a bateria pelo receptor
                    if (vid == 0x2DC8 && pid == 0x3106) { l.Add(new("8BitDo Ultimate", -1, false, "não informa")); continue; }
                    if (XInputGetBatteryInformation(i, 0, out var b) != 0 || (b & 255) is not (2 or 3)) continue;   // 1 = "no cabo": também é o que dizem os receptores e os controles virtuais
                    l.Add(new("Controle " + (i + 1), -1, false, (b >> 8) switch { 0 => "acabando", 1 => "baixa", 2 => "média", _ => "cheia" }));
                }
                catch { }
            return l;
        }

        // ---------- programar ----------
        /// <summary>"Jogo" que quer dizer qualquer emulador.</summary>
        public const string Emuladores = "*";
        static string ChaveDe(ControleExtra c, string jogo) => c.Id + "|" + jogo;
        static string Funcao(Dictionary<string, Dictionary<string, string>> f, ControleExtra c, string jogo, string extra) => jogo.Length > 0 && f.TryGetValue(ChaveDe(c, jogo), out var m) && m.TryGetValue(extra, out var a) ? a : null;

        /// <summary>O que o botão faz com este jogo aberto (jogo "" = num emulador qualquer) e de onde vem: o próprio jogo, Emuladores, ou "" = do controle, como está no programa do fabricante.</summary>
        public static (string alvo, string origem) Situacao(ControleExtra c, string jogo, string extra)
        {
            if (Funcao(Funcoes, c, jogo, extra) is { } a) return (a, jogo);
            if (Funcao(Funcoes, c, Emuladores, extra) is { } b) return (b, Emuladores);
            var antes = LerAntes().TryGetValue(c.Id + "|" + c.Perfil, out var m) && m.TryGetValue(extra, out var hex) ? Convert.FromHexString(hex) : null;
            return (antes != null ? c.Traduzir(extra, antes) : c.Alvo(extra), "");
        }

        /// <summary>Muda um botão extra num jogo ou em todos os emuladores. alvo null = tira a mudança (volta a valer o que está no controle). Só grava no controle se um emulador estiver aberto. Erro = exceção, e nada muda.</summary>
        public static void Definir(ControleExtra c, string jogo, string extra, string alvo)
        {
            if (alvo != null) c.Montar(extra, alvo);   // confere se dá antes de guardar
            string velhas = null;
            NaTela(() =>
            {
                velhas = JsonSerializer.Serialize(Funcoes);
                void Tirar(string k) { if (Funcoes.TryGetValue(k, out var m) && m.Remove(extra) && m.Count == 0) Funcoes.Remove(k); }
                Tirar(ChaveDe(c, jogo));
                if (jogo == Emuladores && _jogoAberto.Length > 0) Tirar(ChaveDe(c, _jogoAberto));   // senão a mudança não apareceria no jogo aberto
                if (alvo == null) return;
                if (!Funcoes.TryGetValue(ChaveDe(c, jogo), out var n)) Funcoes[ChaveDe(c, jogo)] = n = new();
                n[extra] = alvo;
            });
            try { if (_jogoAberto.Length > 0 && !Sincronizar().Contains(c.Id)) throw new IOException("o controle não respondeu"); }
            catch
            {
                NaTela(() => { Funcoes.Clear(); foreach (var f in JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(velhas)) Funcoes[f.Key] = f.Value; });
                throw;
            }
            NaTela(() => { ConfigService.Salvar(true); SegundaTelaService.Ajustar(); });
            Log.Info($"Controles: {c.Nome}, {extra} = {(alvo == null ? "o do controle" : alvo.Length == 0 ? "nenhum" : alvo)} ({(jogo == Emuladores ? "emuladores" : "só neste jogo")})");
        }

        /// <summary>O controle está no modo de fábrica: prepara um perfil e devolve a instrução.</summary>
        public static string Preparar(ControleExtra c)
        {
            string s = "";
            lock (_trava) ComCanal(c, canal => { GuardarCopia(c, canal); s = c.Preparar(canal); });
            Log.Info("Controles: " + c.Nome + ": " + s);
            return s;
        }

        static void NaTela(Action f) { var d = System.Windows.Application.Current?.Dispatcher; if (d == null) f(); else d.Invoke(f); }

        static void GuardarCopia(ControleExtra c, ICanalHid canal)
        {
            Directory.CreateDirectory(Pasta);
            var arq = Path.Combine(Pasta, $"{c.Id}-perfil{c.Perfil}-original.bin");
            if (File.Exists(arq)) return;
            File.WriteAllBytes(arq, c.Copia(canal) ?? throw new IOException("não consegui copiar a configuração do controle; nada foi mudado"));
        }

        // ---------- enquanto um emulador está aberto ----------
        static volatile string _jogoAberto = "";
        static int _controlesAntes;
        static long _proximaDevolucao;

        /// <summary>O que estava no controle antes do jogo: "g7pro|1" (controle e perfil) → botão → bytes em hexadecimal.</summary>
        static Dictionary<string, Dictionary<string, string>> LerAntes()
        {
            try { return File.Exists(ArqAntes) ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(ArqAntes)) ?? new() : new(); } catch { return new(); }
        }
        static void GravarAntes(Dictionary<string, Dictionary<string, string>> a)
        {
            foreach (var k in a.Keys.Where(k => a[k].Count == 0).ToList()) a.Remove(k);
            if (a.Count == 0) { if (File.Exists(ArqAntes)) File.Delete(ArqAntes); return; }
            Directory.CreateDirectory(Pasta); File.WriteAllText(ArqAntes, JsonSerializer.Serialize(a));
        }

        /// <summary>Anota ANTES de gravar; se já tinha anotação (o app caiu no meio), vale a mais antiga.</summary>
        static void AnotarAntes(ControleExtra c, IEnumerable<string> extras)
        {
            var a = LerAntes(); var k = c.Id + "|" + c.Perfil;
            if (!a.TryGetValue(k, out var m)) a[k] = m = new();
            foreach (var e in extras) if (!m.ContainsKey(e)) m[e] = Convert.ToHexString(c.Bruto[e]);
            GravarAntes(a);
        }
        static void Esquecer(ControleExtra c, string extra)
        {
            var a = LerAntes();
            if (a.TryGetValue(c.Id + "|" + c.Perfil, out var m) && m.Remove(extra)) GravarAntes(a);
        }

        /// <summary>A vigia da Segunda Tela chama a cada passada. jogo "" = nenhum emulador aberto; Emuladores = um emulador sem escolha por jogo.</summary>
        public static void Acompanhar(string jogo)
        {
            if (jogo != _jogoAberto)
            {
                _jogoAberto = jogo; _controlesAntes = Ligados();
                Task.Run(Tentar);
                return;
            }
            if (jogo.Length == 0)
            {
                // ainda falta devolver algo (o controle foi desligado antes do jogo fechar, ou o app caiu)
                if (Environment.TickCount64 < _proximaDevolucao) return;
                _proximaDevolucao = Environment.TickCount64 + 30000;
                if (File.Exists(ArqAntes)) Task.Run(Tentar);
                return;
            }
            // controle ligado no meio do jogo: aplica de novo
            int agora = Ligados(); bool novo = (agora & ~_controlesAntes) != 0; _controlesAntes = agora;
            if (novo) Task.Run(async () => { await Task.Delay(1500); if (_jogoAberto == jogo) Tentar(); });
        }
        static int Ligados() { int m = 0; for (int i = 0; i < 4; i++) if (GamepadService.Botoes(i, out _)) m |= 1 << i; return m; }
        static void Tentar() { try { Sincronizar(); } catch (Exception ex) { Log.Warn("Controles: " + ex.Message); } }

        /// <summary>
        /// Deixa cada controle como deve estar agora: com as funções do jogo e dos emuladores, ou, sem emulador aberto, como estava antes (o que a pessoa fez no programa do fabricante).
        /// Só grava o que está diferente. Devolve os controles que responderam.
        /// </summary>
        static List<string> Sincronizar()
        {
            var feitos = new List<string>();
            string copia = null;
            NaTela(() => copia = JsonSerializer.Serialize(Funcoes));
            var funcoes = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(copia);
            lock (_trava)
            {
                var jogo = _jogoAberto;
                if (LerAntes().Count == 0 && (jogo.Length == 0 || funcoes.Count == 0)) return feitos;
                foreach (var c in Procurar())
                {
                    // sobrou de outro perfil (trocado no meio do jogo): devolve
                    var a = LerAntes();
                    foreach (var k in a.Keys.Where(k => k.StartsWith(c.Id + "|") && k != c.Id + "|" + c.Perfil).ToList())
                    {
                        if (!int.TryParse(k.Split('|')[1], out int perfil)) { a.Remove(k); continue; }
                        ComCanal(c, canal => c.Gravar(canal, perfil, a[k].ToDictionary(x => x.Key, x => Convert.FromHexString(x.Value))));
                        a.Remove(k); GravarAntes(a);
                    }
                    if (c.SemPerfil || !c.PodeProgramar) continue;

                    var antes = a.TryGetValue(c.Id + "|" + c.Perfil, out var m) ? m : new();
                    var novos = new Dictionary<string, byte[]>(); var meus = new List<string>(); var devolver = new List<string>();
                    foreach (var x in c.Extras.Select(e => e.Id).Where(c.Bruto.ContainsKey))
                    {
                        var alvo = jogo.Length == 0 ? null : Funcao(funcoes, c, jogo, x) ?? Funcao(funcoes, c, Emuladores, x);
                        if (alvo is null or "?")
                        {
                            if (!antes.TryGetValue(x, out var hex)) continue;
                            devolver.Add(x); var b = Convert.FromHexString(hex);
                            if (!b.AsSpan().SequenceEqual(c.Bruto[x])) novos[x] = b;
                        }
                        else if (c.Alvo(x) != alvo) { novos[x] = c.Montar(x, alvo); meus.Add(x); }
                    }
                    if (novos.Count > 0)
                        ComCanal(c, canal => { GuardarCopia(c, canal); if (meus.Count > 0) AnotarAntes(c, meus); c.Gravar(canal, c.Perfil, novos); });
                    foreach (var x in devolver) Esquecer(c, x);
                    feitos.Add(c.Id);
                    if (novos.Count > 0) Log.Info($"Controles: {c.Nome}: " + string.Join(", ", novos.Keys.Select(x => x + "=" + (c.Traduzir(x, novos[x]) is { Length: > 0 } t ? t : "nenhum") + (devolver.Contains(x) ? " (devolvido)" : ""))));
                }
            }
            return feitos;
        }

        /// <summary>Programas de emuladores, em minúsculas. Vale o nome igual ou seguido de algo que não é letra: "pcsx2-qtx64-avx2", "xenia_canary".</summary>
        static readonly string[] Programas =
        {
            "cemu", "azahar", "citra", "lime3ds", "dolphin", "pcsx2", "duckstation", "ppsspp", "ppssppwindows", "ppssppqt", "retroarch", "rpcs3", "ryujinx", "eden", "citron", "yuzu", "suyu", "sudachi", "vita3k", "xenia", "xemu", "cxbxr",
            "shadps4", "shadps4qtlauncher", "mesen", "project64", "rmg", "simple64", "mupen64plus", "gopher64", "snes9x", "bsnes", "higan", "ares", "melonds", "desmume", "mgba", "visualboyadvance", "nestopia", "fceux", "emuhawk", "flycast", "redream", "demul",
            "epsxe", "mednafen", "mednaffe", "mame", "fbneo", "supermodel", "kega", "fusion", "blastem", "ymir", "yabause", "kronos", "scummvm",
        };
        /// <summary>Este programa é um emulador? nome = do processo, em minúsculas.</summary>
        public static bool EhEmulador(string nome) => Programas.Any(p => nome.StartsWith(p, StringComparison.Ordinal) && (nome.Length == p.Length || !char.IsLetter(nome[p.Length])));

        /// <summary>Nome curto de uma função, com as letras do controle escolhido no app. "–" = nenhuma.</summary>
        public static string Rotulo(string alvo) => alvo switch
        {
            "" => "–", "?" => "…", "LT" => AtalhosControle.Rotular("{LT}"), "RT" => AtalhosControle.Rotular("{RT}"), "Back" => "−", "Start" => "+",
            _ => Enum.TryParse<Botao>(alvo, out var b) ? AtalhosControle.Nome(b) : alvo
        };
        public static string Descricao(string alvo) => alvo switch
        {
            "" => "Sem função", "?" => "Feito no programa do controle", "Back" => "− (menos)", "Start" => "+ (mais)", "L3" => "Apertar o analógico esquerdo", "R3" => "Apertar o analógico direito",
            "Cima" => "Direcional para cima", "Baixo" => "Direcional para baixo", "Esq" => "Direcional para a esquerda", "Dir" => "Direcional para a direita", _ => "Botão " + Rotulo(alvo)
        };
    }
}
