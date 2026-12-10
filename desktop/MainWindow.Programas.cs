// ======================================================================================================
//  ARQUIVO: MainWindow.Programas.cs
//  Parte da janela principal (partial): tela Programas (abertos e instalados fechados, busca, Ignorar/Manter aberto/Abrir ao restaurar, "Fechar tudo seguro").
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameModeHub.Core;
using GameModeHub.Services;
using GameModeHub.Views;

namespace GameModeHub
{
    /// <summary>
    /// NOVO 4.8: varredura da tela Programas. Procura sozinha ao abrir a tela, mostra só o que é seguro fechar
    /// (sem Windows, Microsoft, drivers, antivírus ou anti-cheat), com ícone e memória usada,
    /// e deixa decidir vários de uma vez. NOVO 3.4.17: mostra também os programas instalados que estão fechados, com busca.
    /// </summary>
    public partial class MainWindow
    {
        private List<ProgramaAchado> _achados = new();
        private readonly HashSet<string> _marcados = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ImageSource> _icones = new(StringComparer.OrdinalIgnoreCase);
        private bool _varrendo;
        private string _busca = "";

        private async void BtnVarrer_Click(object sender, RoutedEventArgs e)
        {
            if (_varrendo) return;
            _varrendo = true;
            BtnVarrer.IsEnabled = false;
            TxtVarredura.Text = "Procurando…";
            try
            {
                var abertos = await Task.Run(() => ProcessService.Varrer());
                var instalados = await Task.Run(() => ProcessService.Instalados());
                _rodandoAgora = new HashSet<string>(abertos.Select(a => a.Exe), StringComparer.OrdinalIgnoreCase);
                _achados = abertos.Concat(instalados.Where(i => !_rodandoAgora.Contains(i.Exe))).ToList();
                _marcados.IntersectWith(_achados.Select(a => a.Exe));
                AtualizarProgramas();
                MontarVarredura();
            }
            catch (Exception ex) { Log.Warn("Varredura: " + ex.Message); TxtVarredura.Text = "Não consegui procurar: " + ex.Message; }
            finally { _varrendo = false; BtnVarrer.IsEnabled = true; }
        }

        private List<ProgramaAchado> Pendentes()
        {
            var ignorados = new HashSet<string>(ConfigService.Atual.ProgramasIgnorados, StringComparer.OrdinalIgnoreCase);
            var perfil = ConfigService.Perfil;
            return _achados.Where(a => !perfil.AppsMonitorados.ContainsKey(a.Exe) && !ignorados.Contains(a.Exe)).ToList();
        }

        private void MontarVarredura()
        {
            PainelVarredura.Children.Clear();
            var novos = Pendentes();
            var perfil = ConfigService.Perfil;
            int abertos = novos.Count(a => a.Aberto);
            TxtVarredura.Text = novos.Count == 0
                ? "Nenhum programa novo. Todos já estão nas listas."
                : $"{novos.Count} programa(s) que podem ser fechados: {abertos} aberto(s) agora e {novos.Count - abertos} fechado(s). Marque e escolha o que fazer.";

            var topo = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };
            var tudo = new Button { Content = "🛡  Fechar tudo seguro agora", Style = (Style)FindResource("BtnSecundario"), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 6),
                ToolTip = "Fecha todos os programas desta lista que são seguros, menos os que você mandou manter abertos" };
            tudo.Click += (s, e) => FecharTudoSeguro();
            topo.Children.Add(tudo);
            PainelVarredura.Children.Add(topo);

