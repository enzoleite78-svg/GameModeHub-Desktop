// ======================================================================================================
//  ARQUIVO: Services/SilencioService.cs
//  Deixa MUDOS todos os programas do PC (menos o GameModeHub) enquanto a tela de escolha do addon "GamePad do Cemu" aparece, e devolve o som depois.
//  Usa o mudo por programa do mixer do Windows, nao o mudo geral (a musica da tela precisa tocar). So mexe em quem NAO estava mudo. Quem usa: CemuPadService.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GameModeHub.Core;
using NAudio.CoreAudioApi;

namespace GameModeHub.Services
{
    public static class SilencioService
    {
        private static readonly object _trava = new();
        private static readonly HashSet<string> _mudos = new();   // ids das sessões de som que NÓS deixamos mudas
        private static Thread _vigia;
        private static volatile bool _ligado;
        /// <summary>Chamado quando a lista de mudos cresce (o CemuPadService guarda em disco, para desfazer se o app cair).</summary>
        public static Action<List<string>> AoMudar;

        public static void Ligar()
        {
            if (_ligado) return;
            _ligado = true;
            Passar();
            // programas que começarem a tocar depois (o próprio Cemu reabrindo, por exemplo) também ficam mudos
            _vigia = new Thread(() => { while (_ligado) { Thread.Sleep(250); if (_ligado) Passar(); } }) { IsBackground = true, Name = "GMH-Silencio" };
            _vigia.Start();
        }

        /// <summary>Devolve o som a todos que nós deixamos mudos.</summary>
        public static void Desligar()
        {
            _ligado = false;
            _vigia?.Join(2000);
            _vigia = null;
            lock (_trava) { Devolver(_mudos, null); _mudos.Clear(); }
        }

        /// <summary>Devolve o som a um programa só (antes de fechá-lo: o Windows lembra do mudo na próxima vez que ele abrir).</summary>
        public static void Liberar(int pid) { lock (_trava) Devolver(_mudos, pid); }

        /// <summary>Desfaz um silêncio que sobrou de uma vez em que o app foi encerrado no meio.</summary>
        public static void Recuperar(IEnumerable<string> ids) { lock (_trava) Devolver(new HashSet<string>(ids), null); }

        private static void Passar()
        {
            int eu = Environment.ProcessId; bool novo = false;
            lock (_trava)
            {
                if (!_ligado) return;
                CadaSessao((s, pid) =>
                {
                    if (pid == eu || s.SimpleAudioVolume.Mute) return;
                    s.SimpleAudioVolume.Mute = true;
                    if (_mudos.Add(s.GetSessionInstanceIdentifier)) novo = true;
                });
                if (novo) AoMudar?.Invoke(_mudos.ToList());
            }
        }

        private static void Devolver(HashSet<string> ids, int? soPid)
        {
            if (ids.Count == 0) return;
            CadaSessao((s, pid) =>
            {
                if (soPid.HasValue && pid != soPid.Value) return;
                if (ids.Contains(s.GetSessionInstanceIdentifier)) s.SimpleAudioVolume.Mute = false;
            });
        }

        private static void CadaSessao(Action<AudioSessionControl, int> acao)
        {
            try
            {
                using var en = new MMDeviceEnumerator();
                foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                    try
                    {
                        var sm = d.AudioSessionManager;
                        sm.RefreshSessions();
                        var ses = sm.Sessions;
                        for (int i = 0; i < ses.Count; i++)
                            try { using var s = ses[i]; acao(s, (int)s.GetProcessID); } catch { }
                    }
                    catch (Exception ex) { Log.Warn("Silêncio: " + ex.Message); }
                    finally { d.Dispose(); }
            }
            catch (Exception ex) { Log.Warn("Silêncio: " + ex.Message); }
        }
    }
}
