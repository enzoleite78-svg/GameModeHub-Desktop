// ======================================================================================================
//  ARQUIVO: MainWindow.Lite.cs
//  SO NA EDICAO LITE: esconde Aparencia/Addons/HDR/COR e poe Claro/Escuro em Geral; stubs dos handlers do XAML que a Lite nao tem. Entra no build apenas com -p:Lite=true.
// ======================================================================================================
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub
{
    /// <summary>
    /// NOVO 3.4.16: o que só existe na edição Lite (este arquivo não entra na Padrão).
    /// Interface limpa: sem Addons, HDR por jogo, cores, papel de parede e Aparência; só tema claro ou escuro, em Geral.
    /// </summary>
    public partial class MainWindow
    {
        private void PrepararLite()
        {
            // 3.4.28: a Lite não tem nada de saves/nuvem (nem EmuSync, nem Saves do 3DS): é para ser simples.
            // 3.4.29: "HDR nos jogos" voltou (coisa de videogame, combina com o GameModeOn)
            foreach (var el in new UIElement[] { NavNuvem, NavSegundaTela, TxtOpcoes, ConteudoOpcoes, NavSaves3ds, NavAddons, NavAparencia, TxtNavAddons, PainelNavAddons, PainelCores })
                el.Visibility = Visibility.Collapsed;
            // 3.4.28: na tela a Lite se chama "GameModeOn" (AppInfo.Nome)
            Title = AppInfo.Nome;
            TxtNomeLateral.Text = AppInfo.Nome;
            TxtSubInicio.Text = "Escolha como quer jogar. O " + AppInfo.Nome + " cuida de telas, áudio e programas.";
            TxtCriadoPor.Text = AppInfo.Nome + " foi criado por";
            BtnSair.Content = "⏻  Fechar o " + AppInfo.Nome;
            // o rótulo "COR" do editor de modo some junto com as bolinhas
            if (PainelCores.Parent is Panel editor)
            {
                int i = editor.Children.IndexOf(PainelCores);
                if (i > 0 && editor.Children[i - 1] is TextBlock rotulo) rotulo.Visibility = Visibility.Collapsed;
            }
            // a escolha Claro/Escuro vai para o topo de Geral (a tela Aparência não existe na Lite)
            if (PgGeral.Content is Panel geral && PainelTemas.Parent is Panel antigo)
            {
                antigo.Children.Remove(PainelTemas);
                var rotulo = new TextBlock { Text = "TEMA" };
                rotulo.SetResourceReference(StyleProperty, "Rotulo");
                geral.Children.Insert(1, rotulo);
                geral.Children.Insert(2, PainelTemas);
            }
        }

        private void CarregarAparencia()
        {
            PainelTemas.Children.Clear();
            var atual = ThemeService.TemaAtual == "Light" ? "Light" : "Dark";
            foreach (var (id, nome) in new[] { ("Dark", "🌙  Escuro"), ("Light", "☀  Claro") })
            {
                var rb = new RadioButton { Style = (Style)FindResource("Segmento"), GroupName = "tema", Content = nome, Tag = id, IsChecked = atual == id, MinWidth = 120 };
                rb.Checked += (s, e) =>
                {
                    ConfigService.Atual.Tema = (string)((RadioButton)s).Tag;
                    ThemeService.AplicarTema(ConfigService.Atual.Tema);
                    ConfigService.Salvar(true);
                };
                PainelTemas.Children.Add(rb);
            }
        }

        // a tela de Addons continua no XAML (compartilhado), mas escondida: estes eventos não fazem nada na Lite
        private void MostrarAddon(string id) { }
        private void CarregarAddons() { }
        private void TxtCriador_Click(object sender, MouseButtonEventArgs e) { }
        private void BtnImportarAddon_Click(object sender, RoutedEventArgs e) { }
        private void BtnAtualizarLoja_Click(object sender, RoutedEventArgs e) { }
        private void BtnPastaAddons_Click(object sender, RoutedEventArgs e) { }
        private void BtnRecolherAddons_Click(object sender, RoutedEventArgs e) { }
    }
}