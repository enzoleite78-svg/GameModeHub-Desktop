// ======================================================================================================
//  ARQUIVO: MainWindow.Addons.cs
//  Parte da janela principal (partial): creditos e easter egg, tela de Addons (instalados, importar .gmhaddon, loja) e criacao das abas dos addons na lateral.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GameModeHub.Core;
using GameModeHub.Services;
using GameModeHub.Views;

namespace GameModeHub
{
    /// <summary>NOVO 4.3: créditos, cobrinha secreta, loja de addons e abas dos addons.</summary>
    public partial class MainWindow
    {
        // ================= CRÉDITOS + SEGREDO =================
        private int _cliquesCriador;
        private DateTime _ultimoCliqueCriador;

        private void TxtCriador_Click(object sender, MouseButtonEventArgs e)
        {
            var agora = DateTime.Now;
            if ((agora - _ultimoCliqueCriador).TotalSeconds > 2.5) _cliquesCriador = 0;
            _ultimoCliqueCriador = agora;
            _cliquesCriador++;

            if (TxtCriador.RenderTransform is ScaleTransform st)
            {
                var anim = new DoubleAnimation(1.12, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = new QuadraticEase() };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
            }

            if (_cliquesCriador >= 10)
            {
                _cliquesCriador = 0;
                TxtSegredo.Visibility = Visibility.Collapsed;
                new CobrinhaWindow { Owner = this }.Show();
                return;
            }
            if (_cliquesCriador >= 6)
            {
                int faltam = 10 - _cliquesCriador;
                TxtSegredo.Text = faltam == 1 ? "🤫 só mais um…" : $"🤫 faltam {faltam}…";
                TxtSegredo.Visibility = Visibility.Visible;
            }
        }

        // ================= ABAS DOS ADDONS NA BARRA LATERAL =================
        private readonly Dictionary<string, AddonPageView> _paginasAddon = new();

        private void MontarNavAddons()
        {
            PainelNavAddons.Children.Clear();
            // NOVO 4.4: os "direcionados" ficam na tela Aparência. 3.4.27: o EmuSync (addon com componente) fica dentro de
            // "Sincronizar na nuvem" (Views/NuvemView.cs), não na lateral.
            var comAba = AddonService.Instalados.Where(a => a.AbaPropria && !EhMotorNuvem(a)).ToList();
            TxtNavAddons.Visibility = comAba.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            AplicarRecolherAddons();
            foreach (var a in comAba)
            {
                var rb = new RadioButton
                {
                    Style = (Style)FindResource("NavItem"), GroupName = "nav", Tag = "addon:" + a.Id,
                    Content = $"{a.Icone}   {a.Nome}", ToolTip = string.IsNullOrWhiteSpace(a.Descricao) ? a.Nome : a.Descricao,
                    IsChecked = _pagina == "addon:" + a.Id
                };
                rb.Checked += Nav_Checked;
                PainelNavAddons.Children.Add(rb);
            }
        }

        /// <summary>3.4.27: o addon oficial com programa integrado (EmuSync) mora na tela "Sincronizar na nuvem".</summary>
        internal static bool EhMotorNuvem(AddonManifest a) => a != null && a.Oficial && a.Componente != null;

        private void BtnRecolherAddons_Click(object sender, RoutedEventArgs e)
        {
            ConfigService.Atual.AddonsRecolhidos = !ConfigService.Atual.AddonsRecolhidos;
            ConfigService.Salvar(true);
            AplicarRecolherAddons();
        }

        private void AplicarRecolherAddons()
        {
            bool recolhido = ConfigService.Atual.AddonsRecolhidos;
            PainelNavAddons.Visibility = recolhido ? Visibility.Collapsed : Visibility.Visible;
            TxtNavAddonsSeta.Text = (recolhido ? "▸" : "▾") + "  MEUS ADDONS";
            TxtNavAddons.ToolTip = recolhido ? "Mostrar os addons na lateral" : "Esconder os addons da lateral";
        }

