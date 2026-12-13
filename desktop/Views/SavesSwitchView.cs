// ======================================================================================================
//  ARQUIVO: Views/SavesSwitchView.cs
//  Aba "Saves do Switch" da tela Sincronizar na nuvem (3.4.41, so na Padrao, montada em codigo).
//  Cartoes: SEU SWITCH (parear e baixar o programa), EMULADOR NO PC (achado sozinho ou escolhido, e o usuario dele), SAVES RECEBIDOS (colocar no emulador, abrir pasta),
//  SAVES QUE ESTAVAM NO EMULADOR (voltar um save trocado). As regras ficam em Services/SavesSwitchService.cs.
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
    public sealed class SavesSwitchView : StackPanel
    {
        private readonly Window _dono;
        private SavesSwitchService.Emulador _emu;

        private string _visto = "";      // como estava quando a tela foi montada

        public SavesSwitchView(Window dono)
        {
            _dono = dono;
            // o Switch pareou ou mandou um save: a tela se monta de novo sozinha
            var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            relogio.Tick += (s, e) => { if (IsVisible && Estado() != _visto) Atualizar(); };
            Loaded += (s, e) => relogio.Start(); Unloaded += (s, e) => relogio.Stop();
        }
        private static string Estado() => SavesSwitchService.Mudancas + "|" + string.Join(",", SavesSwitchService.Aparelhos().Select(a => a.Token));

        /// <summary>Chamado toda vez que a aba é aberta (e depois de cada ação).</summary>
        public void Atualizar()
        {
            _visto = Estado(); Children.Clear();
            try { _emu = SavesSwitchService.AcharEmulador(); MontarAparelho(); MontarEmulador(); MontarRecebidos(); MontarBackups(); }
            catch (Exception ex) { Log.Error("Tela Switch", ex); Children.Add(Peca.Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0))); }
        }

        private void MontarAparelho()
        {
            Children.Add(Peca.Rotulo("SEU SWITCH"));
            var p = new StackPanel();
            var aparelhos = SavesSwitchService.Aparelhos();
            if (aparelhos.Count == 0) p.Children.Add(Peca.Forte("Nenhum Switch pareado ainda.", 14));
            foreach (var a in aparelhos)
            {
                var remover = Peca.Botao("Remover", "BtnTexto", () =>
                {
                    if (MessageBox.Show(_dono, $"Remover “{a.Nome}”? Ele não vai mais conseguir enviar saves (dá para parear de novo depois).", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    ConfigService.Atual.Pareados.RemoveAll(x => x.Token == a.Token); ConfigService.Salvar(true); Atualizar();
                });
                p.Children.Add(Linha($"✔ {a.Nome}", $"pareado em {a.Quando:dd/MM/yyyy HH:mm}", remover));
            }
            var dados = new StackPanel();
            dados.Children.Add(Peca.Texto("O Switch acha este PC sozinho. Nele, digite só este código:"));
            var numero = Peca.Vivo(Peca.CodigoParear, 26); numero.FontWeight = FontWeights.SemiBold; numero.Margin = new Thickness(0, 4, 0, 0);
            dados.Children.Add(numero);
            dados.Children.Add(Peca.Sub($"Se ele não achar o PC: endereço {NetInfo.Principal()?.Ip?.ToString() ?? "(sem rede)"}, porta {ConfigService.Atual.Porta}. O código troca a cada 10 minutos, e os dois precisam estar na mesma rede.", new Thickness(0, 4, 0, 0)));
            var caixa = new Border { Child = dados, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 10, 0, 0), BorderThickness = new Thickness(1) };
            caixa.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); caixa.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            p.Children.Add(caixa);
            p.Children.Add(Botoes(
                Peca.Botao("↻  Atualizar", "BtnSecundario", Atualizar),
                Peca.Botao("⬇  Baixar o programa do Switch", "BtnSecundario", () => Abrir($"https://github.com/{AppInfo.RepoGitHub}/releases/latest"))));
            p.Children.Add(Peca.Sub("Copie GameModeHub-Switch.nro para a pasta switch do cartão SD e abra pelo menu homebrew. Precisa de um Switch desbloqueado (Atmosphère). O programa só lê o save do jogo, nunca altera.", new Thickness(0, 4, 0, 0)));
            Children.Add(Peca.Cartao(p));
        }

        private void MontarEmulador()
        {
            Children.Add(Peca.Rotulo("EMULADOR DE SWITCH NESTE PC (OPCIONAL)"));
            var p = new StackPanel();
            if (_emu == null)
            {
                p.Children.Add(Peca.Forte("Nenhum achado. Os saves ficam guardados no PC mesmo assim.", 14));
                p.Children.Add(Peca.Sub("Se você usar o Eden (ou Citron), abra-o uma vez e volte aqui: o app acha sozinho e passa a colocar os saves nele. Versão portátil: escolha a pasta abaixo. O Ryujinx guarda de outro jeito e ainda não funciona.", new Thickness(0, 4, 0, 0)));
            }
            else
            {
                p.Children.Add(Peca.Forte(_emu.Nome + (_emu.Escolhido != null ? " · usuário " + _emu.Escolhido.Nome : ""), 14));
                if (_emu.Erro.Length > 0) p.Children.Add(Peca.Texto("⚠ " + char.ToUpper(_emu.Erro[0]) + _emu.Erro.Substring(1) + ".", new Thickness(0, 4, 0, 0)));
                if (_emu.Perfis.Count > 1)
                {
                    var lista = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                    foreach (var u in _emu.Perfis)
                    {
                        var rb = new RadioButton { Content = u.Nome, GroupName = "perfilSwitch", IsChecked = u.Pasta == _emu.Escolhido?.Pasta };
                        rb.SetResourceReference(StyleProperty, "Segmento");
                        rb.Click += (s, e) => { ConfigService.Atual.SavesSwitchPerfil = u.Pasta; ConfigService.Salvar(true); Atualizar(); };
                        lista.Children.Add(rb);
                    }
                    p.Children.Add(lista);
                }
                p.Children.Add(Peca.Sub(_emu.PastaSaves, new Thickness(0, 4, 0, 0)));
            }
            var b = Botoes(Peca.Botao("📁  Escolher a pasta do emulador…", "BtnSecundario", Escolher));
            if (ConfigService.Atual.SavesSwitchPasta.Length > 0) b.Children.Add(Peca.Botao("↺  Achar sozinho", "BtnSecundario", () => { ConfigService.Atual.SavesSwitchPasta = ConfigService.Atual.SavesSwitchPerfil = ""; ConfigService.Salvar(true); Atualizar(); }));
            p.Children.Add(b);
            Children.Add(Peca.Cartao(p));
        }

        private void Escolher()
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Escolha a pasta do emulador de Switch (Eden, Citron…)", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            if (SavesSwitchService.ResolverNand(dlg.SelectedPath) == null)
            {
                MessageBox.Show(_dono, "Não achei a pasta “nand” aí dentro.\n\nEscolha a pasta do emulador (na versão portátil, a que tem a pasta “user”). Se ele nunca foi aberto, abra uma vez antes.", AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ConfigService.Atual.SavesSwitchPasta = dlg.SelectedPath; ConfigService.Atual.SavesSwitchPerfil = ""; ConfigService.Salvar(true);
            Atualizar();
        }

        private void MontarRecebidos()
        {
            Children.Add(Peca.Rotulo("SAVES RECEBIDOS DO SWITCH"));
            var p = new StackPanel();
            var jogos = SavesSwitchService.Jogos();
            if (jogos.Count == 0) p.Children.Add(Peca.Sub("Nenhum ainda. No programa do Switch, escolha um jogo e aperte A."));
            foreach (var j in jogos)
            {
                var v = j.Versoes[0];
                var lado = new StackPanel { Orientation = Orientation.Horizontal };
                if (_emu != null) lado.Children.Add(Peca.Botao("Colocar no " + _emu.Nome, "BtnSecundario", () => Colocar(v)));
                var abrir = Peca.Botao("📂", "BtnIcone", () => Abrir(Path.GetDirectoryName(v.Pasta))); abrir.ToolTip = "Abrir a pasta das cópias"; lado.Children.Add(abrir);
                p.Children.Add(Linha(j.Nome, $"{v.Data:dd/MM/yyyy HH:mm} · {v.Info.Usuario} · {v.Info.Arquivos} arquivo(s) · {Tamanho(v.Info.Bytes)}" + (j.Versoes.Count > 1 ? $" · {j.Versoes.Count} cópias" : ""), lado));
            }
            p.Children.Add(Peca.Sub("Ficam as 10 cópias mais novas de cada jogo, por usuário do Switch.", new Thickness(0, 4, 0, 0)));
            Children.Add(Peca.Cartao(p));
        }

        private void MontarBackups()
        {
            var backups = SavesSwitchService.Backups();
            if (backups.Count == 0) return;
            Children.Add(Peca.Rotulo("SAVES QUE ESTAVAM NO EMULADOR"));
            var p = new StackPanel();
            p.Children.Add(Peca.Sub("Antes de trocar um save, o app copia o que estava lá para cá. “Voltar” devolve aquele save (e o atual vira outro backup).", new Thickness(0, 0, 0, 10)));
            foreach (var v in backups.Take(25))
            {
                var lado = new StackPanel { Orientation = Orientation.Horizontal };
                if (_emu != null) lado.Children.Add(Peca.Botao("↩  Voltar", "BtnSecundario", () => Colocar(v)));
                var abrir = Peca.Botao("📂", "BtnIcone", () => Abrir(v.Pasta)); abrir.ToolTip = "Abrir a pasta"; lado.Children.Add(abrir);
                p.Children.Add(Linha(v.Info.Jogo, $"{v.Data:dd/MM/yyyy HH:mm} · {v.Info.Arquivos} arquivo(s) · {Tamanho(v.Info.Bytes)}", lado));
            }
            Children.Add(Peca.Cartao(p));
        }

        private void Colocar(SavesSwitchService.Versao v)
        {
            if (MessageBox.Show(_dono, $"Colocar no {_emu.Nome} o save de “{v.Info.Jogo}” de {v.Data:dd/MM/yyyy HH:mm}?\n\nO save que está no emulador agora vai para o backup (dá para desfazer).", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                var (estado, texto) = SavesSwitchService.Colocar(v, true);
                ToastWindow.Mostrar(estado == "trocado" ? "Save no emulador" : "Não coloquei o save", texto, estado == "trocado" ? "🎮" : "⚠");
            }
            catch (Exception ex) { Log.Error("Colocar save do Switch", ex); ToastWindow.Mostrar("Não coloquei o save", ex.Message, "⚠"); }
            Atualizar();
        }

        // ================= peças =================
        private static WrapPanel Botoes(params Button[] bs) { var w = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) }; foreach (var b in bs) w.Children.Add(b); return w; }

        private static DockPanel Linha(string titulo, string detalhe, FrameworkElement lado)
        {
            var d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            lado.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(lado, Dock.Right); d.Children.Add(lado);
            var t = new StackPanel(); t.Children.Add(Peca.Forte(titulo, 13.5)); t.Children.Add(Peca.Sub(detalhe, new Thickness(0, 2, 0, 0)));
            d.Children.Add(t);
            return d;
        }

        private static string Tamanho(long b) => b >= 1024 * 1024 ? $"{b / 1048576.0:0.0} MB" : b >= 1024 ? $"{b / 1024.0:0.#} KB" : $"{b} B";
        private static void Abrir(string alvo) { try { Process.Start(new ProcessStartInfo(alvo) { UseShellExecute = true }); } catch (Exception ex) { Log.Error("Abrir " + alvo, ex); } }
    }
}
