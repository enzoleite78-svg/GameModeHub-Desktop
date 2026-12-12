// ======================================================================================================
//  ARQUIVO: Services/ControlesExtras.cs
//  Bateria dos controles e botoes extras (os de tras e os dois pequenos de cima) do menu HOME (3.4.38). Como no Switch 2: a pessoa escolhe o botao extra e aperta o botao que ele deve imitar; vale so para aquele jogo ou para todos.
//  A funcao e gravada dentro do controle (ControleG7Pro, ControleUltimate2). "So neste jogo": grava quando o jogo abre e DEVOLVE o que estava quando ele fecha; o que falta devolver fica em <dados>\controles\antes.json (o controle pode ter sido desligado antes).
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
        static string ChaveDe(ControleExtra c, string jogo) => c.Id + "|" + jogo;
        public static bool SoNesteJogo(ControleExtra c, string jogo, string extra) => jogo.Length > 0 && Funcoes.TryGetValue(ChaveDe(c, jogo), out var m) && m.ContainsKey(extra);

        /// <summary>Muda um botão extra. jogo "" = vale sempre (fica no controle). Erro = exceção com a mensagem para a pessoa.</summary>
        public static void Definir(ControleExtra c, string jogo, string extra, string alvo)
        {
            lock (_trava)
            {
                var novo = new Dictionary<string, byte[]> { [extra] = c.Montar(extra, alvo) };
                ComCanal(c, canal =>
                {
                    if (!c.Ler(canal)) throw new IOException("o controle está desligado");
                    if (c.SemPerfil) throw new InvalidOperationException("sem perfil");
                    GuardarCopia(c, canal);
                    if (jogo.Length > 0) AnotarAntes(c, new[] { extra });
                    else Esquecer(c, extra);
                    c.Gravar(canal, c.Perfil, novo);
                });
                c.Bruto[extra] = novo[extra];
            }
            Log.Info($"Controles: {c.Nome}, {extra} = {(alvo.Length == 0 ? "nenhum" : alvo)}{(jogo.Length > 0 ? " (só neste jogo)" : " (sempre)")}");
            NaTela(() =>
            {
                foreach (var k in Funcoes.Keys.Where(k => jogo.Length > 0 ? k == ChaveDe(c, jogo) : k == ChaveDe(c, _jogoAberto)).ToList()) { Funcoes[k].Remove(extra); if (Funcoes[k].Count == 0) Funcoes.Remove(k); }
                if (jogo.Length > 0) { if (!Funcoes.TryGetValue(ChaveDe(c, jogo), out var m)) Funcoes[ChaveDe(c, jogo)] = m = new(); m[extra] = alvo; }
                ConfigService.Salvar(true);
            });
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

        // ---------- por jogo ----------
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

        /// <summary>A vigia da Segunda Tela chama a cada passada. jogo "" = nenhum jogo aberto.</summary>
        public static void Acompanhar(string jogo)
        {
            if (jogo != _jogoAberto)
            {
                _jogoAberto = jogo; _controlesAntes = Ligados();
                Task.Run(() => { if (jogo.Length == 0) Devolver(); else Aplicar(jogo); });
                return;
            }
            if (jogo.Length == 0)
            {
                // ainda falta devolver algo (o controle foi desligado antes do jogo fechar, ou o app caiu)
                if (Environment.TickCount64 < _proximaDevolucao) return;
                _proximaDevolucao = Environment.TickCount64 + 30000;
                if (File.Exists(ArqAntes)) Task.Run(Devolver);
                return;
            }
            // controle ligado no meio do jogo: aplica de novo
            int agora = Ligados(); bool novo = (agora & ~_controlesAntes) != 0; _controlesAntes = agora;
            if (novo) Task.Run(async () => { await Task.Delay(1500); if (_jogoAberto == jogo) Aplicar(jogo); });
        }
        static int Ligados() { int m = 0; for (int i = 0; i < 4; i++) if (GamepadService.Botoes(i, out _)) m |= 1 << i; return m; }

        static void Aplicar(string jogo)
        {
            try
            {
                Dictionary<string, Dictionary<string, string>> meus = null;
                NaTela(() => meus = Funcoes.Where(f => f.Key.EndsWith("|" + jogo)).ToDictionary(f => f.Key, f => new Dictionary<string, string>(f.Value)));
                lock (_trava)
                {
                    if (LerAntes().Count > 0) DevolverJa();   // sobrou de outro jogo
                    if (meus.Count == 0) return;
                    foreach (var c in Procurar())
                    {
                        if (c.SemPerfil || !c.PodeProgramar || !meus.TryGetValue(ChaveDe(c, jogo), out var m)) continue;
                        var novos = m.Where(x => c.Bruto.ContainsKey(x.Key) && x.Value != "?" && c.Alvo(x.Key) != x.Value).ToDictionary(x => x.Key, x => c.Montar(x.Key, x.Value));
                        if (novos.Count == 0) continue;
                        ComCanal(c, canal => { GuardarCopia(c, canal); AnotarAntes(c, novos.Keys); c.Gravar(canal, c.Perfil, novos); });
                        Log.Info($"Controles: {c.Nome}: botões deste jogo aplicados ({string.Join(", ", m.Select(x => x.Key + "=" + (x.Value == "" ? "nenhum" : x.Value)))})");
                    }
                }
            }
            catch (Exception ex) { Log.Warn("Controles: aplicar: " + ex.Message); }
        }

        /// <summary>Devolve as funções de antes do jogo. Se o controle está desligado, tenta de novo depois.</summary>
        public static void Devolver()
        {
            if (!File.Exists(ArqAntes)) return;
            try { lock (_trava) if (_jogoAberto.Length == 0) DevolverJa(); } catch (Exception ex) { Log.Warn("Controles: devolver: " + ex.Message); }
        }
        static void DevolverJa()
        {
            var a = LerAntes();
            foreach (var c in Procurar())
                foreach (var k in a.Keys.Where(k => k.StartsWith(c.Id + "|")).ToList())
                {
                    if (!int.TryParse(k.Split('|')[1], out int perfil) || a[k].Count == 0) continue;
                    ComCanal(c, canal => c.Gravar(canal, perfil, a[k].ToDictionary(x => x.Key, x => Convert.FromHexString(x.Value))));
                    a[k].Clear(); GravarAntes(a);
                    Log.Info($"Controles: {c.Nome}: botões de antes do jogo devolvidos");
                }
        }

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
