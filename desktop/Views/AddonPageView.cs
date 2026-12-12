// ======================================================================================================
//  ARQUIVO: Views/AddonPageView.cs
//  Aba de um addon: monta os itens declarativos do manifesto (texto, botoes, links, WebView2 isolado por addon, editor de cores, creditos). Contem tambem EditorCores.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameModeHub.Core;
using GameModeHub.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace GameModeHub.Views
{
    /// <summary>
    /// NOVO 4.3: a aba de um addon, montada a partir do manifest.json.
    /// Topo: nome + (se for um app de outra pessoa) autor original e link do GitHub.
    /// Meio: página web e/ou seções com botões, textos, links e temas.
    /// Rodapé: créditos (criador do GameModeHub + autor do addon).
    /// </summary>
    public sealed class AddonPageView : DockPanel
    {
        public AddonManifest Addon { get; }
        readonly Window _dono;
        WebView2 _web;
        ComponentePageView _comp;
        bool _iniciado;

        public AddonPageView(AddonManifest a, Window dono, bool embutido = false)
        {
            Addon = a; _dono = dono;
            LastChildFill = true;
            var p = a.Pagina ?? new PaginaAddon();

            // ---------- topo ----------
            var topo = new StackPanel { Margin = embutido ? new Thickness(0, 0, 0, 8) : new Thickness(34, 28, 34, 10) };
            var linhaTitulo = new StackPanel { Orientation = Orientation.Horizontal };
            linhaTitulo.Children.Add(new TextBlock { Text = a.Icone, FontSize = 24, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var titulo = new TextBlock { Text = string.IsNullOrWhiteSpace(p.Titulo) ? a.Nome : p.Titulo, VerticalAlignment = VerticalAlignment.Center };
            titulo.Style = (Style)FindResource("Titulo");
            linhaTitulo.Children.Add(titulo);
            if (a.Oficial) linhaTitulo.Children.Add(Chip("✔ Oficial", true));
            topo.Children.Add(linhaTitulo);
            if (!string.IsNullOrWhiteSpace(p.Subtitulo))
                topo.Children.Add(Sub(p.Subtitulo, new Thickness(0, 4, 0, 0)));

            if (a.AppOriginal != null)
            {
                var o = a.AppOriginal;
                var faixa = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                faixa.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                var dp = new DockPanel();
                if (o.Link.Length > 0)
                {
                    var b = new Button { Content = o.Link.Contains("github.com", StringComparison.OrdinalIgnoreCase) ? "GitHub ↗" : "Site ↗", Margin = new Thickness(12, 0, 0, 0), ToolTip = o.Link, VerticalAlignment = VerticalAlignment.Center };
                    b.Style = (Style)FindResource("BtnSecundario");
                    b.Click += (s, e) => AbrirLink(o.Link);
                    DockPanel.SetDock(b, Dock.Right);
                    dp.Children.Add(b);
                }
                var t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                t.Inlines.Add(new System.Windows.Documents.Run("📦 App original: ") { FontWeight = FontWeights.SemiBold });
                t.Inlines.Add(new System.Windows.Documents.Run(o.Nome));
                if (o.Autor.Length > 0) t.Inlines.Add(new System.Windows.Documents.Run("  ·  criado por " + o.Autor));
                dp.Children.Add(t);
                faixa.Child = dp;
                topo.Children.Add(faixa);
            }
            SetDock(topo, Dock.Top);
            Children.Add(topo);

            // ---------- rodapé (créditos) ----------
            var rodape = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 9, 16, 10), Margin = embutido ? new Thickness(0, 10, 0, 0) : new Thickness(0) };
            rodape.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            var cred = new TextBlock { FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            cred.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            cred.Inlines.Add(new System.Windows.Documents.Run("GameModeHub por "));
            cred.Inlines.Add(new System.Windows.Documents.Run(AppInfo.Criador) { FontWeight = FontWeights.SemiBold });
            cred.Inlines.Add(new System.Windows.Documents.Run($"   ·   Addon “{a.Nome}” v{a.Versao} por "));
            var autor = new System.Windows.Documents.Run(string.IsNullOrWhiteSpace(a.Autor) ? "autor desconhecido" : a.Autor) { FontWeight = FontWeights.SemiBold };
            if (a.AutorLink.Length > 0)
            {
                var h = new System.Windows.Documents.Hyperlink(autor) { ToolTip = a.AutorLink };
                h.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "AccentBrush");
                h.Click += (s, e) => AbrirLink(a.AutorLink);
                cred.Inlines.Add(h);
            }
            else cred.Inlines.Add(autor);
            rodape.Child = cred;
            SetDock(rodape, Dock.Bottom);
            Children.Add(rodape);

            // ---------- conteúdo ----------
            bool temWeb = !string.IsNullOrWhiteSpace(p.Web);
            if (a.Componente != null && a.Oficial)
            {
                // NOVO 4.4: addon oficial com programa integrado (ex.: EmuSync) — tudo dentro desta aba
                _comp = new ComponentePageView(a, dono);
                Children.Add(_comp);
            }
            else if (temWeb)
            {
                // com página web, as seções viram uma barra de botões acima dela
                var botoes = p.Secoes.SelectMany(s => s.Itens).Where(i => i.Tipo is "botao" or "link").ToList();
                if (botoes.Count > 0)
                {
                    var barra = new WrapPanel { Margin = new Thickness(34, 0, 34, 8) };
                    foreach (var i in botoes) barra.Children.Add(CriarItem(i));
                    SetDock(barra, Dock.Top);
                    Children.Add(barra);
                }
                Children.Add(CriarWeb(p.Web));
            }
            else
            {
                var corpo = new StackPanel { MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 20) };
                foreach (var s in p.Secoes) corpo.Children.Add(CriarSecao(s));
                if (p.Secoes.Count == 0) corpo.Children.Add(Sub("Este addon não tem conteúdo para mostrar aqui.", new Thickness(0, 10, 0, 0)));
                if (embutido) Children.Add(corpo);   // NOVO 4.4: dentro da tela Aparência (quem rola é a própria tela)
                else Children.Add(new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(34, 0, 34, 0) });
            }
        }

        // ---------- seções e itens ----------
        UIElement CriarSecao(SecaoAddon s)
        {
            // NOVO 4.8: a Limpeza já monta os próprios cartões (sem cartão dentro de cartão)
            if (Addon.Oficial && s.Itens.Count == 1 && s.Itens[0].Tipo is "limpeza") return CriarItem(s.Itens[0]);
            var box = new StackPanel();
            if (!string.IsNullOrWhiteSpace(s.Titulo))
                box.Children.Add(new TextBlock { Text = s.Titulo.ToUpperInvariant(), Style = (Style)FindResource("Rotulo") });
            var card = new Border { Style = (Style)FindResource("Card") };
            var conteudo = new StackPanel();
            WrapPanel grupo = null;
            foreach (var i in s.Itens)
            {
                var el = CriarItem(i);
                if (el == null) continue;
                if (i.Tipo is "botao" or "link")
                {
                    if (grupo == null) { grupo = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; conteudo.Children.Add(grupo); }
                    grupo.Children.Add(el);
                }
                else { grupo = null; conteudo.Children.Add(el); }
            }
            card.Child = conteudo;
            box.Children.Add(card);
            return box;
        }

        FrameworkElement CriarItem(ItemAddon i)
        {
            string rotulo = (string.IsNullOrWhiteSpace(i.Icone) ? "" : i.Icone + "  ") + i.Texto;
            switch (i.Tipo)
            {
                case "texto":
                    if (i.Estilo == "titulo") return new TextBlock { Text = i.Texto, FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };
                    if (i.Estilo == "sub") return Sub(i.Texto, new Thickness(0, 2, 0, 4));
                    return new TextBlock { Text = i.Texto, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 4) };

                case "botao":
                    {
                        var b = new Button { Content = rotulo, Margin = new Thickness(0, 0, 8, 8) };
                        b.Style = (Style)FindResource(i.Estilo switch { "primario" => "BtnPrimario", "perigo" => "BtnPerigo", _ => "BtnSecundario" });
                        b.Click += async (s, e) =>
                        {
                            b.IsEnabled = false;
                            try { await AddonService.Executar(Addon, i.Acao, _dono); } finally { b.IsEnabled = true; }
                        };
                        return b;
                    }

                case "link":
                    {
                        if (i.Url.Length == 0) return null;
                        var b = new Button { Content = (string.IsNullOrWhiteSpace(i.Icone) ? "🔗  " : i.Icone + "  ") + i.Texto + "  ↗", Margin = new Thickness(0, 0, 8, 8), ToolTip = i.Url };
                        b.Style = (Style)FindResource("BtnSecundario");
                        b.Click += (s, e) => AbrirLink(i.Url);
                        return b;
                    }

                case "temas": return CriarTemas();
                case "editorcores": return new EditorCores();
                case "temaspacotes": return new TemasPainel(_dono);   // NOVO 4.4
                case "limpeza": return Addon.Oficial ? new LimpezaPainel(_dono) : null;   // NOVO 4.8 (só addons oficiais)
                case "cemupad": return Sub("Este addon virou parte do app: ligue “Segunda Tela” em Geral → Opções de instalação. Pode remover o addon.", new Thickness(0, 2, 0, 4));   // 3.4.34
                // 3.4.34: antes a página ficava vazia e parecia travada
                default: return Sub("⚠  Este addon precisa de uma versão mais nova do GameModeHub. Atualize em Geral → Atualizações.", new Thickness(0, 2, 0, 4));
            }
        }

        FrameworkElement CriarTemas()
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (Addon.Temas.Count == 0) return Sub("Este addon não tem temas.", new Thickness(0));
            foreach (var t in Addon.Temas)
            {
                var chave = $"addon:{Addon.Id}/{t.Id}";
                var cores = ThemeService.Derivar(t);
                var destaque = ThemeService.CorDe(t.Destaque, (Color)Application.Current.FindResource("AccentColor"));
                var amostra = new Grid { Width = 150, Height = 84 };
                amostra.Children.Add(new Border { Background = new SolidColorBrush(cores[0]), CornerRadius = new CornerRadius(10) });
                var lateral = new Border { Background = new SolidColorBrush(cores[7]), Width = 34, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(10, 0, 0, 10) };
                amostra.Children.Add(lateral);
                var cartao = new Border { Background = new SolidColorBrush(cores[1]), CornerRadius = new CornerRadius(6), Margin = new Thickness(44, 12, 10, 30) };
                amostra.Children.Add(cartao);
                amostra.Children.Add(new Border { Background = new SolidColorBrush(destaque), CornerRadius = new CornerRadius(4), Width = 40, Height = 10, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(44, 0, 0, 12) });
                amostra.Children.Add(new TextBlock { Text = "Aa", Foreground = new SolidColorBrush(cores[5]), FontWeight = FontWeights.SemiBold, Margin = new Thickness(52, 16, 0, 0) });

                bool atual = ConfigService.Atual.Tema == chave;
                var pilha = new StackPanel();
                pilha.Children.Add(amostra);
                pilha.Children.Add(new TextBlock { Text = (atual ? "✔ " : "") + t.Nome, Margin = new Thickness(2, 6, 0, 0), FontWeight = atual ? FontWeights.SemiBold : FontWeights.Normal });
                var b = new Button { Content = pilha, Padding = new Thickness(8), Margin = new Thickness(0, 0, 10, 10), ToolTip = "Usar o tema " + t.Nome };
                System.Windows.Automation.AutomationProperties.SetName(b, "Tema " + t.Nome);
                b.Style = (Style)FindResource("BtnSecundario");
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Click += (s, e) =>
                {
                    AddonService.UsarTema(chave);
                    ToastWindow.Mostrar("Tema aplicado", t.Nome, "🎨");
                    var pai = (Panel)wrap.Parent;
                    int idx = pai.Children.IndexOf(wrap);
                    pai.Children.RemoveAt(idx);
                    pai.Children.Insert(idx, CriarTemas());
                };
                wrap.Children.Add(b);
            }
            return wrap;
        }

        // ---------- página web ----------
        UIElement CriarWeb(string web)
        {
            var host = new Grid { Margin = new Thickness(34, 0, 34, 12) };
            var carregando = Sub("Carregando a página…", new Thickness(0));
            carregando.HorizontalAlignment = HorizontalAlignment.Center; carregando.VerticalAlignment = VerticalAlignment.Center;
            host.Children.Add(carregando);
            _web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent };
            host.Children.Add(_web);
            Loaded += async (s, e) =>
            {
                if (_iniciado || _web == null) return;
                _iniciado = true;
                try
                {
                    Directory.CreateDirectory(Paths.WebDir);
                    var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Paths.WebDir, Addon.Id));
                    await _web.EnsureCoreWebView2Async(env);
                    var core = _web.CoreWebView2;
                    core.Settings.AreDevToolsEnabled = false;
                    core.Settings.AreHostObjectsAllowed = false;
                    core.Settings.IsWebMessageEnabled = false;
                    core.Settings.IsStatusBarEnabled = false;
                    core.Settings.IsGeneralAutofillEnabled = false;
                    core.Settings.IsPasswordAutosaveEnabled = false;
                    // links que abririam outra janela vão para o navegador
                    core.NewWindowRequested += (o, a) => { a.Handled = true; if (a.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || a.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) AbrirLink(a.Uri); };
                    // só páginas da web: nada de file://, steam://, etc. de dentro da página
                    core.NavigationStarting += (o, a) =>
                    {
                        if (!(a.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || a.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || a.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)))
                            a.Cancel = true;
                    };
                    core.PermissionRequested += (o, a) =>
                    {
                        // câmera, microfone, localização… ficam bloqueados; notificações e clipboard também
                        if (a.PermissionKind != CoreWebView2PermissionKind.OtherSensors) a.State = CoreWebView2PermissionState.Deny;
                    };
                    if (web.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        core.Navigate(web);
                    else
                    {
                        var nomeHost = Addon.Id.Replace('.', '-') + ".addon.gamemodehub";
                        core.SetVirtualHostNameToFolderMapping(nomeHost, Addon.Pasta, CoreWebView2HostResourceAccessKind.DenyCors);
                        core.Navigate($"https://{nomeHost}/{web.Replace('\\', '/')}");
                    }
                    carregando.Visibility = Visibility.Collapsed;
                }
                catch (WebView2RuntimeNotFoundException)
                {
                    carregando.Text = "Para mostrar esta página o Windows precisa do “Microsoft Edge WebView2” (já vem no Windows 11).";
                    var b = new Button { Content = "Baixar o WebView2 (Microsoft) ↗", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 60, 0, 0) };
                    b.Style = (Style)FindResource("BtnPrimario");
                    b.Click += (o, a) => AbrirLink("https://developer.microsoft.com/microsoft-edge/webview2/");
                    host.Children.Add(b);
                    _web.Visibility = Visibility.Collapsed;
                }
                catch (Exception ex)
                {
                    Log.Warn($"Addon {Addon.Id} web: {ex.Message}");
                    carregando.Text = "Não deu para abrir a página: " + ex.Message;
                }
            };
            return host;
        }

        public void Liberar()
        {
            try { _comp?.Liberar(); } catch { }
            try { _web?.Dispose(); } catch { }
            _web = null;
        }

        // ---------- ajudantes ----------
        TextBlock Sub(string texto, Thickness margem)
        {
            var t = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = margem };
            t.Style = (Style)FindResource("Sub");
            return t;
        }

        Border Chip(string texto, bool accent)
        {
            var b = new Border { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.Style = (Style)FindResource("Chip");
            if (accent) b.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            var t = new TextBlock { Text = texto, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            if (accent) t.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            b.Child = t;
            return b;
        }

        public static void AbrirLink(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch { }
        }
    }

    /// <summary>NOVO 4.3 (addon Customização): monte o seu próprio tema escolhendo 4 cores.</summary>
    public sealed class EditorCores : StackPanel
    {
        static readonly (string chave, string nome, string dica)[] Campos =
        {
            ("fundo", "Fundo", "Cor de trás de tudo"),
            ("superficie", "Cartões", "Cor dos cartões e da barra"),
            ("texto", "Texto", "Cor das letras"),
            ("destaque", "Destaque", "Botões principais, seleção e detalhes"),
        };
        readonly Dictionary<string, (TextBox caixa, Border amostra)> _campos = new();

        public EditorCores()
        {
            var d = ConfigService.Atual.TemaPersonalizado;
            Children.Add(new TextBlock { Text = "Escolha as cores e clique em Aplicar. O resto (linhas, textos apagados, sombras) o GameModeHub calcula sozinho.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Style = (Style)FindResource("Sub") });
            foreach (var (chave, nome, dica) in Campos)
            {
                var linha = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var rot = new TextBlock { Text = nome, Width = 110, VerticalAlignment = VerticalAlignment.Center, ToolTip = dica };
                var amostra = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, ToolTip = "Escolher cor" };
                amostra.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
                var caixa = new TextBox { Width = 120, MaxLength = 9, Text = d.GetValueOrDefault(chave, AtualDe(chave)), ToolTip = "Ex.: #1E1E2E" };
                var escolher = new Button { Content = "Escolher…", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                escolher.Style = (Style)FindResource("BtnSecundario");
                linha.Children.Add(rot); linha.Children.Add(amostra);
                var resto = new StackPanel { Orientation = Orientation.Horizontal };
                resto.Children.Add(caixa); resto.Children.Add(escolher);
                linha.Children.Add(resto);
                Children.Add(linha);
                _campos[chave] = (caixa, amostra);
                caixa.TextChanged += (s, e) => Pintar(chave);
                MouseButtonEventHandler abrir = (s, e) => Escolher(chave);
                amostra.MouseLeftButtonUp += abrir;
                escolher.Click += (s, e) => Escolher(chave);
                Pintar(chave);
            }
            var botoes = new WrapPanel { Margin = new Thickness(110, 6, 0, 0) };
            var aplicar = new Button { Content = "✔  Aplicar meu tema", Margin = new Thickness(0, 0, 8, 8) };
            aplicar.Style = (Style)FindResource("BtnPrimario");
            aplicar.Click += (s, e) => Aplicar();
            var copiar = new Button { Content = "Copiar do tema atual", Margin = new Thickness(0, 0, 8, 8), ToolTip = "Começa com as cores que estão na tela agora" };
            copiar.Style = (Style)FindResource("BtnSecundario");
            copiar.Click += (s, e) => { foreach (var (chave, _, _) in Campos) _campos[chave].caixa.Text = AtualDe(chave); };
            botoes.Children.Add(aplicar); botoes.Children.Add(copiar);
            Children.Add(botoes);
        }

        static string AtualDe(string chave)
        {
            string recurso = chave switch { "fundo" => "BgBrush", "superficie" => "SurfaceBrush", "texto" => "TextBrush", _ => "AccentBrush" };
            var c = Application.Current.FindResource(recurso) is SolidColorBrush b ? b.Color : Colors.Gray;
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }

        static bool Valida(string hex, out Color c)
        {
            c = Colors.Transparent;
            hex = (hex ?? "").Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(hex, "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")) return false;
            try { c = (Color)ColorConverter.ConvertFromString(hex); c.A = 255; return true; } catch { return false; }
        }

        void Pintar(string chave)
        {
            var (caixa, amostra) = _campos[chave];
            amostra.Background = Valida(caixa.Text, out var c) ? new SolidColorBrush(c) : Brushes.Transparent;
        }

        void Escolher(string chave)
        {
            var caixa = _campos[chave].caixa;
            using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true };
            if (Valida(caixa.Text, out var atual)) dlg.Color = System.Drawing.Color.FromArgb(atual.R, atual.G, atual.B);
            if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                caixa.Text = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
        }

        void Aplicar()
        {
            var novo = new Dictionary<string, string>();
            foreach (var (chave, nome, _) in Campos)
            {
                if (!Valida(_campos[chave].caixa.Text, out var c)) { ToastWindow.Mostrar("Cor inválida", $"{nome}: use o formato #RRGGBB", "⚠"); return; }
                novo[chave] = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            }
            if (Valida(novo["fundo"], out var f) && Valida(novo["texto"], out var t) && Math.Abs(ThemeService.Luminancia(f) - ThemeService.Luminancia(t)) < 0.3)
            {
                ToastWindow.Mostrar("Pouco contraste", "O texto ficaria difícil de ler nesse fundo. Escolha cores mais diferentes.", "⚠");
                return;
            }
            ConfigService.Atual.TemaPersonalizado = novo;
            AddonService.UsarTema("custom");
            ToastWindow.Mostrar("Seu tema foi aplicado", "Ele também aparece em Aparência → Tema.", "🎨");
        }
    }
}
