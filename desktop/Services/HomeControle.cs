// ======================================================================================================
//  ARQUIVO: Services/HomeControle.cs
//  O botao HOME da Segunda Tela (3.4.37). O HOME do Switch nao sai do Switch; aqui um jeito facil de apertar no controle faz o papel dele: segurar o "menos" (ou os dois analogicos) por 1 segundo.
//  O botao Guia/HOME de um controle do PC tambem vale (toque curto). Le os QUATRO controles: o do Switch quase nunca e o primeiro. Quem chama: SegundaTelaService (so com um jogo aberto).
//  Teste sem controle: GMH_CONTROLE_TESTE=<arquivo> com o numero dos botoes apertados (mascara XInput) faz o papel do controle 1.
// ======================================================================================================
using System;
using System.IO;
using System.Linq;
using System.Threading;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class HomeControle
    {
        public const string Menos = "menos", Analogicos = "analogicos";
        const int SegurarMs = 1000;
        const ushort Guia = (ushort)Botao.Guia;

        static string Modo => ConfigService.Atual.SegundaTela.Home;
        public static bool Ligado => Modo is Menos or Analogicos;
        static ushort Combo => Modo == Analogicos ? (ushort)(Botao.L3 | Botao.R3) : (ushort)Botao.Back;

        static readonly bool[] _livre = new bool[4];            // já soltou tudo desde a última vez
        static readonly DateTime[] _combo = new DateTime[4], _guia = new DateTime[4];
        static readonly string _teste = Environment.GetEnvironmentVariable("GMH_CONTROLE_TESTE") ?? "";
        static ushort _ultimo;

        // a leitura tem a sua própria linha de execução: a vigia para uns instantes ao listar os programas, e um toque curto se perderia
        static readonly object _trava = new();
        static readonly AutoResetEvent _pedido = new(false);
        static Thread _leitura;
        static long _usadoEm;

        static bool Ler(int i, out ushort b)
        {
            if (_teste == "") return GamepadService.Botoes(i, out b);
            if (i == 0) try { if (ushort.TryParse(File.ReadAllText(_teste).Trim(), out var v)) _ultimo = v; } catch { }   // arquivo sendo escrito: vale o último
            b = i == 0 ? _ultimo : (ushort)0;
            return i == 0;
        }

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
                // Guia: toque curto, ao soltar (segurar 3,5 s continua abrindo o Modo TV)
                if ((b & Guia) != 0) { if (_guia[i] == default) _guia[i] = agora; }
                else if (_guia[i] != default)
                {
                    bool curto = (agora - _guia[i]).TotalMilliseconds < SegurarMs; _guia[i] = default;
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
