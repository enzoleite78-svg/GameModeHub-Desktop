// ======================================================================================================
//  ARQUIVO: Services/ControleUltimate2.cs
//  8BitDo Ultimate 2 Wireless (receptor 2.4G ou cabo, chave no modo X/PC): bateria e funcao dos 4 botoes extras (PL/PR atras, L4/R4 ao lado do LB/RB), gravada DENTRO do controle.
//  Protocolo descoberto e documentado pelo projeto aberto MiguelSanzBr/8bitdo-ultimate2-linux (licenca MIT); o codigo daqui e nosso. Pergunta: 81 04 + comando, sub, tamanho, crc, total, posicao. Resposta: 02 04.
//  O controle tem 3 perfis proprios e o "de fabrica" (sem perfil), que NAO aceita mudancas: nesse caso criamos o perfil 1 com tudo igual ao normal e a pessoa aperta o botao de perfil do controle.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace GameModeHub.Services
{
    public sealed class ControleUltimate2 : ControleExtra
    {
        public const int Tam = 1592, Pedaco = 45;
        const uint Ligado = 0x20200911;
        readonly bool _receptor;

        public static bool Serve(string caminho) => caminho.Contains("vid_2dc8") && (caminho.Contains("pid_6013") || caminho.Contains("pid_310b"));
        public static ICanalHid Abrir(string caminho) => ControleHid.Abrir(caminho, 0xFFA0, 0xFF7A);
        public ControleUltimate2(string caminho) { _receptor = caminho.Contains("pid_6013"); NoCabo = !_receptor; }

        public override string Id => "ultimate2";
        public override string Nome => "8BitDo Ultimate 2";
        public override BotaoExtra[] Extras { get; } = { new("L4", false, true), new("R4", false, false), new("PL", true, true), new("PR", true, false) };
        static readonly Dictionary<string, int> Lugar = new() { ["PR"] = 18, ["PL"] = 19, ["L4"] = 20, ["R4"] = 21 };   // posição na lista de 22 botões
        static readonly Dictionary<string, uint> Codigos = new()
        {
            ["Start"] = 0x1, ["L3"] = 0x2, ["R3"] = 0x4, ["Back"] = 0x8, ["X"] = 0x10, ["Y"] = 0x20, ["Dir"] = 0x40, ["Esq"] = 0x80, ["Baixo"] = 0x100, ["Cima"] = 0x200,
            ["LB"] = 0x400, ["RB"] = 0x800, ["B"] = 0x1000, ["A"] = 0x2000, ["LT"] = 0x4000, ["RT"] = 0x8000
        };
        static int Onde(int perfil, string extra) => 224 + 92 * (perfil - 1) + 4 + 4 * Lugar[extra];

        internal override bool Ler(ICanalHid c)
        {
            if (_receptor)
            {
                // quem responde aqui é o controle, não o receptor: sem resposta = controle desligado
                var r = Esperar(c, 300, x => x[0] == 2 && x[1] == 4 && x[4] == 0x21 && x[5] == 1, 0x81, 4, 0x21, 1, 0, 0, 6);
                if (r == null) return false;
                if (r[18] is > 0 and <= 100) Bateria = r[18];
            }
            var d = LerTudo(c);
            if (d == null) { PodeProgramar = false; return Bateria >= 0; }   // so a bateria
            int slot = BitConverter.ToUInt16(d, 18);
            SemPerfil = !Pronto(d, slot);
            Perfil = SemPerfil ? 0 : slot + 1;
            foreach (var x in Extras) Bruto[x.Id] = SemPerfil ? new byte[4] : d.Skip(Onde(Perfil, x.Id)).Take(4).ToArray();
            return true;
        }

        static uint U(byte[] d, int o) => BitConverter.ToUInt32(d, o);
        static bool Pronto(byte[] d, int slot) => slot is >= 0 and <= 2 && U(d, 4 * slot) == Ligado && U(d, 224 + 92 * slot) == Ligado;

        internal override byte[] Montar(string extra, string alvo) => BitConverter.GetBytes(alvo.Length == 0 ? 0u : Codigos[alvo]);

        public override string Traduzir(string extra, byte[] b)
        {
            if (b == null || b.Length != 4) return "?";
            uint v = BitConverter.ToUInt32(b);
            return v is 0 or 0xFFFFFFFF ? "" : Codigos.FirstOrDefault(k => k.Value == v).Key ?? "?";
        }

        internal override void Gravar(ICanalHid c, int perfil, Dictionary<string, byte[]> novos)
        {
            if (perfil is < 1 or > 3) throw new InvalidOperationException("sem perfil");
            Escrever(c, novos.Select(n => (Onde(perfil, n.Key), n.Value)).ToList());
        }

        internal override byte[] Copia(ICanalHid c) => LerTudo(c);

        /// <summary>Sem perfil próprio ativo. Se já existe um, só diz qual ligar; senão cria o perfil 1 igual ao controle de fábrica.</summary>
        internal override string Preparar(ICanalHid c)
        {
            var d = LerTudo(c) ?? throw new IOException("o controle parou de responder");
            for (int s = 0; s < 3; s++) if (Pronto(d, s)) return Frase(s + 1);
            int modo = BitConverter.ToUInt16(d, 16);
            Escrever(c, PerfilNovo(d, modo));
            return "Criei o perfil 1 no seu controle, com os botões normais. " + Frase(1);
        }
        static string Frase(int n) => $"Aperte o botão de perfil do controle até acender a luz do perfil {n}. Depois escolha o botão de novo.";

        /// <summary>Os mesmos valores que o programa da 8BitDo usa num perfil novo. A marca "perfil ligado" vai por último.</summary>
        internal static List<(int onde, byte[] b)> PerfilNovo(byte[] d, int modo)
        {
            var l = new List<(int, byte[])>();
            byte[] N(params uint[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
            byte[] F(params byte[] b) => N(Ligado).Concat(b).ToArray();
            bool sw = modo == 0; byte g = (byte)(sw ? 77 : 0);
            l.Add((20, Encoding.BigEndianUnicode.GetBytes("GameModeHub").Concat(new byte[32]).Take(32).ToArray()));
            l.Add((116, N(Ligado, BitConverter.SingleToUInt32Bits(1f), BitConverter.SingleToUInt32Bits(1f))));
            l.Add((152, F(17, 128, 17, 128)));
            l.Add((176, F(g, 255, g, 255)));
            l.Add((200, N(Ligado, 0)));
            var letras = sw ? new[] { "B", "A", "Y", "X" } : new[] { "A", "B", "X", "Y" };
            var mapa = letras.Concat(new[] { "LB", "RB", "LT", "RT", "L3", "R3", "Back", "Start" }).Select(k => Codigos[k]).Append(sw ? 0x400000u : 0x10000u).Append(0x20000u)
                .Concat(new[] { "Cima", "Baixo", "Esq", "Dir" }.Select(k => Codigos[k])).Concat(new uint[4]).ToArray();
            l.Add((224, N(Ligado).Concat(N(mapa)).ToArray()));
            var macros = new byte[216]; N(Ligado).CopyTo(macros, 0);
            for (int i = 0; i < 4; i++) macros[8 + 52 * i + 32] = (byte)modo;
            l.Add((500, macros));
            l.Add((1148, F(1, 100, 1, 100)));
            l.Add((1172, N(0x20190000)));                                   // giroscópio desligado
            l.Add((1181, new byte[] { 10, 40 }));
            l.Add((1208, N(Ligado, 0x260032, 0x084E50)));                   // luzes
            l.Add((1244, N(Ligado, 0xCC6200, 0xCC0000).Append((byte)7).ToArray()));
            l.Add((1292, N(Ligado).Concat(N(Enumerable.Repeat(0x7E3200u, 24).ToArray())).ToArray()));
            l.Add((0, N(Ligado)));
            return l;
        }

        // ---------- conversa ----------
        static ushort Crc(byte[] d)
        {
            ushort c = 0xFFFF;
            foreach (var x in d) { c ^= x; for (int i = 0; i < 8; i++) c = (ushort)((c & 1) != 0 ? (c >> 1) ^ 0xA001 : c >> 1); }
            return c;
        }

        static byte[] Mensagem(ushort cmd, ushort sub, byte[] dados, int total, int onde, bool crc = true)
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m);
            w.Write((byte)0x81); w.Write((byte)4); w.Write(cmd); w.Write(sub); w.Write((ushort)dados.Length); w.Write(crc ? Crc(dados) : (ushort)0); w.Write(total); w.Write(onde); w.Write(dados);
            return m.ToArray();
        }

        static byte[] Esperar(ICanalHid c, int ms, Func<byte[], bool> certa, params byte[] pergunta)
        {
            c.Enviar(pergunta);
            for (int t = Environment.TickCount, passou; (passou = Environment.TickCount - t) < ms;)
                if (c.Receber(ms - passou) is { } r && certa(r)) return r;
            return null;
        }

        /// <summary>Joga fora respostas atrasadas: o Ultimate 2 nem sempre diz de qual pedido é a resposta.</summary>
        static void Esvaziar(ICanalHid c) { for (int i = 0; i < 50 && c.Receber(20) != null; i++) { } }

        static bool Resposta(byte[] r, int cmd) => r[0] == 2 && r[1] == 4 && r[2] == 4 && r[3] == 0 && (r[4] | r[5] << 8) == cmd;

        static byte[] LerTudo(ICanalHid c)
        {
            var d = new byte[Tam];
            for (int o = 0, falhas = 0; o < Tam;)
            {
                int n = Math.Min(Pedaco, Tam - o);
                var r = Esperar(c, 400, x => Resposta(x, 2), Mensagem(2, 0, new byte[n], Tam, o));
                int veio = r == null ? 0 : Math.Min(n, r[6] | r[7] << 8);
                if (veio == 0) { if (++falhas >= (o == 0 ? 3 : 8)) return null; Esvaziar(c); continue; }
                falhas = 0; Array.Copy(r, 18, d, o, veio); o += veio;
            }
            return d;
        }

        static void Escrever(ICanalHid c, List<(int onde, byte[] b)> partes)
        {
            Esperar(c, 400, x => Resposta(x, 7), Mensagem(7, 0, Array.Empty<byte>(), 0, 0, false));   // pausa os avisos de botão durante a gravação
            try
            {
                foreach (var (onde, b) in partes)
                    for (int o = 0, falhas = 0; o < b.Length;)
                    {
                        int n = Math.Min(Pedaco, b.Length - o);
                        var r = Esperar(c, 500, x => Resposta(x, 1), Mensagem(1, 0, b.Skip(o).Take(n).ToArray(), Tam, onde + o));
                        int foi = r == null ? 0 : Math.Min(n, r[6] | r[7] << 8);
                        if (foi == 0) { if (++falhas >= 8) throw new IOException("o controle não aceitou a gravação"); Esvaziar(c); continue; }
                        falhas = 0; o += foi;
                    }
                Thread.Sleep(100);
                if (Esperar(c, 4000, x => Resposta(x, 6), Mensagem(6, 0x123, Array.Empty<byte>(), 0, 0, false)) == null) throw new IOException("o controle não confirmou a gravação");
            }
            finally { try { Esperar(c, 400, x => Resposta(x, 7), Mensagem(7, 1, Array.Empty<byte>(), 0, 0, false)); } catch { } }
            var d = LerTudo(c) ?? throw new IOException("não consegui conferir a gravação");
            if (partes.Any(p => !d.Skip(p.onde).Take(p.b.Length).SequenceEqual(p.b))) throw new IOException("o controle não guardou a mudança");
        }
    }
}
