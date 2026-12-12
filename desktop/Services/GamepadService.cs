// ======================================================================================================
//  ARQUIVO: Services/GamepadService.cs
//  Controle (XInput direto, slots 0-3): botoes, botao Guia, repeticao ao segurar, combos de botoes (atalhos), vibracao e sticks.
//  Dispara eventos de botao para quem assinar (GamepadNav, Modo TV, ModoMouseService, AtalhosControle). Propriedade Gravando desliga as acoes enquanto o editor de atalhos esta aberto.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    [Flags]
    public enum Botao : ushort
    {
        Cima = 0x0001, Baixo = 0x0002, Esq = 0x0004, Dir = 0x0008, Start = 0x0010, Back = 0x0020,
        L3 = 0x0040, R3 = 0x0080, LB = 0x0100, RB = 0x0200, Guia = 0x0400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000
    }

    /// <summary>XInput direto (sem SharpDX): qualquer controle (slots 0-3), botão Guia, repetição ao segurar, combos e vibração.</summary>
    public sealed class GamepadService : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct GAMEPAD { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
        [StructLayout(LayoutKind.Sequential)]
        struct STATE { public uint Packet; public GAMEPAD Pad; }
        [StructLayout(LayoutKind.Sequential)]
        struct BATTERY { public byte Type; public byte Level; }
        [StructLayout(LayoutKind.Sequential)]
        struct VIBRATION { public ushort Esquerdo; public ushort Direito; }

        [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern int GetStateEx(int slot, out STATE s);
        [DllImport("xinput1_4.dll")] static extern int XInputGetState(int slot, out STATE s);
        [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int slot, byte devType, out BATTERY b);
        [DllImport("xinput1_4.dll")] static extern int XInputSetState(int slot, ref VIBRATION v);

        public event Action<Botao> BotaoPressionado;     // com repetição ao segurar direcional
        public event Action<int> BateriaMudou;            // 0-100, -1 = desconhecido / cabo
        public event Action<bool> ConexaoMudou;
        public event Action<AtalhoControle> Atalho;       // NOVO 3.4.19: atalho configurável reconhecido
        /// <summary>Botões apertados agora (a tela usa para mostrar ao vivo e para gravar um atalho novo).</summary>
        public event Action<ushort> BotoesMudaram;
        /// <summary>true enquanto a tela está gravando um atalho: nada é executado.</summary>
        public volatile bool Gravando;

        private CancellationTokenSource _cts;
        private Task _loop;
        private volatile bool _conectado;
        private volatile int _slot = -1;
        public bool Conectado => _conectado;
        public int Bateria { get; private set; } = -1;
        public bool Pausado { get; set; }
        /// <summary>Se false, Vibrar() não faz nada (Controles → Vibrar).</summary>
        public bool VibracaoAtiva { get; set; } = true;

        public void Iniciar()
        {
            if (_loop != null) return;
            _cts = new CancellationTokenSource();
            _loop = Task.Run(() => Loop(_cts.Token));
        }

        private static int Ler(int slot, out STATE s)
        {
            try { return GetStateEx(slot, out s); }
            catch (EntryPointNotFoundException) { return XInputGetState(slot, out s); }
        }

        /// <summary>Botões apertados agora num controle qualquer (0 a 3), com o Guia. false = não tem controle ali.</summary>
        public const int LT = 0x10000, RT = 0x20000;
        static readonly string _teste = Environment.GetEnvironmentVariable("GMH_CONTROLE_TESTE") ?? "";
        static int _ultimoTeste;

        /// <summary>Tudo que está apertado num controle, com o Guia e os gatilhos (LT e RT), mais o analógico esquerdo. false = não tem controle ali. Teste: GMH_CONTROLE_TESTE (veja HomeControle).</summary>
        public static bool Tudo(int slot, out int b, out int lx, out int ly)
        {
            b = lx = ly = 0;
            if (_teste != "")
            {
                if (slot != 0) return false;
                try { if (int.TryParse(System.IO.File.ReadAllText(_teste).Trim(), out int v)) _ultimoTeste = v; } catch { }   // arquivo sendo escrito: vale o último
                b = _ultimoTeste; return true;
            }
            if (Ler(slot, out var s) != 0) return false;
            b = s.Pad.Buttons | (s.Pad.LT > 120 ? LT : 0) | (s.Pad.RT > 120 ? RT : 0); lx = s.Pad.LX; ly = s.Pad.LY;
            return true;
        }

        public static bool Botoes(int slot, out ushort b) { bool ok = Ler(slot, out var s) == 0; b = ok ? s.Pad.Buttons : (ushort)0; return ok; }

        /// <summary>NOVO 4.1: vibração curta de confirmação (como na v3).</summary>
        public void Vibrar(int ms = 180, ushort forca = 30000)
        {
            int s = _slot;
            if (s < 0 || !VibracaoAtiva) return;
            Task.Run(async () =>
            {
                try
                {
                    var v = new VIBRATION { Esquerdo = forca, Direito = forca };
                    XInputSetState(s, ref v);
                    await Task.Delay(ms);
                    var z = new VIBRATION();
                    XInputSetState(s, ref z);
                }
                catch { }
            });
        }

        private void Loop(CancellationToken ct)
        {
            int slot = -1;
            ushort anterior = 0;
            DateTime proxRepeticao = DateTime.MinValue; ushort repetindo = 0;
            DateTime proxBateria = DateTime.MinValue;
            ushort mascaraAtual = 0; DateTime mascaraDesde = DateTime.MinValue, proxRepeteAtalho = DateTime.MinValue;
            bool disparou = false, avisou = false;
            int ultBateria = -2;

            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (slot < 0)
                    {
                        for (int i = 0; i < 4; i++) if (Ler(i, out _) == 0) { slot = i; break; }
                        if (slot < 0)
                        {
                            if (_conectado) { _conectado = false; _slot = -1; Bateria = -1; ModoMouseService.Parar(); ConexaoMudou?.Invoke(false); }
                            Thread.Sleep(2000); continue;   // sem controle: quase zero CPU
                        }
                        _slot = slot; _conectado = true; ConexaoMudou?.Invoke(true); proxBateria = DateTime.MinValue; ultBateria = -2;
                    }

                    if (Ler(slot, out var st) != 0) { slot = -1; anterior = 0; ModoMouseService.Parar(); continue; }

                    ushort b = st.Pad.Buttons;
                    ushort novos = (ushort)(b & ~anterior);
                    var agora = DateTime.UtcNow;
                    if (b != anterior) BotoesMudaram?.Invoke(b);

                    // ---- atalhos configuráveis: o conjunto apertado precisa ser exatamente o do atalho ----
                    if (b != mascaraAtual) { mascaraAtual = b; mascaraDesde = agora; disparou = false; avisou = false; }
                    AtalhoControle atalho = null;
                    if (b != 0 && !Gravando && ConfigService.Atual.CombosControle)
                        atalho = AtalhosControle.Lista.ToArray().FirstOrDefault(a => a.Ligado && a.Botoes == b);
                    if (atalho != null)
                    {
                        var ms = (agora - mascaraDesde).TotalMilliseconds;
                        bool repete = AtalhosControle.Acao(atalho.Acao)?.Repete == true;
                        int espera = Math.Max(atalho.SegurarMs, 40);   // 40 ms: tempo de apertar os botões “juntos”
                        if (!avisou && atalho.SegurarMs >= 2500 && ms >= atalho.SegurarMs * 0.45) { avisou = true; Vibrar(90, 18000); }
                        if (!disparou && ms >= espera) { disparou = true; proxRepeteAtalho = agora.AddMilliseconds(450); Atalho?.Invoke(atalho); }
                        else if (disparou && repete && agora >= proxRepeteAtalho) { proxRepeteAtalho = agora.AddMilliseconds(170); Atalho?.Invoke(atalho); }
                    }
                    // LB+RB ou Select seguros = a pessoa está fazendo um atalho: não navega nem clica
                    bool atalhoEmUso = atalho != null || (b & (ushort)(Botao.LB | Botao.RB)) == (ushort)(Botao.LB | Botao.RB) || (b & (ushort)Botao.Back) != 0;

                    // ---- controle como mouse ----
                    if (Gravando || Pausado) ModoMouseService.Parar();
                    else ModoMouseService.Quadro(b, st.Pad.LX, st.Pad.LY, st.Pad.RX, st.Pad.RY, st.Pad.LT, st.Pad.RT, atalhoEmUso || TecladoVirtual.Aberto);

                    // ---- teclado na tela aberto: o controle escreve nele; senão, navega nas telas do GameModeHub ----
                    bool teclado = TecladoVirtual.Aberto;
                    void Enviar(Botao bt) { if (teclado) TecladoVirtual.Controle(bt); else BotaoPressionado?.Invoke(bt); }
                    // no teclado, LB e RB sozinhos são maiúsculas e símbolos
                    if (!atalhoEmUso && !Pausado && !Gravando && (teclado || !ModoMouseService.Ativo))
                    {
                        foreach (Botao bt in Enum.GetValues(typeof(Botao)))
                        {
                            if (bt == Botao.Guia) continue;
                            if ((novos & (ushort)bt) != 0) Enviar(bt);
                        }
                        // repetição dos direcionais
                        ushort dir = (ushort)(b & 0x000F);
                        if (dir != 0 && (novos & 0x000F) != 0) { repetindo = dir; proxRepeticao = agora.AddMilliseconds(380); }
                        else if (dir != 0 && dir == repetindo && agora >= proxRepeticao)
                        {
                            foreach (Botao bt in new[] { Botao.Cima, Botao.Baixo, Botao.Esq, Botao.Dir })
                                if ((dir & (ushort)bt) != 0) Enviar(bt);
                            proxRepeticao = agora.AddMilliseconds(90);
                        }
                        else if (dir == 0) repetindo = 0;
                    }
                    else repetindo = 0;

                    // bateria: a cada 30 s, não a cada 16 ms
                    if (agora >= proxBateria)
                    {
                        proxBateria = agora.AddSeconds(30);
                        ModoMouseService.CarregarJogos();
                        int nivel = -1;
                        if (XInputGetBatteryInformation(slot, 0, out var bat) == 0)
                            nivel = bat.Type switch { 1 => -1, 0 => -1, _ => bat.Level switch { 0 => 5, 1 => 33, 2 => 66, 3 => 100, _ => -1 } };
                        if (nivel != ultBateria) { ultBateria = nivel; Bateria = nivel; BateriaMudou?.Invoke(nivel); }
                    }
                    anterior = b;
                }
                catch (Exception ex) { Log.Error("Loop do controle", ex); Thread.Sleep(1000); }

                // 60 Hz com controle; a verificação de desconexão já dorme 2 s
                Thread.Sleep(16);
            }
            ModoMouseService.Parar();
        }

        public void Dispose()
        {
            try { _cts?.Cancel(); _loop?.Wait(500); } catch { }
            _cts?.Dispose();
        }
    }
}
