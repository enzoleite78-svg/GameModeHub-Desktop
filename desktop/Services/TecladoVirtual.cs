// ======================================================================================================
//  ARQUIVO: Services/TecladoVirtual.cs
//  Abre/fecha o teclado na tela proprio do app (Views/TecladoWindow.cs). NAO use osk.exe (o app nao consegue fecha-lo por causa do UIPI).
// ======================================================================================================
using System;
using System.Windows;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    /// <summary>
    /// NOVO 3.4.19: abre/fecha o teclado na tela (Select + X).
    /// É um teclado do próprio GameModeHub: o clássico do Windows (osk) não deixa o app fechá-lo, e o de toque
    /// não abre por programa em versões novas do Windows. Este não rouba o foco e se usa direto pelo controle.
    /// </summary>
    public static class TecladoVirtual
    {
        private static TecladoWindow _janela;
        private static volatile bool _aberto;

        public static bool Aberto => _aberto;

        public static void Alternar()
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (_janela != null) { _janela.Close(); return; }
                    _janela = new TecladoWindow();
                    _janela.Closed += (s, e) => { _janela = null; _aberto = false; };
                    _janela.Show();
                    _aberto = true;
                }
                catch (Exception ex) { _janela = null; _aberto = false; Log.Error("Teclado na tela", ex); }
            }));
        }

        /// <summary>Botão do controle enquanto o teclado está aberto.</summary>
        public static void Controle(Botao b) =>
            Application.Current?.Dispatcher.BeginInvoke(new Action(() => _janela?.Controle(b)));
    }
}
