// ======================================================================================================
//  ARQUIVO: GameModeSync/App/Programa.cs
//  Começo do app separado do GameModeSync: uma janela só, com a tela PainelSync (GameModeSync/Ui).
//  Uma janela por vez (se já estiver aberta, avisa e sai). Dados: Ambiente.PastaPadrao() — a mesma pasta que o
//  GameModeHub vai usar quando juntar. Teste em cópia separada: crie a pasta "data" ao lado do .exe (ou GMS_DADOS).
// ======================================================================================================
using System;
using System.Threading;
using System.Windows;
using GameModeSync.Ui;

namespace GameModeSync.App
{
    public static class Programa
    {
        public const string Versao = "0.2 beta";

        [STAThread]
        public static int Main()
        {
            var amb = new Ambiente(Ambiente.PastaPadrao(), "GameModeSync " + Versao);
            L.Usar(amb.Estado.Idioma);
            using var unico = new Mutex(true, "GameModeSync.Janela." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(amb.Pasta.ToLowerInvariant())))[..16], out bool primeiro);
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            if (!primeiro)
            {
                MessageBox.Show(L.T("O GameModeSync já está aberto."), "GameModeSync", MessageBoxButton.OK, MessageBoxImage.Information);
                return 0;
            }
            app.DispatcherUnhandledException += (_, e) =>
            {
                amb.Registro.Erro(L.F("Erro na tela: {0}", e.Exception.Message));
                MessageBox.Show(L.T("Aconteceu um erro, mas os seus saves não foram mexidos:") + "\n\n" + e.Exception.Message, "GameModeSync", MessageBoxButton.OK, MessageBoxImage.Warning);
                e.Handled = true;
            };
            var painel = new PainelSync(amb);
            var janela = new Window
            {
                Title = "GameModeSync " + Versao, Width = 940, Height = 760, MinWidth = 640, MinHeight = 480,
                Background = Estilo.Fundo, Content = painel, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            };
            janela.Closed += (_, _) => painel.Fechar();
            var foto = Environment.GetEnvironmentVariable("GMS_FOTO");   // só para teste: fotografa as telas e fecha
            if (!string.IsNullOrEmpty(foto)) janela.Loaded += async (_, _) => { await painel.Fotografar(foto); janela.Close(); };
            amb.Registro.Info(L.F("{0} aberto (dados em {1})", "GameModeSync " + Versao, amb.Pasta));
            return app.Run(janela);
        }
    }
}
