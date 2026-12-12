// ======================================================================================================
//  ARQUIVO: Services/ControleG7Pro.cs
//  GameSir G7 Pro 8K (todas as edicoes, cabo ou receptor): bateria e funcao dos 4 botoes extras (L4/R4 atras, L5/R5 ao lado do LB/RB). A funcao fica gravada DENTRO do controle, no mesmo lugar que o GameSir Connect usa.
//  Mensagens (comecam com 15; respostas com 16): 9 = versao, 11 = perfil ativo, 4 = ler perfil, 3 = gravar perfil. A mensagem 18 chega sozinha com a bateria (byte 36) e se esta carregando (byte 35).
//  Perfil = 1070 bytes: nome 32, opcoes 32, 16 botoes x 7, e os 4 extras x 169 (a partir do 176). So mexemos em 6 bytes do extra: ligado, 3 funcoes, "trava" e macro.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GameModeHub.Services
{
    public sealed class ControleG7Pro : ControleExtra
    {
        static readonly string[] Modelos = { "10b7", "10b9", "10cd", "10ce", "10c5", "10c6", "10fd", "10fe", "10c7", "10c8", "10c9", "10ca", "10cb", "10cc", "1032", "1033", "1034", "1035", "10fb", "10fc" };
        static readonly string[] NoFio = { "10b7", "10cd", "10c5", "10fd", "10c7", "10c9", "10cb", "1032", "1034", "10fb" };
        public const int TamPerfil = 1070, Pedaco = 58, TamBruto = 6;

        public static bool Serve(string caminho) => caminho.Contains("vid_3537") && Modelos.Any(m => caminho.Contains("pid_" + m));
        public static ICanalHid Abrir(string caminho) => caminho == ControleDeArquivo.Caminho ? new ControleDeArquivo() : ControleHid.Abrir(caminho, 0xFFF0);
        public ControleG7Pro(string caminho) => NoCabo = NoFio.Any(m => caminho.Contains("pid_" + m));

        public override string Id => "g7pro";
        public override string Nome => "GameSir G7 Pro 8K";
        // a ordem dentro do perfil é L4, R4, L5, R5 (códigos 17, 18, 31, 32)
        public override BotaoExtra[] Extras { get; } = { new("L5", false, true), new("R5", false, false), new("L4", true, true), new("R4", true, false) };
        static readonly Dictionary<string, (int ordem, byte codigo)> Lugar = new() { ["L4"] = (0, 17), ["R4"] = (1, 18), ["L5"] = (2, 31), ["R5"] = (3, 32) };
        static readonly Dictionary<string, byte> Codigos = new()
        {
            ["Cima"] = 1, ["Baixo"] = 2, ["Esq"] = 3, ["Dir"] = 4, ["LB"] = 5, ["RB"] = 6, ["L3"] = 7, ["R3"] = 8, ["A"] = 9, ["B"] = 10, ["X"] = 11, ["Y"] = 12, ["Back"] = 14, ["Start"] = 15, ["LT"] = 19, ["RT"] = 20
        };
        static int Onde(string extra) => 176 + 169 * Lugar[extra].ordem + 2;

        internal override bool Ler(ICanalHid c)
        {
            var r = Pedir(c, 12, _ => true, 15, 11);
            if (r == null) return false;
            Perfil = r[2] is >= 1 and <= 4 ? r[2] : 1;
            // a bateria vem na mensagem de estado, que o controle manda sozinho depois de qualquer pergunta
            for (int t = Environment.TickCount, passou; (passou = Environment.TickCount - t) < 600;)
                if (c.Receber(600 - passou) is { } e && e[0] == 18) { if (e[36] <= 100) Bateria = e[36]; Carregando = e[35] != 0; break; }
            foreach (var x in Extras) Bruto[x.Id] = LerBytes(c, Perfil, Onde(x.Id), TamBruto);
            return true;
        }

        internal override byte[] Montar(string extra, string alvo)
        {
            // "nenhum" = ele mesmo: é como o controle vem de fábrica (os jogos não veem o botão). O último byte desliga a macro, que teria preferência.
            byte v = alvo.Length == 0 ? Lugar[extra].codigo : Codigos[alvo];
            return new byte[] { 1, v, 0, 0, 0, 0 };
        }

        public override string Traduzir(string extra, byte[] b)
        {
            if (b == null || b.Length != TamBruto) return "?";
            if ((b[5] & 1) != 0 || b[2] != 0 || b[3] != 0) return "?";   // macro ou combinação feita no GameSir Connect
            if ((b[0] & 1) == 0 || b[1] == 0 || b[1] == Lugar[extra].codigo) return "";
            return Codigos.FirstOrDefault(k => k.Value == b[1]).Key ?? "?";
        }

        internal override void Gravar(ICanalHid c, int perfil, Dictionary<string, byte[]> novos)
        {
            foreach (var (extra, b) in novos) EscreverBytes(c, perfil, Onde(extra), b);
            foreach (var (extra, b) in novos)
                if (!LerBytes(c, perfil, Onde(extra), TamBruto).SequenceEqual(b)) throw new IOException("o controle não guardou a mudança");
        }

        internal override byte[] Copia(ICanalHid c)
        {
            var tudo = new byte[TamPerfil];
            for (int o = 0; o < TamPerfil; o += Pedaco) LerBytes(c, Perfil, o, Math.Min(Pedaco, TamPerfil - o)).CopyTo(tudo, o);
            return tudo;
        }

        static byte[] Pedir(ICanalHid c, byte resposta, Func<byte[], bool> certa, params byte[] pergunta)
        {
            for (int vez = 0; vez < 4; vez++)
            {
                c.Enviar(pergunta);
                for (int t = Environment.TickCount, passou; (passou = Environment.TickCount - t) < 350;)
                    if (c.Receber(350 - passou) is { } r && r[0] == 16 && r[1] == resposta && certa(r)) return r;
            }
            return null;
        }

        static byte[] LerBytes(ICanalHid c, int perfil, int onde, int n)
        {
            var r = Pedir(c, 5, x => x[2] == perfil && x[3] * 256 + x[4] == onde, 15, 4, (byte)perfil, (byte)(onde >> 8), (byte)onde, (byte)n);
            if (r == null) throw new IOException("o controle parou de responder");
            return r.Skip(6).Take(n).ToArray();
        }

        static void EscreverBytes(ICanalHid c, int perfil, int onde, byte[] b)
        {
            var m = new byte[] { 15, 3, (byte)perfil, (byte)(onde >> 8), (byte)onde, (byte)b.Length }.Concat(b).ToArray();
            if (Pedir(c, 6, x => x[2] != 1, m) == null) throw new IOException("o controle não confirmou a gravação");   // 1 = ocupado: tenta de novo
        }
    }

    /// <summary>Teste sem controle: GMH_EXTRAS_TESTE=&lt;perfil.bin&gt; faz o papel de um G7 Pro (o arquivo tem os 1070 bytes do perfil e recebe as mudanças). Bateria: GMH_EXTRAS_BATERIA.</summary>
    public sealed class ControleDeArquivo : ICanalHid
    {
        public static readonly string Arquivo = Environment.GetEnvironmentVariable("GMH_EXTRAS_TESTE") ?? "";
        public const string Caminho = "teste#vid_3537&pid_10b9";
        readonly Queue<byte[]> _fila = new();

        public void Enviar(params byte[] m)
        {
            var r = new byte[64]; r[0] = 16;
            if (m[1] == 11) { r[1] = 12; r[2] = 1; }
            else if (m[1] == 4) { r[1] = 5; Array.Copy(m, 2, r, 2, 4); Array.Copy(File.ReadAllBytes(Arquivo), m[3] * 256 + m[4], r, 6, m[5]); }
            else if (m[1] == 3) { var d = File.ReadAllBytes(Arquivo); Array.Copy(m, 6, d, m[3] * 256 + m[4], m[5]); File.WriteAllBytes(Arquivo, d); r[1] = 6; }
            _fila.Enqueue(r);
            var e = new byte[64]; e[0] = 18; e[36] = byte.TryParse(Environment.GetEnvironmentVariable("GMH_EXTRAS_BATERIA"), out var b) ? b : (byte)72; _fila.Enqueue(e);
        }
        public byte[] Receber(int ms) { if (_fila.Count > 0) return _fila.Dequeue(); System.Threading.Thread.Sleep(5); return null; }
        public void Dispose() { }
    }
}
