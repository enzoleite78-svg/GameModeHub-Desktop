// ======================================================================================================
//  ARQUIVO: Views/ComponentePageView.cs
//  Aba do componente (EmuSync): instalar -> ligar -> WebView2 com a interface dele. Ponte window.electron para escolher pasta/abrir link. Logica em ComponenteService.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace GameModeHub.Views
{
    /// <summary>
    /// NOVO 4.4: conteúdo da aba de um addon com "componente integrado" (ex.: EmuSync).
    /// 1) ainda não baixado → explica e mostra o botão "Baixar e ativar";
    /// 2) baixado → liga o motor escondido e mostra a interface do programa dentro desta aba.
    /// </summary>
    public sealed class ComponentePageView : Grid
    {
        readonly AddonManifest _a;
        readonly Window _dono;
        readonly ComponenteAddon _c;
        WebView2 _web;
        CancellationTokenSource _cts;
        bool _liberado;

        public ComponentePageView(AddonManifest a, Window dono)
        {
            _a = a; _dono = dono; _c = a.Componente;
            Margin = new Thickness(34, 0, 34, 12);
            Loaded += (s, e) => Montar();
        }

        void Montar()
        {
            Children.Clear();
            if (ComponenteService.Pronto(_a)) _ = LigarEMostrar();
            else MostrarInstalar();
        }

        // ---------- 1) instalar ----------
        void MostrarInstalar(string erro = null)
        {
            Children.Clear();
            var pilha = new StackPanel { MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var card = new Border { Style = (Style)FindResource("Card") };
            var cont = new StackPanel();
            cont.Children.Add(new TextBlock { Text = $"{_a.Icone}  Ativar o {_a.AppOriginal?.Nome ?? _a.Nome} dentro do GameModeHub", FontWeight = FontWeights.SemiBold, FontSize = 16, TextWrapping = TextWrapping.Wrap });
            cont.Children.Add(Sub($"Ele roda escondido dentro do GameModeHub — você não precisa instalar nenhum outro programa. O GameModeHub vai baixar cerca de {_c.TamanhoMB} MB do GitHub e conferir se o arquivo é o certo antes de usar.", new Thickness(0, 8, 0, 0)));
            var lic = $"{_a.AppOriginal?.Nome ?? _a.Nome} é um programa livre criado por {(_a.AppOriginal?.Autor.Length > 0 ? _a.AppOriginal.Autor : "outra pessoa")}" + (_c.Licenca.Length > 0 ? $" (licença {_c.Licenca})" : "") + ". O GameModeHub não altera nada nele.";
            cont.Children.Add(Sub(lic, new Thickness(0, 8, 0, 0)));
            if (_c.CodigoFonte.Length > 0)
            {
                var fonte = new Button { Content = "Ver o código-fonte ↗", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), ToolTip = _c.CodigoFonte };
                fonte.Style = (Style)FindResource("BtnSecundario");
                fonte.Click += (s, e) => AddonPageView.AbrirLink(_c.CodigoFonte);
                cont.Children.Add(fonte);
            }

            var estado = Sub(erro ?? "", new Thickness(0, 12, 0, 0));
            if (erro != null) estado.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            var barra = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
            var botao = new Button { Content = erro != null ? "↻  Tentar de novo" : "⬇  Baixar e ativar", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
            botao.Style = (Style)FindResource("BtnPrimario");
            botao.Click += async (s, e) =>
            {
                botao.IsEnabled = false; barra.Visibility = Visibility.Visible; barra.Value = 0;
                estado.ClearValue(TextBlock.ForegroundProperty); estado.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                estado.Text = "Baixando…";
                _cts = new CancellationTokenSource();
                try
                {
                    var prog = new Progress<(long lido, long total)>(t =>
                    {
                        barra.Value = t.total > 0 ? 100.0 * t.lido / t.total : 0;
                        estado.Text = $"Baixando… {t.lido / 1048576} de {Math.Max(t.total / 1048576, 1)} MB";
                    });
                    await ComponenteService.BaixarAsync(_a, prog, _cts.Token);
                    if (_liberado) return;
                    Montar();
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Log.Warn($"Baixar componente {_a.Id}: {ex.Message}");
                    if (!_liberado) MostrarInstalar(ex is System.Net.Http.HttpRequestException ? "Sem conexão ou o GitHub não respondeu. Tente de novo." : "Não deu certo: " + ex.Message);
                }
            };
            cont.Children.Add(botao); cont.Children.Add(barra); cont.Children.Add(estado);
            card.Child = cont;
            pilha.Children.Add(card);
            Children.Add(new ScrollViewer { Content = pilha, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        }

        // ---------- 2) ligar e mostrar ----------
        async System.Threading.Tasks.Task LigarEMostrar()
        {
            Children.Clear();
            var msg = Sub("Ligando o motor…", new Thickness(0));
            msg.HorizontalAlignment = HorizontalAlignment.Center; msg.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(msg);

            var r = await ComponenteService.IniciarAsync(_a);
            if (_liberado) return;
            if (!r.Ok)
            {
                Children.Clear();
                var pilha = new StackPanel { MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                var card = new Border { Style = (Style)FindResource("Card") };
                var cont = new StackPanel();
                cont.Children.Add(new TextBlock { Text = "⚠  Não consegui ligar o motor", FontWeight = FontWeights.SemiBold, FontSize = 16 });
                cont.Children.Add(Sub(r.Erro, new Thickness(0, 8, 0, 0)));
                var b = new Button { Content = "↻  Tentar de novo", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
                b.Style = (Style)FindResource("BtnPrimario");
                b.Click += (s, e) => Montar();
                cont.Children.Add(b);
                card.Child = cont; pilha.Children.Add(card);
                Children.Add(pilha);
                return;
            }
            await MostrarWebAsync(r.Modo);
        }

        async System.Threading.Tasks.Task MostrarWebAsync(ComponenteService.Modo modo)
        {
            Children.Clear();
            var raiz = new DockPanel();
            var faixa = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(faixa, Dock.Top);
            if (modo == ComponenteService.Modo.Externo)
            {
                var aviso = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 8) };
                aviso.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
                aviso.Child = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = $"ℹ  O {_a.AppOriginal?.Nome ?? _a.Nome} que já está instalado no PC está em uso. Para ficar só com o GameModeHub: 1) faça a cópia de segurança, 2) libere a pasta de dados (pede permissão do Windows), 3) desinstale o original em Configurações do Windows → Aplicativos e reabra esta aba. Seus jogos e logins continuam." };
                DockPanel.SetDock(aviso, Dock.Top);
                raiz.Children.Add(aviso);
                if (_c.Dados.Length > 0)
                {
                    var bk = new Button { Content = "💾  Cópia de segurança dos dados", Margin = new Thickness(0, 0, 8, 0), ToolTip = "Copia seus jogos e logins para a pasta Documentos" };
                    bk.Style = (Style)FindResource("BtnSecundario");
                    bk.Click += (s, e) =>
                    {
                        try
                        {
                            var d = ComponenteService.FazerBackupDosDados(_a);
                            ToastWindow.Mostrar("Cópia feita", d, "💾");
                            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + d + "\"")?.Dispose(); } catch { }
                        }
                        catch (Exception ex) { ToastWindow.Mostrar("Não deu para copiar", ex.Message, "⚠"); }
                    };
                    faixa.Children.Add(bk);
                }
            }
            else
            {
                var re = new Button { Content = "↻  Reiniciar o motor", Margin = new Thickness(0, 0, 8, 0), ToolTip = "Desliga e liga de novo o programa que roda escondido" };
                re.Style = (Style)FindResource("BtnSecundario");
                re.Click += async (s, e) =>
                {
                    re.IsEnabled = false;
                    ComponenteService.Parar();
                    await LigarEMostrar();
                };
                faixa.Children.Add(re);
            }
            if (_c.Dados.Length > 0 && await System.Threading.Tasks.Task.Run(() => ComponenteService.DadosPrecisamDeLiberacao(_a)))
            {
                var lib = new Button { Content = "🔓  Liberar a pasta de dados", Margin = new Thickness(0, 0, 8, 0), ToolTip = "O Windows vai pedir permissão. Só a pasta de dados do programa é liberada para o seu usuário." };
                lib.Style = (Style)FindResource("BtnSecundario");
                lib.Click += async (s, e) =>
                {
                    lib.IsEnabled = false;
                    bool ok = await System.Threading.Tasks.Task.Run(() => ComponenteService.LiberarDados(_a));
                    if (ok) { ToastWindow.Mostrar("Pasta liberada", "O GameModeHub já pode guardar os dados do programa.", "🔓"); lib.Visibility = Visibility.Collapsed; }
                    else { lib.IsEnabled = true; ToastWindow.Mostrar("Não foi liberada", "Você precisa aceitar o aviso do Windows.", "⚠"); }
                };
                faixa.Children.Add(lib);
            }
            if (faixa.Children.Count > 0) raiz.Children.Add(faixa);

            var host = new Grid();
            _web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent };
            host.Children.Add(_web);
            raiz.Children.Add(host);
            Children.Add(raiz);

            try
            {
                Directory.CreateDirectory(Paths.WebDir);
                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Paths.WebDir, _a.Id));
                await _web.EnsureCoreWebView2Async(env);
                var core = _web.CoreWebView2;
                var nomeHost = _a.Id.Replace('.', '-') + ".addon.gamemodehub";
                var origem = $"https://{nomeHost}/";
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                // a ponte só existe para a interface do próprio componente (mesma origem)
                core.Settings.IsWebMessageEnabled = _c.Ponte == "electron";
                core.NewWindowRequested += (o, ev) => { ev.Handled = true; AddonPageView.AbrirLink(ev.Uri); };
                core.NavigationStarting += (o, ev) =>
                {
                    bool nossa = ev.Uri.StartsWith(origem, StringComparison.OrdinalIgnoreCase);
                    if (!nossa && !ev.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) { ev.Cancel = true; AddonPageView.AbrirLink(ev.Uri); }
                };
                core.PermissionRequested += (o, ev) => ev.State = CoreWebView2PermissionState.Deny;
                if (_c.Ponte == "electron")
                {
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(ScriptPonteElectron(_c.Porta));
                    core.WebMessageReceived += (o, ev) => AoReceberMensagem(core, ev, origem);
                }
                core.SetVirtualHostNameToFolderMapping(nomeHost, ComponenteService.PastaInterface(_a), CoreWebView2HostResourceAccessKind.Allow);
                core.Navigate(origem + _c.Pagina);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                host.Children.Clear();
                var t = Sub("Para mostrar esta página o Windows precisa do “Microsoft Edge WebView2” (já vem no Windows 11).", new Thickness(0));
                t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
                host.Children.Add(t);
            }
            catch (Exception ex)
            {
                Log.Warn($"Componente {_a.Id} web: {ex.Message}");
                host.Children.Clear();
                var t = Sub("Não deu para abrir a interface: " + ex.Message, new Thickness(0));
                t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
                host.Children.Add(t);
            }
        }

        // ---------- ponte "electron": a interface do EmuSync pede escolher pasta e abrir link ----------
        static string ScriptPonteElectron(int porta) => @"
