// ======================================================================================================
//  ARQUIVO: Views/Saves3dsView.cs
//  Tela "Saves do 3DS" da lateral (pagina montada em codigo, hospedada em PgSaves3ds/ConteudoSaves3ds do MainWindow.xaml).
//  Cartoes: SEU 3DS (aparelho pareado, endereco/porta/codigo para parear), PASTA DOS SAVES NO PC (achada sozinha ou escolhida), JOGOS ENCONTRADOS,
//  BACKUPS GUARDADOS (Restaurar devolve o save ao emulador, guardando o atual), SE VOCE FORMATAR O PC (zip com as configuracoes). Tudo em Services/Saves3dsService.cs.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Server;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    /// <summary>NOVO 3.4.22: tela "Saves do 3DS" — aparelho pareado, pasta do emulador, jogos, backups (restaurar) e cópia para formatar o PC.</summary>
    public sealed class Saves3dsView : StackPanel
    {
        private readonly Window _dono;
        private readonly Action<string> _irPara;

        public Saves3dsView(Window dono, Action<string> irPara)
        {
            _dono = dono; _irPara = irPara;
        }

        /// <summary>Chamado toda vez que a tela é aberta (e depois de cada ação).</summary>
        public void Atualizar()
        {
            Children.Clear();
            try { MontarAparelho(); MontarPasta(); MontarJogos(); MontarBackups(); MontarFormatar(); }
            catch (Exception ex) { Log.Error("Tela 3DS", ex); Children.Add(Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0))); }
        }

        // ================= aparelho =================
        private void MontarAparelho()
        {
            Children.Add(Rotulo("SEU 3DS"));
            var p = new StackPanel();
            var aparelhos = Saves3dsService.Aparelhos3ds();
            if (aparelhos.Count == 0)
                p.Children.Add(new TextBlock { Text = "Nenhum 3DS pareado ainda.", FontWeight = FontWeights.SemiBold });
            foreach (var a in aparelhos)
            {
                var linha = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var remover = Botao("Remover", "BtnTexto", () =>
                {
                    if (MessageBox.Show(_dono, $"Remover “{a.Nome}”? Ele não vai mais conseguir enviar saves (dá para parear de novo depois).", "GameModeHub", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    ConfigService.Atual.Pareados.RemoveAll(x => x.Token == a.Token); ConfigService.Salvar(true); Atualizar();
                });
                remover.Margin = new Thickness(0);
                DockPanel.SetDock(remover, Dock.Right);
                linha.Children.Add(remover);
                linha.Children.Add(new TextBlock { Text = $"✔ {a.Nome} · pareado em {a.Quando:dd/MM/yyyy HH:mm}", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                p.Children.Add(linha);
            }
            var ultimo = Saves3dsService.Backups().FirstOrDefault();
            p.Children.Add(Sub(ultimo == null ? "O PC ainda não gravou nenhum save vindo do 3DS." : $"Último save gravado no PC: {ultimo.Data:dd/MM/yyyy HH:mm}.", new Thickness(0, 4, 0, 0)));

            // dados para parear / usar no 3DS
            var ip = NetInfo.Principal()?.Ip?.ToString() ?? "(sem rede)";
            var codigo = App.Servidor?.CodigoPareamento ?? "------";
            var caixa = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 12, 0, 0), BorderThickness = new Thickness(1) };
            caixa.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            caixa.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            var dados = new StackPanel();
            dados.Children.Add(new TextBlock { Text = "Para parear no programa do 3DS, digite:", FontWeight = FontWeights.SemiBold });
            dados.Children.Add(new TextBlock { Margin = new Thickness(0, 6, 0, 0), FontSize = 15, Text = $"Endereço  {ip}      Porta  {ConfigService.Atual.Porta}      Código  {(codigo.Length == 6 ? codigo.Insert(3, " ") : codigo)}" });
            dados.Children.Add(Sub("O código troca sozinho a cada 10 minutos. O 3DS e o PC precisam estar no mesmo Wi-Fi.", new Thickness(0, 6, 0, 0)));
            caixa.Child = dados;
            p.Children.Add(caixa);

            var botoes = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            botoes.Children.Add(Botao("↻  Atualizar o código", "BtnSecundario", () => { App.Servidor?.RegenerarCodigo(); Atualizar(); }));
            botoes.Children.Add(Botao("⬇  Baixar o programa do 3DS", "BtnSecundario", () => Abrir($"https://github.com/{AppInfo.RepoGitHub}/releases/latest")));
            botoes.Children.Add(Botao("📱  Aba Celular", "BtnSecundario", () => _irPara?.Invoke("celular")));
            p.Children.Add(botoes);
            p.Children.Add(Sub("No 3DS, copie GameModeHub-3DS.3dsx para a pasta 3ds do cartão SD e abra pelo Homebrew Launcher. Ele usa os backups do Checkpoint.", new Thickness(0, 4, 0, 0)));
            Children.Add(Cartao(p));
        }

        // ================= pasta do emulador =================
        private void MontarPasta()
        {
            Children.Add(Rotulo("PASTA DOS SAVES NO PC"));
            var p = new StackPanel();
            var raiz = Saves3dsService.RaizTitulos(out var emu);
            var escolhida = !string.IsNullOrWhiteSpace(ConfigService.Atual.Saves3dsPasta);
            if (raiz == null)
            {
                p.Children.Add(new TextBlock { Text = "⚠ Não achei a pasta de saves do Azahar, Lime3DS nem Citra.", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                p.Children.Add(Sub("Abra o jogo uma vez no emulador (ele cria a pasta) ou escolha a pasta do emulador abaixo.", new Thickness(0, 4, 0, 0)));
            }
            else
            {
                p.Children.Add(new TextBlock { Text = $"{(escolhida ? "Pasta escolhida por você" : "Achada sozinha")} · {emu}", FontWeight = FontWeights.SemiBold });
                var caminho = new TextBox { Text = raiz, IsReadOnly = true, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
                p.Children.Add(caminho);
            }
            var botoes = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            botoes.Children.Add(Botao("📁  Escolher a pasta do emulador…", "BtnSecundario", Escolher));
            if (escolhida) botoes.Children.Add(Botao("↺  Achar sozinho", "BtnSecundario", () => { ConfigService.Atual.Saves3dsPasta = ""; ConfigService.Salvar(true); Atualizar(); }));
            if (raiz != null) botoes.Children.Add(Botao("📂  Abrir", "BtnSecundario", () => Abrir(raiz)));
            p.Children.Add(botoes);
            p.Children.Add(Sub("Pode escolher a pasta do emulador (ex.: …\\AppData\\Roaming\\Azahar), a “sdmc” ou a “title\\00040000”: o app procura o resto. Cada jogo é achado pelo código do Checkpoint; se o jogo nunca foi aberto no emulador, ele ainda não tem pasta.", new Thickness(0, 4, 0, 0)));
            Children.Add(Cartao(p));
        }

        private void Escolher()
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Escolha a pasta do emulador de 3DS (Azahar, Lime3DS ou Citra)", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            var atual = ConfigService.Atual.Saves3dsPasta;
            if (!string.IsNullOrWhiteSpace(atual) && Directory.Exists(atual)) dlg.SelectedPath = atual;
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var raiz = Saves3dsService.ResolverRaiz(dlg.SelectedPath);
            if (raiz == null)
            {
                MessageBox.Show(_dono, "Não achei saves de 3DS nessa pasta.\n\nEscolha a pasta do emulador (que tem a “sdmc” dentro) ou a “title\\00040000”.", "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ConfigService.Atual.Saves3dsPasta = dlg.SelectedPath; ConfigService.Salvar(true);
            ToastWindow.Mostrar("Pasta dos saves do 3DS", raiz, "🎮");
            Atualizar();
        }

        // ================= jogos =================
        private void MontarJogos()
        {
            Children.Add(Rotulo("JOGOS ENCONTRADOS NO EMULADOR"));
            var p = new StackPanel();
            var jogos = Saves3dsService.Jogos(out _, out var raiz);
            if (raiz == null) p.Children.Add(Sub("Sem pasta de saves, sem jogos para mostrar.", new Thickness(0)));
            else if (jogos.Count == 0) p.Children.Add(Sub("Nenhum jogo com save nessa pasta ainda.", new Thickness(0)));
            foreach (var j in jogos)
            {
                var linha = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var abrir = Botao("📂", "BtnIcone", () => Abrir(j.Pasta)); abrir.ToolTip = "Abrir a pasta do save"; abrir.Margin = new Thickness(0);
                DockPanel.SetDock(abrir, Dock.Right);
                linha.Children.Add(abrir);
                var txt = new StackPanel();
                txt.Children.Add(new TextBlock { Text = j.Nome.Length > 0 ? j.Nome : "Jogo sem nome (o nome aparece depois do primeiro envio pelo 3DS)", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                var det = $"código 0x{j.Curto} · {j.Arquivos} arquivo(s) · {Tamanho(j.Bytes)}" + (j.Modificado is { } m ? $" · mudou em {m:dd/MM/yyyy HH:mm}" : "");
                txt.Children.Add(Sub(det + (j.Subpastas ? " · com subpastas" : ""), new Thickness(0, 2, 0, 0)));
                linha.Children.Add(txt);
                p.Children.Add(linha);
            }
            Children.Add(Cartao(p));
        }

        // ================= backups =================
        private void MontarBackups()
        {
            Children.Add(Rotulo("BACKUPS GUARDADOS"));
            var p = new StackPanel();
            p.Children.Add(Sub("Antes de trocar um save, o PC copia o que estava lá para cá. Restaurar devolve aquele save ao emulador (e o atual vira outro backup, então dá para desfazer). Feche o emulador antes.", new Thickness(0, 0, 0, 10)));
            var backups = Saves3dsService.Backups();
            if (backups.Count == 0) p.Children.Add(Sub("Ainda não há backups.", new Thickness(0)));
            foreach (var b in backups.Take(25))
            {
                var linha = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var abrir = Botao("📂", "BtnIcone", () => Abrir(b.Pasta)); abrir.ToolTip = "Abrir a pasta do backup"; abrir.Margin = new Thickness(0);
                var restaurar = Botao("↩  Restaurar", "BtnSecundario", () => Restaurar(b)); restaurar.Margin = new Thickness(0, 0, 8, 0);
                restaurar.IsEnabled = b.Arquivos > 0;
                DockPanel.SetDock(abrir, Dock.Right); DockPanel.SetDock(restaurar, Dock.Right);
                linha.Children.Add(abrir); linha.Children.Add(restaurar);
                var txt = new StackPanel();
                txt.Children.Add(new TextBlock { Text = (b.Nome.Length > 0 ? b.Nome : "Jogo 0x" + b.Id.Substring(0, 5)) + $" · {b.Data:dd/MM/yyyy HH:mm}", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                txt.Children.Add(Sub(b.Arquivos == 0 ? "vazio (o jogo ainda não tinha save no emulador)" : $"{b.Arquivos} arquivo(s) · {Tamanho(b.Bytes)}", new Thickness(0, 2, 0, 0)));
                linha.Children.Add(txt);
                p.Children.Add(linha);
            }
            if (backups.Count > 25) p.Children.Add(Sub($"Mostrando os 25 mais novos de {backups.Count}. Os outros estão na pasta de backups.", new Thickness(0, 4, 0, 0)));
            var abrirTudo = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            abrirTudo.Children.Add(Botao("📂  Abrir a pasta de backups", "BtnSecundario", () => { Directory.CreateDirectory(Saves3dsService.PastaBackups); Abrir(Saves3dsService.PastaBackups); }));
            p.Children.Add(abrirTudo);
            Children.Add(Cartao(p));
        }

        private void Restaurar(Saves3dsService.BackupInfo b)
        {
            var nome = b.Nome.Length > 0 ? b.Nome : "0x" + b.Id.Substring(0, 5);
            if (MessageBox.Show(_dono, $"Devolver ao emulador o save de “{nome}” de {b.Data:dd/MM/yyyy HH:mm}?\n\nO save que está no emulador agora vira um backup novo (dá para desfazer).", "GameModeHub — Restaurar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var r = Saves3dsService.Restaurar(b.Pasta);
            ToastWindow.Mostrar(r.ok ? "Save restaurado" : "Não consegui restaurar", r.resumo, r.ok ? "↩" : "⚠");
            Atualizar();
        }

        // ================= formatar o PC =================
        private void MontarFormatar()
        {
            Children.Add(Rotulo("SE VOCÊ FORMATAR O PC"));
            var p = new StackPanel();
            p.Children.Add(Sub("1.  Saves dos jogos: ficam na nuvem do EmuSync (e os backups do Checkpoint, no cartão SD do 3DS). No PC novo, ligue o EmuSync e informe a pasta do emulador.", new Thickness(0)));
            p.Children.Add(Sub("2.  Configurações (modos, atalhos, temas, celular e 3DS pareados, backups dos saves do 3DS): salve a cópia abaixo num pen drive ou na nuvem.", new Thickness(0, 6, 0, 0)));
            p.Children.Add(Sub("3.  No PC novo: instale o GameModeHub, feche-o e extraia o zip dentro de %APPDATA%\\GameModeHub (o LEIA-ME dentro do zip explica). Se não restaurar o zip, é só parear o 3DS de novo (SELECT no programa dele).", new Thickness(0, 6, 0, 0)));
            var botoes = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            botoes.Children.Add(Botao("💾  Salvar a cópia completa…", "BtnPrimario", SalvarCopia));
            p.Children.Add(botoes);
            p.Children.Add(Sub("A cópia contém os códigos de pareamento do celular e do 3DS: guarde-a em lugar seguro e não a compartilhe. Ela não inclui os arquivos grandes que o app baixa sozinho.", new Thickness(0, 4, 0, 0)));
            Children.Add(Cartao(p));
        }

        private void SalvarCopia()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Cópia do GameModeHub (*.zip)|*.zip", FileName = $"GameModeHub-copia-{DateTime.Now:yyyy-MM-dd}.zip", Title = "Salvar a cópia das configurações" };
            if (dlg.ShowDialog(_dono) != true) return;
            var r = Saves3dsService.ExportarConfiguracoes(dlg.FileName);
            ToastWindow.Mostrar(r.ok ? "Cópia salva" : "Não consegui salvar", r.ok ? Path.GetFileName(dlg.FileName) : r.resumo, r.ok ? "💾" : "⚠");
        }

        // ================= peças =================
        private static string Tamanho(long b) => b >= 1024 * 1024 ? $"{b / 1048576.0:0.0} MB" : b >= 1024 ? $"{b / 1024.0:0.#} KB" : $"{b} B";

        private static void Abrir(string alvo)
        {
            try { Process.Start(new ProcessStartInfo(alvo) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Error("Abrir " + alvo, ex); }
        }

        private static TextBlock Rotulo(string t) { var x = new TextBlock { Text = t }; x.SetResourceReference(StyleProperty, "Rotulo"); return x; }
        private static TextBlock Sub(string t, Thickness m) { var x = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = m }; x.SetResourceReference(StyleProperty, "Sub"); return x; }
        private static Border Cartao(UIElement c) { var b = new Border { Child = c }; b.SetResourceReference(StyleProperty, "Card"); return b; }
        private static Button Botao(string texto, string estilo, Action acao)
        {
            var b = new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) };
            b.SetResourceReference(StyleProperty, estilo);
            b.Click += (s, e) => acao();
            return b;
        }
    }
}
