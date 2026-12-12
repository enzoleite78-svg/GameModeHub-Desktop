// ======================================================================================================
//  ARQUIVO: Services/SilencioService.cs
//  Mudo por programa no mixer do Windows, usado pela Segunda Tela: so o EMULADOR fica mudo durante a escolha (3.4.35; antes era o PC todo). Nunca mexe no mudo geral nem na saida de som.
//  Mutar = deixa mudo e diz o que mudou. Recuperar = desfaz (a lista fica em gamepad-cemu\\estado.json, para o caso de o app cair). Conferir = conserta emulador que ficou mudo de outra vez. Quem usa: SegundaTelaService.
// ======================================================================================================
using System;
using System.Collections.Generic;
using GameModeHub.Core;
using NAudio.CoreAudioApi;

namespace GameModeHub.Services
{
    public static class SilencioService
    {
        /// <summary>Deixa um programa mudo. Devolve os ids do que NÓS mudamos (o que a pessoa já tinha deixado mudo fica de fora).</summary>
        public static List<string> Mutar(int pid)
        {
            var l = new List<string>();
            CadaSessao(s =>
            {
                if ((int)s.GetProcessID != pid || s.SimpleAudioVolume.Mute) return;
                s.SimpleAudioVolume.Mute = true;
                l.Add(s.GetSessionInstanceIdentifier);
            });
            return l;
        }

        /// <summary>Tira o mudo dos programas desta lista (ids de sessões do mixer do Windows).</summary>
        public static void Recuperar(IEnumerable<string> ids)
        {
            var lista = new HashSet<string>(ids);
            CadaSessao(s => { if (lista.Contains(s.GetSessionInstanceIdentifier)) s.SimpleAudioVolume.Mute = false; });
        }

        /// <summary>Procura estes programas no mixer e tira o mudo deles. achou = algum já apareceu no mixer.</summary>
        public static (bool achou, bool estavaMudo) Conferir(ICollection<int> pids)
        {
            bool achou = false, mudo = false;
            CadaSessao(s =>
            {
                if (!pids.Contains((int)s.GetProcessID)) return;
                achou = true;
                if (!s.SimpleAudioVolume.Mute) return;
                s.SimpleAudioVolume.Mute = false; mudo = true;
            });
            return (achou, mudo);
        }

        private static void CadaSessao(Action<AudioSessionControl> acao)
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
                            try { using var s = ses[i]; acao(s); } catch { }
                    }
                    catch (Exception ex) { Log.Warn("Devolver som: " + ex.Message); }
                    finally { d.Dispose(); }
            }
            catch (Exception ex) { Log.Warn("Devolver som: " + ex.Message); }
        }
    }
}
