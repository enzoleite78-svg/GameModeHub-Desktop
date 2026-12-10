// ======================================================================================================
//  ARQUIVO: Views/NuvemJogosView.cs
//  Aba "Jogos" da tela Sincronizar na nuvem (3.4.27): a lista de jogos do EmuSync redesenhada no visual do GameModeHub.
//  Cada jogo: estado (em dia / vai enviar / vai baixar / sem pasta aqui), tamanho na nuvem, ultima sincronizacao e de qual
//  aparelho, em quais aparelhos ele esta, e os botoes Sincronizar agora, Automatico, Renomear e Abrir pasta.
//  Logica em Services/NuvemService.cs (a protecao contra enviar pasta vazia/em branco fica la). So na edicao Padrao.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GameModeHub.Core;
using GameModeHub.Services;
using Estado = GameModeHub.Services.NuvemService.Estado;

namespace GameModeHub.Views
{
    public sealed class NuvemJogosView : StackPanel
    {
        private readonly Window _dono;
        private readonly Action<string> _irPara;
        private NuvemService.Situacao _sit;
        private bool _ocupado;
        private bool _sincronizando;

        public NuvemJogosView(Window dono, Action<string> irPara) { _dono = dono; _irPara = irPara; }

        public async void Atualizar()
        {
            if (_ocupado || _sincronizando) return;
            _ocupado = true;
            try
            {
                Children.Clear();
                Children.Add(Sub("Perguntando ao EmuSync…", new Thickness(0, 16, 0, 0)));
                _sit = await NuvemService.LerAsync();
                Children.Clear();
                if (_sit == null) { MontarDesligado(); return; }
                Montar();
            }
            catch (Exception ex)
            {
                Log.Error("Tela Nuvem/Jogos", ex);
                Children.Clear();
                Children.Add(Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0)));
            }
            finally { _ocupado = false; }
        }

        private void MontarDesligado()
        {
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = "O EmuSync não está ligado.", FontWeight = FontWeights.SemiBold, FontSize = 15 });
            p.Children.Add(Sub("Abra a aba EmuSync (ela liga o motor) ou instale o addon na loja, e volte aqui.", new Thickness(0, 4, 0, 10)));
            var b = new WrapPanel();
            b.Children.Add(Botao("🔄  Abrir a aba EmuSync", "BtnPrimario", () => _irPara?.Invoke("emusync")));
            b.Children.Add(Botao("↻  Tentar de novo", "BtnSecundario", Atualizar));
            p.Children.Add(b);
            var c = Cartao(p); c.Margin = new Thickness(0, 16, 0, 0);
            Children.Add(c);
        }

        private void Montar()
        {
            var jogos = _sit.Jogos;
            int Conta(Estado e) => jogos.Count(j => j.Estado == e);
            int atencao = Conta(Estado.PrecisaEnviar) + Conta(Estado.PrecisaBaixar);

            // ---- resumo ----
            var r = new StackPanel();
            r.Children.Add(new TextBlock
            {
                Text = jogos.Count == 0 ? "Nenhum jogo no EmuSync ainda." : atencao == 0 ? "Tudo em dia." : atencao == 1 ? "1 jogo está esperando sincronizar." : $"{atencao} jogos estão esperando sincronizar.",
                FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            var auto = _sit.MinutosAutomatico is int m && m > 0 ? $" · o automático roda a cada {m} min com o EmuSync aberto" : "";
            r.Children.Add(Sub($"{jogos.Count} jogo(s) · {Conta(Estado.EmDia)} em dia · {Conta(Estado.SemPasta)} sem pasta neste PC{auto}", new Thickness(0, 4, 0, 10)));
            var aparelhos = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var a in _sit.Aparelhos.OrderByDescending(a => a.EsteAqui).ThenBy(a => a.Nome))
                aparelhos.Children.Add(Chip((a.Sistema == 2 ? "🐧 " : "💻 ") + a.Nome + (a.EsteAqui ? " (este PC)" : "")));
            r.Children.Add(aparelhos);
            var bs = new WrapPanel();
            bs.Children.Add(Botao("↻  Atualizar", "BtnSecundario", Atualizar));
            bs.Children.Add(Botao("🕹  Ligar um emulador", "BtnSecundario", () => _irPara?.Invoke("emuladores")));
            r.Children.Add(bs);
            var cr = Cartao(r); cr.Margin = new Thickness(0, 16, 0, 0);
            Children.Add(cr);

            if (jogos.Count == 0) return;
            Children.Add(Rotulo("SEUS JOGOS"));
            // primeiro os que precisam de algo, depois em dia, depois os que não estão neste PC
            int Ordem(Estado e) => e switch { Estado.PrecisaEnviar => 0, Estado.PrecisaBaixar => 0, Estado.Desconhecido => 1, Estado.EmDia => 2, _ => 3 };
            foreach (var j in jogos.OrderBy(j => Ordem(j.Estado)).ThenBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase))
                Children.Add(CartaoJogo(j));
        }

        private UIElement CartaoJogo(NuvemService.Jogo j)
        {
            var (cor, texto) = j.Estado switch
            {
                Estado.EmDia => (Color.FromRgb(0x30, 0xB8, 0x6A), "Em dia"),
                Estado.PrecisaEnviar => (Color.FromRgb(0xF5, 0xB3, 0x01), "Este PC tem um save mais novo: vai enviar para a nuvem"),
                Estado.PrecisaBaixar => (Color.FromRgb(0x3B, 0x8E, 0xEA), "A nuvem tem um save mais novo: vai baixar para este PC"),
                Estado.SemPasta => (Color.FromRgb(0x8B, 0x92, 0x9C), "Não tem pasta neste PC"),
                _ => (Color.FromRgb(0x8B, 0x92, 0x9C), "Estado desconhecido"),
            };
            j.Locais.TryGetValue(_sit.Este.Id, out var pastaAqui);

            var p = new StackPanel();
            var linha = new DockPanel();
            var bola = new Ellipse { Width = 12, Height = 12, Margin = new Thickness(0, 5, 12, 0), VerticalAlignment = VerticalAlignment.Top, Fill = new SolidColorBrush(cor) };
            DockPanel.SetDock(bola, Dock.Left);
            linha.Children.Add(bola);
            var txt = new StackPanel();
            txt.Children.Add(new TextBlock { Text = j.Nome, FontWeight = FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap });
            txt.Children.Add(new TextBlock { Text = texto, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var det = (j.BytesNuvem > 0 ? "na nuvem: " + EmuladoresService.Tamanho(j.BytesNuvem) : "nada na nuvem");
            if (j.UltimaSync is { } u) det += $" · última vez em {u:dd/MM/yyyy HH:mm}" + (j.UltimoAparelho != null ? " por " + NomeAparelho(j.UltimoAparelho) : "");
            det += j.Automatico ? " · automático ligado" : " · automático desligado";
            txt.Children.Add(Sub(det, new Thickness(0, 2, 0, 0)));
            var onde = string.Join(", ", j.Locais.Keys.Select(NomeAparelho));
            txt.Children.Add(Sub(j.Locais.Count == 0 ? "Nenhum aparelho tem pasta para este jogo." : "Aparelhos: " + onde, new Thickness(0, 2, 0, 0)));
            if (!string.IsNullOrWhiteSpace(pastaAqui)) txt.Children.Add(Sub("Pasta neste PC: " + pastaAqui, new Thickness(0, 2, 0, 0)));
            linha.Children.Add(txt);
            p.Children.Add(linha);

            var status = Sub("", new Thickness(24, 4, 0, 0)); status.Visibility = Visibility.Collapsed;
            var nomePainel = new ContentControl { Focusable = false, Margin = new Thickness(24, 0, 0, 0) };
            var botoes = new WrapPanel { Margin = new Thickness(24, 10, 0, 0) };
            if (!string.IsNullOrWhiteSpace(pastaAqui))
            {
                Button sync = null;
                sync = Botao("⟳  Sincronizar agora", "BtnPrimario", async () => await Sincronizar(j, sync, status));
                botoes.Children.Add(sync);
            }
            var chk = new CheckBox { Content = "Automático", IsChecked = j.Automatico, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 4, 16, 6), ToolTip = "Vale para todos os aparelhos deste jogo" };
            chk.SetResourceReference(StyleProperty, "Interruptor");
            // Checked/Unchecked (e não Click): vale para mouse, teclado, controle e acessibilidade
            chk.Checked += async (s, e) => { if (!_revertendo) await TrocarAutomatico(j, chk, status); };
            chk.Unchecked += async (s, e) => { if (!_revertendo) await TrocarAutomatico(j, chk, status); };
            botoes.Children.Add(chk);
            botoes.Children.Add(Botao("✏  Renomear", "BtnSecundario", () => nomePainel.Content = PainelNome(j, nomePainel, status)));
            if (!string.IsNullOrWhiteSpace(pastaAqui) && Directory.Exists(pastaAqui))
            {
                var abrir = Botao("📂", "BtnIcone", () =>
                {
                    try { Process.Start(new ProcessStartInfo(pastaAqui) { UseShellExecute = true }); }
                    catch (Exception ex) { Log.Warn("Não abriu a pasta: " + ex.Message); }
                });
                abrir.ToolTip = "Abrir a pasta deste PC";
                botoes.Children.Add(abrir);
            }
            p.Children.Add(botoes);
            p.Children.Add(nomePainel);
            p.Children.Add(status);
            var c = Cartao(p); c.Margin = new Thickness(0, 0, 0, 10);
            return c;
        }

        private string NomeAparelho(string id) => _sit.Aparelhos.FirstOrDefault(a => a.Id == id)?.Nome ?? "outro aparelho";

        private async Task Sincronizar(NuvemService.Jogo j, Button botao, TextBlock status)
        {
            if (_sincronizando) return;
            _sincronizando = true;
            botao.IsEnabled = false;
            status.Visibility = Visibility.Visible;
            status.Text = "Conferindo a pasta deste PC…";
            var tarefa = NuvemService.SincronizarAsync(j, _sit.Este.Id);
            // mostra o andamento enquanto o EmuSync trabalha
            while (!tarefa.IsCompleted)
            {
                await Task.WhenAny(tarefa, Task.Delay(700));
                if (tarefa.IsCompleted) break;
                var pr = await NuvemService.ProgressoAsync(j.Id);
                if (pr is { } x) status.Text = "Sincronizando… " + (x.pct is double d ? $"{d:0}%" : "") + (string.IsNullOrWhiteSpace(x.etapa) ? "" : " · " + x.etapa);
            }
            var erro = await tarefa;
            _sincronizando = false;
            botao.IsEnabled = true;
            if (erro != null) { status.Text = "⚠ " + erro; return; }
            ToastWindow.Mostrar("Sincronizado", j.Nome, "☁");
            Atualizar();
        }

        private bool _revertendo;
        private void Reverter(CheckBox chk, bool valor) { _revertendo = true; try { chk.IsChecked = valor; } finally { _revertendo = false; } }

        private async Task TrocarAutomatico(NuvemService.Jogo j, CheckBox chk, TextBlock status)
        {
            bool novo = chk.IsChecked == true;
            if (novo && MessageBox.Show(_dono, $"Ligar o automático de “{j.Nome}”?\n\nIsso vale para todos os aparelhos deste jogo, não só para este PC: cada um envia e baixa sozinho de tempos em tempos.",
                    "GameModeHub — Nuvem", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            { Reverter(chk, false); return; }
            chk.IsEnabled = false;
            var erro = await NuvemService.AutomaticoAsync(j.Id, novo);
            chk.IsEnabled = true;
            if (erro != null)
            {
                Reverter(chk, !novo);
                status.Visibility = Visibility.Visible; status.Text = "⚠ " + erro;
                return;
            }
            ToastWindow.Mostrar(novo ? "Automático ligado" : "Automático desligado", j.Nome, "☁");
        }

        private UIElement PainelNome(NuvemService.Jogo j, ContentControl dono, TextBlock status)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            var txt = new TextBox { Text = j.Nome, MaxLength = 100, MinWidth = 260 };
            p.Children.Add(txt);
            Button ok = null;
            ok = Botao("Salvar", "BtnPrimario", async () =>
            {
                var nome = txt.Text.Trim();
                if (nome.Length == 0 || nome == j.Nome) { dono.Content = null; return; }
                if (_sit.Jogos.Any(x => x.Id != j.Id && string.Equals(x.Nome.Trim(), nome, StringComparison.CurrentCultureIgnoreCase)))
                { status.Visibility = Visibility.Visible; status.Text = $"⚠ Já existe um jogo chamado “{nome}”."; return; }
                ok.IsEnabled = false;
                var erro = await NuvemService.RenomearAsync(j.Id, nome);
                ok.IsEnabled = true;
                if (erro != null) { status.Visibility = Visibility.Visible; status.Text = "⚠ " + erro; return; }
                Atualizar();
            });
            ok.Margin = new Thickness(8, 0, 0, 0);
            p.Children.Add(ok);
            p.Children.Add(Botao("Cancelar", "BtnTexto", () => dono.Content = null));
            return p;
        }

        // ================= PEÇAS =================
        private static Border Chip(string t)
        {
            var b = new Border { Child = new TextBlock { Text = t, FontSize = 12 }, Margin = new Thickness(0, 0, 6, 6) };
            b.SetResourceReference(StyleProperty, "Chip");
            return b;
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