            if (novos.Count > 0)
            {
                var busca = new TextBox { Text = _busca, Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8), ToolTip = "Procurar pelo nome" };
                System.Windows.Automation.AutomationProperties.SetName(busca, "Procurar programa");
                var rotuloBusca = new TextBlock { Text = "Procurar pelo nome:", Margin = new Thickness(0, 2, 0, 4) };
                rotuloBusca.SetResourceReference(StyleProperty, "Sub");
                var lista = new StackPanel();
                List<ProgramaAchado> Visiveis() => novos.Where(a => _busca.Length == 0
                    || a.Nome.Contains(_busca, StringComparison.CurrentCultureIgnoreCase) || a.Exe.Contains(_busca, StringComparison.OrdinalIgnoreCase)).ToList();
                void Listar()
                {
                    lista.Children.Clear();
                    var v = Visiveis();
                    foreach (var (titulo, itens) in new[] { ("ABERTOS AGORA", v.Where(a => a.Aberto).ToList()), ("INSTALADOS (FECHADOS AGORA)", v.Where(a => !a.Aberto).ToList()) })
                    {
                        if (itens.Count == 0) continue;
                        var cab = new TextBlock { Text = $"{titulo} ({itens.Count})", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 8) };
                        lista.Children.Add(cab);
                        foreach (var a in itens) lista.Children.Add(LinhaAchado(a));
                    }
                    if (v.Count == 0) lista.Children.Add(new TextBlock { Text = "Nenhum programa com esse nome. Use “Escolher .exe” no fim da tela." });
                }
                busca.TextChanged += (s, e) => { _busca = busca.Text.Trim(); Listar(); };

                var barra = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
                void B(string texto, string estilo, Action acao)
                {
                    var b = new Button { Content = texto, Style = (Style)FindResource(estilo), Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 6) };
                    b.Click += (s, e) => acao();
                    barra.Children.Add(b);
                }
                B("☑  Marcar todos", "BtnSecundario", () =>   // marca o que está aparecendo (respeita a busca)
                {
                    var v = Visiveis();
                    if (v.All(a => _marcados.Contains(a.Exe))) foreach (var a in v) _marcados.Remove(a.Exe);
                    else foreach (var a in v) _marcados.Add(a.Exe);
                    Listar();
                });
                B("✖  Fechar no modo", "BtnPrimario", () => Decidir(true));
                B("🔒  Manter aberto", "BtnSecundario", () => Decidir(false));
                B("Ignorar", "BtnTexto", () => Decidir(null));
                PainelVarredura.Children.Add(rotuloBusca);
                PainelVarredura.Children.Add(busca);
                PainelVarredura.Children.Add(barra);
                PainelVarredura.Children.Add(lista);
                Listar();
            }

            int ignorados = _achados.Count(a => !perfil.AppsMonitorados.ContainsKey(a.Exe)
                && ConfigService.Atual.ProgramasIgnorados.Contains(a.Exe, StringComparer.OrdinalIgnoreCase));
            if (ignorados > 0)
            {
                var b = new Button { Style = (Style)FindResource("BtnTexto"), Content = $"{ignorados} ignorado(s) — mostrar de novo", Margin = new Thickness(-6, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                b.Click += (s, e) => { ConfigService.Atual.ProgramasIgnorados.Clear(); ConfigService.Salvar(true); MontarVarredura(); };
                PainelVarredura.Children.Add(b);
            }
        }

        private async void FecharTudoSeguro()
        {
            var lista = await Task.Run(() => ModeService.ProgramasSeguros());
            if (lista.Count == 0) { ToastWindow.Mostrar("Nada para fechar", "Não há programas seguros abertos agora.", "ℹ"); return; }
            var nomes = string.Join("\n", lista.Take(15).Select(a => "• " + a.Nome)) + (lista.Count > 15 ? $"\n… e mais {lista.Count - 15}" : "");
            var r = MessageBox.Show(this, $"Fechar {lista.Count} programa(s)?\n\n{nomes}\n\nO {AppInfo.Nome} pede para fechar com educação (você pode ser avisado para salvar). Ao restaurar o desktop eles reabrem. Os que você marcou para manter aberto não são tocados.",
                "" + AppInfo.Nome + " — Fechar tudo seguro", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            BtnVarrer.IsEnabled = false;
            int n = await Task.Run(() => ModeService.FecharTudoSeguroAgora(lista.Select(a => a.Exe), true));
            ToastWindow.Mostrar("Pronto", $"{n} programa(s) fechado(s). “Restaurar desktop” reabre.", "🛡");
            BtnVarrer.IsEnabled = true;
            BtnVarrer_Click(null, null);
        }

        /// <summary>true = fechar no modo, false = manter aberto, null = ignorar. Vale para os marcados.</summary>
        private void Decidir(bool? fecha)
        {
            var escolhidos = Pendentes().Where(a => _marcados.Contains(a.Exe)).ToList();
            if (escolhidos.Count == 0) { ToastWindow.Mostrar("Marque primeiro", "Ligue a chavinha dos programas que você quer.", "ℹ"); return; }
            foreach (var a in escolhidos)
            {
                if (fecha.HasValue) ConfigService.Perfil.AppsMonitorados[a.Exe] = fecha.Value;
                else if (!ConfigService.Atual.ProgramasIgnorados.Contains(a.Exe, StringComparer.OrdinalIgnoreCase)) ConfigService.Atual.ProgramasIgnorados.Add(a.Exe);
            }
            _marcados.Clear();
            ConfigService.Salvar(true);
            AtualizarProgramas();
            MontarVarredura();
        }

        private UIElement LinhaAchado(ProgramaAchado a)
        {
            var linha = new Border { Background = (Brush)FindResource("Surface2Brush"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(0, 0, 0, 6) };
            var dock = new DockPanel();

            var mem = new TextBlock { Text = !a.Aberto ? "fechado" : a.Memoria >= 1L << 30 ? $"{a.Memoria / (double)(1L << 30):0.0} GB" : $"{a.Memoria / 1048576} MB", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            mem.Style = (Style)FindResource("Sub");
            DockPanel.SetDock(mem, Dock.Right);
            dock.Children.Add(mem);

            var conteudo = new StackPanel { Orientation = Orientation.Horizontal };
            var icone = IconeDe(a.Caminho);
            if (icone != null) conteudo.Children.Add(new Image { Source = icone, Width = 28, Height = 28, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(new TextBlock { Text = a.Nome, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 480 });
            var detalhe = new TextBlock { Text = a.Exe + ".exe  ·  " + (!a.Aberto ? "instalado, fechado agora" : a.TemJanela ? "com janela aberta" : "em segundo plano"), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 480 };
            detalhe.Style = (Style)FindResource("Sub");
            txt.Children.Add(detalhe);
            conteudo.Children.Add(txt);

            var chave = new CheckBox { Style = (Style)FindResource("Interruptor"), Content = conteudo, IsChecked = _marcados.Contains(a.Exe), ToolTip = a.Caminho };
            System.Windows.Automation.AutomationProperties.SetName(chave, a.Nome);
            chave.Checked += (s, e) => _marcados.Add(a.Exe);
            chave.Unchecked += (s, e) => _marcados.Remove(a.Exe);
            dock.Children.Add(chave);
            linha.Child = dock;
            return linha;
        }

        /// <summary>Ícone do próprio .exe (null se não der para ler).</summary>
        private ImageSource IconeDe(string caminho)
        {
            if (string.IsNullOrEmpty(caminho)) return null;
            if (_icones.TryGetValue(caminho, out var pronto)) return pronto;
            ImageSource img = null;
            try
            {
                using var ic = System.Drawing.Icon.ExtractAssociatedIcon(caminho);
                if (ic != null) { img = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); img.Freeze(); }
            }
            catch { }
            _icones[caminho] = img;
            return img;
        }
    }
}