        /// <summary>NOVO 4.4: addons com "destino": "aparencia" (ex.: Temas+) aparecem no fim da tela Aparência.</summary>
        private void MontarAddonsAparencia()
        {
            PainelAddonsAparencia.Children.Clear();
            foreach (var a in AddonService.Instalados.Where(x => x.TemAba && x.NaAparencia))
                PainelAddonsAparencia.Children.Add(new AddonPageView(a, this, true));
        }

        /// <summary>3.4.27: a página do EmuSync (motor da nuvem), para a aba "EmuSync" da tela Sincronizar na nuvem. null = não instalado.</summary>
        private AddonPageView PaginaMotorNuvem()
        {
            var a = AddonService.Instalados.FirstOrDefault(EhMotorNuvem);
            if (a == null) return null;
            if (!_paginasAddon.TryGetValue(a.Id, out var pg) || pg.Addon != a)
            {
                pg?.Liberar();
                pg = new AddonPageView(a, this);
                _paginasAddon[a.Id] = pg;
            }
            if (PgAddon.Children.Contains(pg)) PgAddon.Children.Remove(pg);
            return pg;
        }

        private void IrParaAddon(string id)
        {
            if (EhMotorNuvem(AddonService.Achar(id))) { IrPara("emusync"); return; }
            var rb = PainelNavAddons.Children.OfType<RadioButton>().FirstOrDefault(r => (string)r.Tag == "addon:" + id);
            if (rb == null) return;
            if (rb.IsChecked == true) MostrarPagina("addon:" + id); else rb.IsChecked = true;
        }

        private void MostrarAddon(string id)
        {
            var a = AddonService.Achar(id);
            if (a == null || !a.TemAba) { IrPara("addons"); return; }
            if (EhMotorNuvem(a)) { IrPara("emusync"); return; }
            if (!_paginasAddon.TryGetValue(id, out var pg) || pg.Addon != a)
            {
                pg?.Liberar();
                pg = new AddonPageView(a, this);
                _paginasAddon[id] = pg;
            }
            if (PgAddon.Children.Count != 1 || PgAddon.Children[0] != pg)
            {
                PgAddon.Children.Clear();
                PgAddon.Children.Add(pg);
            }
        }

        private void AoMudarAddons()
        {
            // páginas de addons removidos/atualizados são descartadas (liberam a página web)
            foreach (var kv in _paginasAddon.ToList())
                if (AddonService.Achar(kv.Key) != kv.Value.Addon)
                {
                    if (PgAddon.Children.Contains(kv.Value)) PgAddon.Children.Clear();
                    kv.Value.Liberar();
                    _paginasAddon.Remove(kv.Key);
                }
            MontarNavAddons();
            MontarAddonsAparencia();
            CarregarAparencia();
            (PgNuvem.Content as NuvemView)?.AoMudarMotor();   // 3.4.27: EmuSync instalado/removido
            if (_pagina == "addons") CarregarAddons();
            else if (_pagina == "addon:" + RecursosService.IdAddonCemu) IrPara("segundatela");
            else if (_pagina.StartsWith("addon:"))
            {
                if (AddonService.Achar(_pagina.Substring(6)) == null) IrPara("addons");
                else MostrarAddon(_pagina.Substring(6));
            }
        }

        // ================= TELA ADDONS (instalados + loja) =================
        private List<ItemLoja> _lojaRemota;
        private string _erroLoja;
        private bool _lendoLoja;

        private void CarregarAddons()
        {
            MontarInstalados();
            MontarLoja();
            if (_lojaRemota == null && !_lendoLoja) _ = AtualizarLoja();
        }

