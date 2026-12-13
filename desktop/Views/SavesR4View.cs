// ======================================================================================================
//  ARQUIVO: Views/SavesR4View.cs
//  Aba "Saves do R4" da tela Sincronizar na nuvem (3.4.42, so na Padrao, montada em codigo).
//  Cartoes: CARTAO DO R4 (achado sozinho quando o microSD entra no leitor; botao Copiar para o PC), SAVES NO CARTAO (cada save com a pasta,
//  avisos de em branco e de mesmo nome em duas pastas, e "Voltar uma copia"), COPIAS NO PC. As regras ficam em Services/SavesR4Service.cs.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed class SavesR4View : StackPanel
    {
        private readonly Window _dono;
        private string _visto = "";
        private bool _ocupado;

        public SavesR4View(Window dono)
        {
            _dono = dono;
            // o cartão entrou ou saiu do leitor: a tela se monta de novo sozinha
            var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            relogio.Tick += (s, e) => { if (IsVisible && !_ocupado && Estado() != _visto) Atualizar(); };
            Loaded += (s, e) => relogio.Start(); Unloaded += (s, e) => relogio.Stop();
        }

        private static string Estado() { try { return string.Join(",", SavesR4Service.Cartoes().Select(c => c.Raiz)); } catch { return ""; } }

        /// <summary>Chamado toda vez que a aba é aberta (e depois de cada ação).</summary>
        public async void Atualizar()
        {
            if (_ocupado) return;
            _ocupado = true;
            try
            {
                _visto = Estado();
                var cartao = SavesR4Service.Cartoes().FirstOrDefault();
                var leitura = cartao == null ? null : await Task.Run(() => SavesR4Service.Listar(cartao.Raiz));
                var copias = await Task.Run(SavesR4Service.Copias);
                Children.Clear();
                MontarCartao(cartao, leitura);
                if (cartao != null) MontarSaves(cartao, leitura, copias);
                MontarCopias(copias);
            }
            catch (Exception ex) { Log.Error("Tela R4", ex); Children.Clear(); Children.Add(Peca.Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0))); }
            finally { _ocupado = false; }
        }

        private void MontarCartao(SavesR4Service.Cartao c, SavesR4Service.Leitura l)
        {
            Children.Add(Peca.Rotulo("CARTÃO DO R4"));
            var p = new StackPanel();
            if (c == null)
            {
                p.Children.Add(Peca.Forte("Coloque o microSD do R4 no leitor de cartão do PC.", 14));
                p.Children.Add(Peca.Sub("Desligue o 3DS, tire o R4, tire o microSD de dentro dele e coloque no leitor. A tela acha o cartão sozinha. Funciona com os saves de DS e de GBA que ficam no cartão.", new Thickness(0, 4, 0, 0)));
                p.Children.Add(Botoes(Peca.Botao("↻  Procurar de novo", "BtnSecundario", Atualizar)));
                Children.Add(Peca.Cartao(p));
                return;
            }
            p.Children.Add(Peca.Forte("✔ " + c.Nome, 14));
            var brancos = l.Saves.Count(s => s.Branco);
            p.Children.Add(Peca.Sub($"{l.Saves.Count} save(s) no cartão" + (brancos > 0 ? $", {brancos} em branco" : "") + $" · {Tamanho(c.Livre)} livres", new Thickness(0, 2, 0, 0)));
            p.Children.Add(Botoes(
                Peca.Botao("⬇  Copiar todos para o PC", "BtnPrimario", () => Copiar(c)),
                Peca.Botao("↻  Atualizar", "BtnSecundario", Atualizar)));
            p.Children.Add(Peca.Sub("Copiar só lê o cartão: nada nele é mudado. Antes de tirar o cartão do PC, use “Remover hardware com segurança” do Windows.", new Thickness(0, 4, 0, 0)));
            Children.Add(Peca.Cartao(p));
        }

        private void MontarSaves(SavesR4Service.Cartao c, SavesR4Service.Leitura l, System.Collections.Generic.List<SavesR4Service.Copia> copias)
        {
            Children.Add(Peca.Rotulo("SAVES NO CARTÃO"));
            var p = new StackPanel();
            if (l.Saves.Count == 0) p.Children.Add(Peca.Sub("Nenhum save (.sav) no cartão."));
            var repetidos = l.Saves.GroupBy(s => s.Nome, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var s in l.Saves)
            {
                var detalhe = (s.Pasta.Length > 0 ? s.Pasta : "(raiz do cartão)") + $" · {(s.Gba ? "GBA" : "DS")} · {Tamanho(s.Bytes)} · {s.Modificado:dd/MM/yyyy HH:mm}";
                if (s.Branco) detalhe += "\n⚠ Em branco: o jogo nunca gravou neste arquivo.";
                if (repetidos.Contains(s.Nome)) detalhe += "\n⚠ Existe outro save com este nome em outra pasta. Confira qual o seu jogo usa.";
                var lado = new StackPanel { Orientation = Orientation.Horizontal };
                var opcoes = SavesR4Service.Opcoes(s.Rel, s.Sha, copias);
                if (opcoes.Count > 0)
                {
                    var voltar = Peca.Botao("↩  Voltar uma cópia", "BtnSecundario", () => { });
                    voltar.ToolTip = "Coloca no cartão um save guardado no PC";
                    var menu = new ContextMenu();
                    foreach (var o in opcoes.Take(15))
                    {
                        var item = new MenuItem { Header = $"{o.Copia.Data:dd/MM/yyyy HH:mm} · {Tamanho(o.Item.Bytes)}" + (o.Copia.Pasta.StartsWith(SavesR4Service.PastaBackups, StringComparison.OrdinalIgnoreCase) ? " (estava no cartão)" : "") };
                        item.Click += (a, b) => Devolver(c, s, o);
                        menu.Items.Add(item);
                    }
                    voltar.ContextMenu = menu;
                    voltar.Click += (a, b) => { menu.PlacementTarget = voltar; menu.IsOpen = true; };
                    lado.Children.Add(voltar);
                }
                p.Children.Add(Linha((s.Branco ? "⚠ " : "✔ ") + s.Nome, detalhe, lado));
            }
            foreach (var a in l.Avisos.Take(10)) p.Children.Add(Peca.Sub("⚠ " + a, new Thickness(0, 2, 0, 0)));
            Children.Add(Peca.Cartao(p));
        }

        private void MontarCopias(System.Collections.Generic.List<SavesR4Service.Copia> copias)
        {
            Children.Add(Peca.Rotulo("CÓPIAS NO PC"));
            var p = new StackPanel();
            if (copias.Count == 0) p.Children.Add(Peca.Sub("Nenhuma ainda. Coloque o cartão e aperte “Copiar todos para o PC”."));
            foreach (var c in copias.Take(20))
            {
                var abrir = Peca.Botao("📂", "BtnIcone", () => Abrir(c.Dados)); abrir.ToolTip = "Abrir a pasta desta cópia";
                var brancos = c.Info.Saves.Count(x => x.Branco);
                p.Children.Add(Linha($"{c.Data:dd/MM/yyyy HH:mm}", $"{c.Info.Saves.Count} save(s)" + (brancos > 0 ? $" ({brancos} em branco)" : "") + $" · {c.Info.Cartao}", abrir));
            }
            p.Children.Add(Peca.Sub("O app nunca apaga estas cópias. Os saves que estavam no cartão antes de você voltar uma cópia também ficam guardados.", new Thickness(0, 4, 0, 0)));
            p.Children.Add(Botoes(Peca.Botao("📂  Abrir a pasta de todas as cópias", "BtnSecundario", () => { System.IO.Directory.CreateDirectory(SavesR4Service.PastaBase); Abrir(SavesR4Service.PastaBase); })));
            Children.Add(Peca.Cartao(p));
        }

        private async void Copiar(SavesR4Service.Cartao c)
        {
            if (_ocupado) return;
            _ocupado = true;
            (bool ok, string texto, SavesR4Service.Copia copia) r;
            try { r = await Task.Run(() => SavesR4Service.CopiarParaPc(c)); }
            catch (Exception ex) { Log.Error("Copiar saves do R4", ex); r = (false, ex.Message, null); }
            finally { _ocupado = false; }
            MessageBox.Show(_dono, r.texto, AppInfo.Nome, MessageBoxButton.OK, r.ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            Atualizar();
        }

        private async void Devolver(SavesR4Service.Cartao c, SavesR4Service.Save s, SavesR4Service.Opcao o)
        {
            var aviso = s.Bytes != o.Item.Bytes ? $"\n\n⚠ O tamanho é diferente do save que está no cartão ({Tamanho(o.Item.Bytes)} contra {Tamanho(s.Bytes)}). Só continue se tiver certeza de que é o mesmo jogo." : "";
            if (MessageBox.Show(_dono, $"Colocar no cartão o save de “{s.Nome}” de {o.Copia.Data:dd/MM/yyyy HH:mm}?\n\nPasta: {s.Pasta}\n\nO save que está no cartão agora fica guardado no PC (dá para desfazer).{aviso}",
                AppInfo.Nome, MessageBoxButton.YesNo, s.Bytes != o.Item.Bytes ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _ocupado = true;
            (bool ok, string texto) r;
            try { r = await Task.Run(() => SavesR4Service.Devolver(c, o)); }
            catch (Exception ex) { Log.Error("Devolver save do R4", ex); r = (false, ex.Message); }
            finally { _ocupado = false; }
            ToastWindow.Mostrar(r.ok ? "Save no cartão" : "Não coloquei o save", r.texto, r.ok ? "🎮" : "⚠");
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

        private static string Tamanho(long b) => b >= 1024L * 1024 * 1024 ? $"{b / 1073741824.0:0.0} GB" : b >= 1024 * 1024 ? $"{b / 1048576.0:0.0} MB" : b >= 1024 ? $"{b / 1024.0:0.#} KB" : $"{b} B";
        private static void Abrir(string alvo) { try { Process.Start(new ProcessStartInfo(alvo) { UseShellExecute = true }); } catch (Exception ex) { Log.Error("Abrir " + alvo, ex); } }
    }
}
