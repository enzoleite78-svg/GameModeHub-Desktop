// ======================================================================================================
//  ARQUIVO: Services/HomeControle.cs
//  O botao HOME da Segunda Tela (3.4.37). O HOME do Switch nao sai do Switch; aqui um jeito facil de apertar no controle faz o papel dele: segurar o "menos" (ou os dois analogicos) por 1 segundo.
//  O botao Guia/HOME de um controle do PC tambem vale, e e o principal (3.4.39): um toque. O "menos" fica para o Switch e para controles em que o HOME nao chega ao PC. Le os QUATRO controles: o do Switch quase nunca e o primeiro. Quem chama: SegundaTelaService (so com um jogo aberto).
//  Teste sem controle: GMH_CONTROLE_TESTE=<arquivo> com o numero dos botoes apertados (mascara XInput) faz o papel do controle 1.
// ======================================================================================================
using System;
using System.Linq;
using System.Threading;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class HomeControle
    {
        public const string Menos = "menos", Analogicos = "analogicos", SoHome = "home";
        const int SegurarMs = 1000, GuiaMaxMs = 3000;
        const ushort Guia = (ushort)Botao.Guia;

        static string Modo => ConfigService.Atual.SegundaTela.Home;
        public static bool Ligado => Modo is Menos or Analogicos or SoHome;
        static ushort Combo => Modo switch { Analogicos => (ushort)(Botao.L3 | Botao.R3), Menos => (ushort)Botao.Back, _ => ushort.MaxValue };

        static readonly bool[] _livre = new bool[4];            // já soltou tudo desde a última vez
        static readonly DateTime[] _combo = new DateTime[4], _guia = new DateTime[4];

        // a leitura tem a sua própria linha de execução: a vigia para uns instantes ao listar os programas, e um toque curto se perderia
        static readonly object _trava = new();
        static readonly AutoResetEvent _pedido = new(false);
        static Thread _leitura;
        static long _usadoEm;

        static bool Ler(int i, out ushort b) { bool ok = GamepadService.Tudo(i, out int t, out _, out _); b = (ushort)t; return ok; }

        /// <summary>Esquece o que está apertado: só conta o que for apertado depois de soltar.</summary>
        public static void Reiniciar() { lock (_trava) { for (int i = 0; i < 4; i++) { _livre[i] = false; _combo[i] = _guia[i] = default; } _pedido.Reset(); } }

        /// <summary>Espera este tempo por um HOME. true = pediram. A leitura continua entre uma chamada e outra e se encerra sozinha quando ninguém chama mais.</summary>
        public static bool Esperar(int ms)
        {
            lock (_trava)
            {
                _usadoEm = Environment.TickCount64;
                if (_leitura == null) { Reiniciar(); _leitura = new Thread(Lendo) { IsBackground = true, Name = "GMH-Home" }; _leitura.Start(); }
            }
            return _pedido.WaitOne(ms);
        }

        static void Lendo()
        {
            while (true)
            {
                lock (_trava)
                {
                    if (Environment.TickCount64 - _usadoEm > 5000) { _leitura = null; return; }
                    try { if (Pediram()) _pedido.Set(); } catch (Exception ex) { Log.Warn("HOME: " + ex.Message); _leitura = null; return; }
                }
                Thread.Sleep(25);
            }
        }

        static bool Pediram()
        {
            var agora = DateTime.UtcNow;
            for (int i = 0; i < 4; i++)
            {
                if (!Ler(i, out var b)) { _livre[i] = false; _combo[i] = _guia[i] = default; continue; }
                if (!_livre[i]) { _livre[i] = b == 0; continue; }
                // Guia: um toque, ao soltar (segurar 3,5 s continua abrindo o Modo TV). Junto com outro botão é um atalho do app: não conta.
                if ((b & Guia) != 0) { if (b != Guia) _guia[i] = agora.AddHours(-1); else if (_guia[i] == default) _guia[i] = agora; }
                else if (_guia[i] != default)
                {
                    bool curto = (agora - _guia[i]).TotalMilliseconds < GuiaMaxMs; _guia[i] = default;
                    if (curto) return true;
                }
                // a sequência: exatamente esses botões, para não atrapalhar os atalhos do app
                if (b != Combo) _combo[i] = default;
                else if (_combo[i] == default) _combo[i] = agora;
                else if ((agora - _combo[i]).TotalMilliseconds >= SegurarMs) { _livre[i] = false; _combo[i] = default; return true; }
            }
            return false;
        }

        /// <summary>Antes de soltar o jogo: espera a pessoa tirar o dedo, senão o jogo recebe o A ou o B do menu.</summary>
        public static void EsperarSoltar()
        {
            for (int i = 0; i < 60; i++, Thread.Sleep(30))
                if (Enumerable.Range(0, 4).All(c => !Ler(c, out var b) || b == 0)) return;
        }

        public static string Texto => Modo == Analogicos ? "segure os dois analógicos por 1 segundo" : "segure o “−” (menos) por 1 segundo";
    }
}