        private void MontarInstalados()
        {
            ListaAddonsInstalados.Children.Clear();
            // 3.4.34: o EmuSync mora em "Sincronizar na nuvem" e não aparece mais aqui
            var instalados = AddonService.Instalados.Where(a => !RecursosService.VirouParteDoApp(a.Id)).ToList();
            TxtSemAddons.Visibility = instalados.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var a in instalados)
            {
                var botoes = new List<Button>();
                if (a.TemAba)
                {
                    var abrir = BotaoLinha(a.NaAparencia ? "Abrir em Aparência" : "Abrir", "BtnPrimario");
                    abrir.Click += (s, e) => { if (a.NaAparencia) IrPara("aparencia"); else IrParaAddon(a.Id); };
                    botoes.Add(abrir);
                }
                var remover = BotaoLinha("Remover", "BtnPerigo");
                remover.Click += (s, e) => RemoverAddon(a);
                botoes.Add(remover);

                string detalhe = $"v{a.Versao}  ·  por {(string.IsNullOrWhiteSpace(a.Autor) ? "autor desconhecido" : a.Autor)}";
                if (a.AppOriginal != null) detalhe += $"  ·  traz o app “{a.AppOriginal.Nome}”";
                var extras = new List<string>();
                if (a.Temas.Count > 0) extras.Add($"{a.Temas.Count} tema(s) — aparecem em Aparência");
                if (a.AbaPropria) extras.Add("tem aba própria");
                if (a.NaAparencia) extras.Add("fica dentro da tela Aparência");
                ListaAddonsInstalados.Children.Add(LinhaAddon(a.Icone, a.Nome, detalhe,
                    a.Descricao + (extras.Count > 0 ? (a.Descricao.Length > 0 ? "\n" : "") + string.Join(" · ", extras) : ""),
                    a.Oficial ? "✔ Oficial" : "Importado", a.Oficial, botoes));
            }
        }