(function(){
  if (window.electron) return;
  var pend = {}, n = 0;
  window.chrome.webview.addEventListener('message', function(e){ var d = e.data; if (d && pend[d.id]) { pend[d.id](d.r); delete pend[d.id]; } });
  function call(tipo, arg){ return new Promise(function(res){ var id = ++n; pend[id] = res; window.chrome.webview.postMessage({ id: id, tipo: tipo, arg: arg }); }); }
  window.electron = {
    ipcRenderer: { sendMessage: function(){}, on: function(){ return function(){}; }, once: function(){} },
    openDirectory: function(p){ return call('pasta', p || null); },
    openExternalLink: function(l){ return call('abrir', l); },
    apiUrl: 'http://localhost:" + porta + @"',
    releaseVersion: '',
    isWindows: true, isLinux: false, isMac: false
  };
})();";

        void AoReceberMensagem(CoreWebView2 core, CoreWebView2WebMessageReceivedEventArgs ev, string origem)
        {
            try
            {
                if (!ev.Source.StartsWith(origem, StringComparison.OrdinalIgnoreCase)) return;   // só a interface do componente
                using var doc = JsonDocument.Parse(ev.WebMessageAsJson);
                var raiz = doc.RootElement;
                int id = raiz.GetProperty("id").GetInt32();
                string tipo = raiz.GetProperty("tipo").GetString() ?? "";
                string arg = raiz.TryGetProperty("arg", out var av) && av.ValueKind == JsonValueKind.String ? av.GetString() : null;
                object resposta = null;
                if (tipo == "pasta")
                {
                    var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Escolha a pasta" };
                    if (!string.IsNullOrWhiteSpace(arg) && Directory.Exists(arg)) dlg.InitialDirectory = arg;
                    if (dlg.ShowDialog(_dono) == true) resposta = dlg.FolderName;
                }
                else if (tipo == "abrir") AddonPageView.AbrirLink(arg);   // só http(s)
                core.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, r = resposta }));
            }
            catch (Exception ex) { Log.Warn("Ponte do componente: " + ex.Message); }
        }

        TextBlock Sub(string texto, Thickness margem)
        {
            var t = new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = margem };
            t.Style = (Style)FindResource("Sub");
            return t;
        }

        public void Liberar()
        {
            _liberado = true;
            try { _cts?.Cancel(); } catch { }
            try { _web?.Dispose(); } catch { }
            _web = null;
        }
    }
}
