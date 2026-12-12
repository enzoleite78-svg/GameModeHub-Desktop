// ======================================================================================================
//  ARQUIVO: Services/ControleHid.cs
//  Canal direto (HID) com um controle: achar os aparelhos ligados, mandar e receber mensagens de 64 bytes. E por aqui que o GameSir e o 8BitDo contam a bateria e guardam a funcao dos botoes extras (o XInput nao mostra nada disso).
//  Quem usa: ControlesExtras e os arquivos de cada controle (ControleG7Pro, ControleUltimate2). ICanalHid existe para os testes usarem um controle de mentira.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace GameModeHub.Services
{
    public interface ICanalHid : IDisposable
    {
        void Enviar(params byte[] inicio);
        /// <summary>A próxima mensagem do controle, ou null se passou o tempo.</summary>
        byte[] Receber(int ms);
    }

    public sealed class ControleHid : ICanalHid
    {
        #region Windows
        [StructLayout(LayoutKind.Sequential)] struct INTERFACE { public int Tam; public Guid Classe; public int Flags; public IntPtr Reservado; }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, byte[] caps);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr w, int f);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr d, ref Guid g, int i, ref INTERFACE x);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref INTERFACE x, IntPtr d, int n, out int precisa, IntPtr z);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint acesso, uint divide, IntPtr s, uint modo, uint flags, IntPtr t);
        #endregion

        public const int Tamanho = 64;
        readonly FileStream _f;
        byte[] _buf; Task<int> _lendo;

        ControleHid(SafeFileHandle h) => _f = new FileStream(h, FileAccess.ReadWrite, 1, true);

        /// <summary>Caminhos (em minúsculas) de todos os aparelhos HID ligados. O caminho traz o fabricante e o modelo: vid_3537&amp;pid_10b9.</summary>
        public static List<string> Caminhos()
        {
            var l = new List<string>();
            HidD_GetHidGuid(out var g);
            var s = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);   // só os presentes
            if (s == new IntPtr(-1)) return l;
            try
            {
                var d = new INTERFACE { Tam = Marshal.SizeOf<INTERFACE>() };
                for (int i = 0; SetupDiEnumDeviceInterfaces(s, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    SetupDiGetDeviceInterfaceDetail(s, ref d, IntPtr.Zero, 0, out int n, IntPtr.Zero);
                    if (n <= 0) continue;
                    var p = Marshal.AllocHGlobal(n);
                    try { Marshal.WriteInt32(p, IntPtr.Size == 8 ? 8 : 6); if (SetupDiGetDeviceInterfaceDetail(s, ref d, p, n, out _, IntPtr.Zero)) l.Add(Marshal.PtrToStringUni(p + 4).ToLowerInvariant()); }
                    finally { Marshal.FreeHGlobal(p); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(s); }
            return l;
        }

        /// <summary>Abre o canal de configuração. null = não é ele (a "página de uso" não bate) ou está ocupado. Não atrapalha o jogo nem o programa do fabricante.</summary>
        public static ControleHid Abrir(string caminho, params int[] paginas)
        {
            var h = CreateFile(caminho, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (h.IsInvalid) { h.Dispose(); return null; }
            bool serve = false;
            if (HidD_GetPreparsedData(h, out var p))
            {
                var c = new byte[64]; HidP_GetCaps(p, c); HidD_FreePreparsedData(p);
                serve = Array.IndexOf(paginas, BitConverter.ToUInt16(c, 2)) >= 0 && BitConverter.ToUInt16(c, 4) == Tamanho && BitConverter.ToUInt16(c, 6) == Tamanho;
            }
            if (!serve) { h.Dispose(); return null; }
            return new ControleHid(h);
        }

        public void Enviar(params byte[] inicio)
        {
            var m = new byte[Tamanho]; Array.Copy(inicio, m, Math.Min(inicio.Length, Tamanho));
            if (!_f.WriteAsync(m, 0, Tamanho).Wait(1000)) throw new IOException("o controle não aceitou a mensagem");
        }

        public byte[] Receber(int ms)
        {
            if (_lendo == null) { _buf = new byte[Tamanho]; _lendo = _f.ReadAsync(_buf, 0, Tamanho); }
            if (!_lendo.Wait(Math.Max(1, ms))) return null;   // a leitura continua valendo para a próxima chamada
            _lendo = null; return _buf;
        }

        public void Dispose() { try { _f.Dispose(); } catch { } try { _lendo?.ContinueWith(t => t.Exception); } catch { } }
    }
}