        private void MontarLoja()
        {
            ListaLoja.Children.Clear();
            var itens = new Dictionary<string, ItemLoja>();
            foreach (var i in _lojaRemota ?? new List<ItemLoja>()) if (!RecursosService.VirouParteDoApp(i.Id)) itens[i.Id] = i;

            if (_lendoLoja) TxtLojaStatus.Text = "Procurando addons na loja online…";
            else if (_erroLoja != null) TxtLojaStatus.Text = "A loja online não respondeu agora (" + _erroLoja + "). Os addons ficam no GitHub: é preciso internet para baixar. Os que você já instalou continuam funcionando.";
            else TxtLojaStatus.Text = $"{itens.Count} addon(s) disponíveis. A loja fica no GitHub de {AppInfo.Criador}; cada addon é conferido (hash e assinatura) antes de instalar."
                + (AddonService.LojaAssinada || itens.Count == 0 ? "" : "  ⚠ A assinatura da loja não confere: nenhum addon recebe o selo Oficial.");

            void Grupo(string titulo, IEnumerable<ItemLoja> lista)
            {
                var l = lista.OrderBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (l.Count == 0) return;
                ListaLoja.Children.Add(new TextBlock { Text = titulo, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 0, 8) });
                foreach (var i in l) ListaLoja.Children.Add(LinhaLoja(i));
            }
            Grupo("✔ Oficiais", itens.Values.Where(i => i.Oficial));
            Grupo("Da comunidade", itens.Values.Where(i => !i.Oficial));
        }

        private UIElement LinhaLoja(ItemLoja i)
        {
            var inst = AddonService.Achar(i.Id);
            Button b;
            if (inst == null) b = BotaoLinha("⬇  Instalar", "BtnPrimario");
            else if (AddonService.CompararVersao(i.Versao, inst.Versao) > 0) b = BotaoLinha($"↑  Atualizar para v{i.Versao}", "BtnPrimario");
            else { b = BotaoLinha("✔ Instalado", "BtnSecundario"); b.IsEnabled = false; }
            if (b.IsEnabled && !string.IsNullOrWhiteSpace(i.AppMinimo) && AddonService.CompararVersao(i.AppMinimo, AppInfo.Versao) > 0)
            {
                // 3.4.34: addon feito para um app mais novo: leva para a atualização em vez de instalar algo que não funciona
                b = BotaoLinha("↑  Atualize o app primeiro", "BtnSecundario");
                b.ToolTip = "Este addon precisa do GameModeHub " + i.AppMinimo + " ou mais novo. O seu é o " + AppInfo.Versao + ".";
                b.Click += (s, e) => IrPara("geral");
            }
            else b.Click += async (s, e) => await InstalarDaLoja(i, b);
            string detalhe = $"v{i.Versao}  ·  por {(string.IsNullOrWhiteSpace(i.Autor) ? "autor desconhecido" : i.Autor)}";
            if (!string.IsNullOrWhiteSpace(i.AppOriginal)) detalhe += $"  ·  traz o app “{i.AppOriginal}”";
            return LinhaAddon(i.Icone, i.Nome, detalhe, i.Descricao, i.Oficial ? "✔ Oficial" : null, true, new List<Button> { b });
        }

        private async Task InstalarDaLoja(ItemLoja i, Button b)
        {
            b.IsEnabled = false;
            var antes = b.Content;
            b.Content = "Instalando…";
            try
            {
                AddonManifest m = await AddonService.BaixarDaLoja(i);
                AvisarInstalado(m);
            }
            catch (Exception ex)
            {
                Log.Warn($"Instalar {i.Id}: {ex.Message}");
                MessageBox.Show(this, "Não deu para instalar este addon:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning);
                b.Content = antes; b.IsEnabled = true;
            }
        }

        /// <summary>NOVO 4.4: avisa que o addon foi instalado; se ele vive na tela Aparência, avisa e já leva você para lá.</summary>
        private void AvisarInstalado(AddonManifest m)
        {
            if (m.NaAparencia && m.TemAba)
            {
                ToastWindow.Mostrar("Addon direcionado para Aparência", $"“{m.Nome}” foi instalado e ficou na aba Aparência, no fim da tela.", m.Icone);
                IrPara("aparencia");
                Dispatcher.BeginInvoke(new Action(() => { try { PainelAddonsAparencia.BringIntoView(); PgAparencia.ScrollToEnd(); } catch { } }),
                    System.Windows.Threading.DispatcherPriority.ContextIdle);
            }
            else ToastWindow.Mostrar("Addon instalado", m.Nome + (m.AbaPropria ? " — já tem uma aba na barra lateral" : ""), m.Icone);
        }

        private async Task AtualizarLoja()
        {
            _lendoLoja = true; _erroLoja = null;
            if (_pagina == "addons") MontarLoja();
            try { _lojaRemota = await AddonService.LerLoja(); }
            catch (Exception ex)
            {
                _lojaRemota = new List<ItemLoja>();
                _erroLoja = ex is System.Net.Http.HttpRequestException h && h.StatusCode == System.Net.HttpStatusCode.NotFound ? "ainda não foi publicada"
                          : ex is TaskCanceledException ? "sem resposta" : "sem internet?";
                Log.Info("Loja de addons: " + ex.Message);
            }
            _lendoLoja = false;
            if (_pagina == "addons") MontarLoja();
        }

        private async void BtnAtualizarLoja_Click(object sender, RoutedEventArgs e)
        {
            BtnAtualizarLoja.IsEnabled = false;
            try { await AtualizarLoja(); } finally { BtnAtualizarLoja.IsEnabled = true; }
        }

        private async void BtnImportarAddon_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Addon do GameModeHub (*.gmhaddon)|*.gmhaddon|Arquivo .zip|*.zip", Title = "Escolha o arquivo do addon" };
            if (dlg.ShowDialog(this) != true) return;
            AddonManifest m;
            try { m = AddonService.Ler(dlg.FileName); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Este arquivo não é um addon válido:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var ja = AddonService.Achar(m.Id);
            string texto = $"{m.Icone}  {m.Nome}  (v{m.Versao})\nAutor: {(string.IsNullOrWhiteSpace(m.Autor) ? "desconhecido" : m.Autor)}"
                         + (m.AppOriginal != null ? $"\nTraz o app: {m.AppOriginal.Nome}{(m.AppOriginal.Autor.Length > 0 ? " de " + m.AppOriginal.Autor : "")}" : "")
                         + (string.IsNullOrWhiteSpace(m.Descricao) ? "" : "\n\n" + m.Descricao)
                         + (ja != null ? $"\n\n⚠ Vai substituir o addon instalado (v{ja.Versao})." : "")
                         + "\n\nEste arquivo não veio da loja oficial. Instale só se você confia em quem mandou.\nInstalar?";
            if (MessageBox.Show(this, texto, "Importar addon", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                var arq = dlg.FileName;
                var inst = await Task.Run(() => AddonService.InstalarArquivo(arq, false));
                AvisarInstalado(inst);
                if (inst.AbaPropria) IrParaAddon(inst.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não deu para instalar:\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RemoverAddon(AddonManifest a)
        {
            if (MessageBox.Show(this, $"Remover o addon “{a.Nome}”?\n\nA aba e os temas dele somem. Você pode instalar de novo depois.", "Remover addon",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try
            {
                if (_paginasAddon.TryGetValue(a.Id, out var pg))
                {
                    if (PgAddon.Children.Contains(pg)) PgAddon.Children.Clear();
                    pg.Liberar();
                    _paginasAddon.Remove(a.Id);
                }
                AddonService.Remover(a.Id);
                ToastWindow.Mostrar("Addon removido", a.Nome, "🗑");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Não deu para remover agora (feche a aba do addon e tente de novo):\n\n" + ex.Message, "GameModeHub", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnPastaAddons_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Paths.AddonsDir);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Paths.AddonsDir + "\"") { UseShellExecute = true })?.Dispose();
            }
            catch { }
        }

        // ---------- visual das linhas ----------
        private Button BotaoLinha(string texto, string estilo)
        {
            var b = new Button { Content = texto, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Style = (Style)FindResource(estilo);
            return b;
        }

        private Border LinhaAddon(string icone, string nome, string detalhe, string descricao, string chip, bool chipAccent, List<Button> botoes)
        {
            var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 0, 0, 10) };
            var dp = new DockPanel();
            var acoes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var b in botoes) acoes.Children.Add(b);
            DockPanel.SetDock(acoes, Dock.Right);
            dp.Children.Add(acoes);

            var ic = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
            ic.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
            ic.Child = new TextBlock { Text = icone, FontSize = 21, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(ic, Dock.Left);
            dp.Children.Add(ic);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var linha1 = new StackPanel { Orientation = Orientation.Horizontal };
            linha1.Children.Add(new TextBlock { Text = nome, FontWeight = FontWeights.SemiBold, FontSize = 14.5, VerticalAlignment = VerticalAlignment.Center });
            if (!string.IsNullOrEmpty(chip))
            {
                var ch = new Border { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                ch.Style = (Style)FindResource("Chip");
                var t = new TextBlock { Text = chip, FontSize = 11, FontWeight = FontWeights.SemiBold };
                if (chipAccent) { ch.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush"); t.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush"); }
                ch.Child = t;
                linha1.Children.Add(ch);
            }
            info.Children.Add(linha1);
            var det = new TextBlock { Text = detalhe, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
            det.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            info.Children.Add(det);
            if (!string.IsNullOrWhiteSpace(descricao))
                info.Children.Add(new TextBlock { Text = descricao, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
            dp.Children.Add(info);
            card.Child = dp;
            return card;
        }

        // ================= SEGUNDA TELA E OPÇÕES DE INSTALAÇÃO (3.4.34) =================
        private void PrepararRecursos()
        {
            RecursosService.Mudou += AplicarRecursos;
            AplicarRecursos();
        }

        /// <summary>Mostra na lateral só as partes ligadas em Geral → Opções de instalação.</summary>
        private void AplicarRecursos()
        {
            NavNuvem.Visibility = RecursosService.NuvemLigada ? Visibility.Visible : Visibility.Collapsed;
            NavSegundaTela.Visibility = RecursosService.SegundaTelaLigada ? Visibility.Visible : Visibility.Collapsed;
            if (!RecursosService.NuvemLigada)
            {
                if (_paginasAddon.Remove(RecursosService.IdMotor, out var pg)) pg.Liberar();   // solta os arquivos da página do EmuSync
                PgNuvem.Content = null;
            }
            if ((_pagina == "nuvem" && !RecursosService.NuvemLigada) || (_pagina == "segundatela" && !RecursosService.SegundaTelaLigada)) IrPara("geral");
        }

        private void AtualizarOpcoesInstalacao()
        {
            if (ConteudoOpcoes.Content is not OpcoesInstalacaoView v) ConteudoOpcoes.Content = v = new OpcoesInstalacaoView(this, IrPara);
            v.Atualizar();
        }
    }
}
