// ======================================================================================================
//  ARQUIVO: (app Android) Core/Rede.cs
//  Descoberta do PC na rede (escuta o Beacon UDP) e Wake-on-LAN (pacote magico).
//  Visao geral do app: este celular controla o PC pela rede local (servidor Server/ControlServer.cs do GameModeHub-Desktop).
// ======================================================================================================
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Android.Content;
using Android.Net.Wifi;

namespace GameModeHubMobile.Core;

public class PcEncontrado
{
    public string Ip = "", Nome = "", Mac = "";
    public int Porta = 5050;
}

/// <summary>Acha o PC na rede pelo aviso UDP (porta 5051) que o GameModeHub manda a cada 2,5 s.</summary>
public static class Descoberta
{
    public static async Task Ouvir(Context ctx, Action<PcEncontrado> achou, CancellationToken ct)
    {
        WifiManager.MulticastLock trava = null;
        try
        {
            // CORREÇÃO: sem esta trava muitos celulares jogam fora os pacotes de broadcast
            var wifi = (WifiManager)ctx.ApplicationContext.GetSystemService(Context.WifiService);
            trava = wifi?.CreateMulticastLock("gmh-descoberta");
            trava?.SetReferenceCounted(false);
            trava?.Acquire();

            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, 5051));       // CORREÇÃO: dentro do try (antes a tarefa morria calada)
            udp.EnableBroadcast = true;
            while (!ct.IsCancellationRequested)
            {
                var r = await udp.ReceiveAsync(ct);
                var p = Encoding.UTF8.GetString(r.Buffer).Split('|');
                if (p.Length < 4 || p[0] != "GMH_SERVER") continue;
                if (!PcClient.EnderecoPermitido(p[1])) continue;
                achou(new PcEncontrado { Ip = p[1], Porta = int.TryParse(p[2], out var po) ? po : 5050, Nome = p[3], Mac = p.Length > 4 ? p[4] : "" });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Diag.Log("Descoberta: " + ex.Message); }
        finally { try { trava?.Release(); } catch { } }
    }
}

/// <summary>Liga o PC pela rede (Wake-on-LAN).</summary>
public static class Wol
{
    public static async Task<bool> Enviar(string mac, string ipPc)
    {
        var bytes = mac?.Replace(":", "").Replace("-", "").Trim() ?? "";
        if (bytes.Length != 12) return false;
        var m = Enumerable.Range(0, 6).Select(i => Convert.ToByte(bytes.Substring(i * 2, 2), 16)).ToArray();
        var pacote = new byte[102];
        for (int i = 0; i < 6; i++) pacote[i] = 0xFF;
        for (int i = 1; i <= 16; i++) Buffer.BlockCopy(m, 0, pacote, i * 6, 6);

        // MELHORIA: manda para o broadcast geral, para o da sub-rede do celular e para o "x.x.x.255" do PC, nas portas 7 e 9
        var destinos = new HashSet<IPAddress> { IPAddress.Broadcast };
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                    var ip = ua.Address.GetAddressBytes(); var mk = ua.IPv4Mask.GetAddressBytes(); var bc = new byte[4];
                    for (int i = 0; i < 4; i++) bc[i] = (byte)(ip[i] | ~mk[i]);
                    if (!IPAddress.IsLoopback(ua.Address)) destinos.Add(new IPAddress(bc));
                }
        }
        catch { }
        if (IPAddress.TryParse(ipPc, out var ipp) && ipp.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ipp.GetAddressBytes(); b[3] = 255; destinos.Add(new IPAddress(b));
        }
        try
        {
            using var udp = new UdpClient { EnableBroadcast = true };
            for (int rep = 0; rep < 3; rep++)
            {
                foreach (var d in destinos)
                    foreach (var porta in new[] { 9, 7 })
                        try { await udp.SendAsync(pacote, pacote.Length, new IPEndPoint(d, porta)); } catch { }
                await Task.Delay(120);
            }
            Diag.Log($"Wake-on-LAN enviado para {mac} ({destinos.Count} destinos)");
            return true;
        }
        catch (Exception ex) { Diag.Log("WOL: " + ex.Message); return false; }
    }

    /// <summary>Espera o PC responder depois do Wake-on-LAN (até 90 s).</summary>
    public static async Task<bool> EsperarLigar(PcInfo pc, CancellationToken ct)
    {
        var fim = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < fim && !ct.IsCancellationRequested)
        {
            if (await PcClient.Ping(pc.Ip, pc.Porta, 1500)) return true;
            try { await Task.Delay(2500, ct); } catch { break; }
        }
        return false;
    }
}
