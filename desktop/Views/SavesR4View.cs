// ======================================================================================================
//  ARQUIVO: Views/SavesR4View.cs
//  Aba "Saves do R4" da tela Sincronizar na nuvem (3.4.42, so na Padrao, montada em codigo).
//  Cartoes: CARTAO DO R4 (achado sozinho quando o microSD entra no leitor; botao Copiar para o PC), SAVES NO CARTAO (cada save com a pasta,
//  avisos de em branco e de mesmo nome em duas pastas, "Voltar uma copia" e "Ligar ao PC"), JOGAR TAMBEM NO PC (3.4.43: mandar ao cartao o que mudou no PC e levar ao PC o que mudou no 3DS),
//  COPIAS NO PC. 3.4.44: as sugestoes de "Ligar ao PC" incluem o Pokemon Fulldex e o melonDS separado (calculadas fora da tela). As regras ficam em Services/SavesR4Service.cs.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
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
                _sugestoes = leitura == null ? new() : await Task.Run(() => leitura.Saves.ToDictionary(s => s.Rel, s => SavesR4Service.Sugestoes(s), StringComparer.OrdinalIgnoreCase));
                _fulldex = await Task.Run(() => SavesR4Service.PastaFulldex);
                _situacoes = leitura == null ? new() : await Task.Run(() => leitura.Saves
                    .Select(s => (s, l: SavesR4Service.Ligacao(s.Rel))).Where(x => x.l != null)
                    .ToDictionary(x => x.s.Rel, x => SavesR4Service.Comparar(x.s, x.l), StringComparer.OrdinalIgnoreCase));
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
            MontarPc(c);
        }

        // ================= cartão <-> PC (3.4.43) =================
        private System.Collections.Generic.Dictionary<string, SavesR4Service.Situacao> _situacoes = new();
        private System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<SavesR4Service.Sugestao>> _sugestoes = new();
        private string _fulldex;

        private void MontarPc(SavesR4Service.Cartao c)
        {
            Children.Add(Peca.Rotulo("JOGAR TAMBÉM NO PC"));
            var p = new StackPanel();
            var ligados = _situacoes.Values.ToList();
            if (ligados.Count == 0)
            {
                p.Children.Add(Peca.Forte("Nenhum save ligado ao PC ainda.", 14));
                p.Children.Add(Peca.Sub("Na lista abaixo, aperte “🔗 Ligar ao PC” no save de um jogo e escolha o save dele no PC: no Pokémon Fulldex (os Pokémon), no melonDS ou no RetroArch. O app acha esses programas sozinho. Depois, o que você jogar no PC volta para o cartão por um botão aqui, e o que jogar no 3DS vai para o PC.", new Thickness(0, 4, 0, 0)));
                if (_fulldex != null) p.Children.Add(Peca.Sub("✔ Pokémon Fulldex achado. Ele manda os saves dele para a nuvem sozinho (Google Drive), então o save do R4 que for para ele chega aos outros aparelhos em que o Fulldex usa a mesma conta.", new Thickness(0, 4, 0, 0)));
                p.Children.Add(Peca.Sub("Se um programa não for achado, use “Escolher o arquivo do save” na hora de ligar.", new Thickness(0, 4, 0, 0)));
                Children.Add(Peca.Cartao(p));
                return;
            }
            var paraCartao = ligados.Where(x => x.Estado == "paracartao").ToList();
            var paraPc = ligados.Where(x => x.Estado == "parapc").ToList();
            var conflitos = ligados.Count(x => x.Estado == "conflito");
            var iguais = ligados.Count(x => x.Estado == "igual");
            p.Children.Add(Peca.Forte($"{ligados.Count} save(s) ligado(s) ao PC · {iguais} igual(is)", 14));
            var resumo = new System.Collections.Generic.List<string>();
            if (paraCartao.Count > 0) resumo.Add($"{paraCartao.Count} jogado(s) no PC, para mandar ao cartão");
            if (paraPc.Count > 0) resumo.Add($"{paraPc.Count} jogado(s) no 3DS, para levar ao PC");
            if (conflitos > 0) resumo.Add($"{conflitos} mudou nos dois lugares (escolha na lista)");
            p.Children.Add(Peca.Sub(resumo.Count > 0 ? string.Join(" · ", resumo) : "Tudo igual no cartão e no PC.", new Thickness(0, 2, 0, 0)));
            var botoes = new System.Collections.Generic.List<Button>();
            if (paraCartao.Count > 0) botoes.Add(Peca.Botao($"⬆  Mandar ao cartão o que mudou no PC ({paraCartao.Count})", "BtnPrimario", () => Varios(c, paraCartao, true)));
            if (paraPc.Count > 0) botoes.Add(Peca.Botao($"⬇  Levar ao PC o que mudou no 3DS ({paraPc.Count})", paraCartao.Count > 0 ? "BtnSecundario" : "BtnPrimario", () => Varios(c, paraPc, false)));
            if (botoes.Count > 0) p.Children.Add(Botoes(botoes.ToArray()));
            p.Children.Add(Peca.Sub("Feche o jogo antes (Fulldex, melonDS ou RetroArch). Antes de trocar, o save antigo (do cartão ou do PC) fica guardado, e save em branco nunca passa por cima de save com conteúdo.", new Thickness(0, 4, 0, 0)));
            Children.Add(Peca.Cartao(p));
        }

        private async void Varios(SavesR4Service.Cartao c, System.Collections.Generic.List<SavesR4Service.Situacao> lista, bool paraCartao)
        {
            var nomes = string.Join("\n", lista.Select(x => "• " + x.Save.Nome + "  (" + x.Save.Pasta + ")"));
            var pergunta = paraCartao ? $"Mandar ao cartão os saves que você jogou no PC?\n\n{nomes}\n\nO que está no cartão agora fica guardado no PC." : $"Levar ao PC os saves que você jogou no 3DS?\n\n{nomes}\n\nO que está no PC agora fica guardado.";
            if (MessageBox.Show(_dono, pergunta, AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _ocupado = true;
            var erros = new System.Collections.Generic.List<string>();
            int ok = 0;
            try
            {
                foreach (var x in lista)
                {
                    var r = await Task.Run(() => paraCartao ? SavesR4Service.MandarAoCartao(c, x.Save, x.Lig) : SavesR4Service.LevarAoPc(x.Save, x.Lig));
                    if (r.ok) ok++; else erros.Add($"{x.Save.Nome}: {r.texto}");
                }
            }
            catch (Exception ex) { Log.Error("Saves R4 cartão/PC", ex); erros.Add(ex.Message); }
            finally { _ocupado = false; }
            var texto = $"{ok} de {lista.Count} save(s) " + (paraCartao ? "mandado(s) ao cartão" : "levado(s) ao PC") + " e conferido(s)." + (erros.Count > 0 ? "\n\nNão deu:\n" + string.Join("\n", erros) : "");
            MessageBox.Show(_dono, texto, AppInfo.Nome, MessageBoxButton.OK, erros.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
            Atualizar();
        }

        private async void Um(SavesR4Service.Cartao c, SavesR4Service.Situacao x, bool paraCartao)
        {
            var conflito = x.Estado == "conflito" ? "\n\n⚠ Os dois mudaram. O outro lado fica guardado, mas confira se é este mesmo que você quer." : "";
            var pergunta = paraCartao ? $"Mandar ao cartão o save de “{x.Save.Nome}” que está no PC?{conflito}\n\nPC: {x.Lig.Destino}" : $"Levar ao PC o save de “{x.Save.Nome}” que está no cartão?{conflito}\n\nPC: {x.Lig.Destino}";
            if (MessageBox.Show(_dono, pergunta, AppInfo.Nome, MessageBoxButton.YesNo, conflito.Length > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _ocupado = true;
            (bool ok, string texto) r;
            try { r = await Task.Run(() => paraCartao ? SavesR4Service.MandarAoCartao(c, x.Save, x.Lig) : SavesR4Service.LevarAoPc(x.Save, x.Lig)); }
            catch (Exception ex) { Log.Error("Saves R4 cartão/PC", ex); r = (false, ex.Message); }
            finally { _ocupado = false; }
            ToastWindow.Mostrar(r.ok ? (paraCartao ? "Save no cartão" : "Save no PC") : "Não troquei o save", r.texto, r.ok ? "🎮" : "⚠");
            Atualizar();
        }

        /// <summary>Botão "Ligar ao PC" (ou o 🔗 de quem já está ligado): saves parecidos do RetroArch, criar um novo, escolher arquivo, desligar.</summary>
        private Button BotaoLigar(SavesR4Service.Save s, bool ligado)
        {
            var b = Peca.Botao(ligado ? "🔗" : "🔗  Ligar ao PC", ligado ? "BtnIcone" : "BtnSecundario", () => { });
            b.ToolTip = ligado ? "Trocar ou desligar o save do PC" : "Escolher o save deste jogo no PC (RetroArch)";
            var menu = new ContextMenu();
            foreach (var g in _sugestoes.TryGetValue(s.Rel, out var sg) ? sg : new())
            {
                var item = new MenuItem { Header = g.Rotulo.Replace("_", "__") };
                item.Click += (a, e) => Ligar(s, g.Caminho, g.Novo);
                menu.Items.Add(item);
            }
            var escolher = new MenuItem { Header = "Escolher o arquivo do save…" };
            escolher.Click += (a, e) => EscolherArquivo(s);
            menu.Items.Add(escolher);
            if (ligado)
            {
                menu.Items.Add(new Separator());
                var desligar = new MenuItem { Header = "Desligar do PC (não apaga nada)" };
                desligar.Click += (a, e) => { SavesR4Service.Desligar(s.Rel); Atualizar(); };
                menu.Items.Add(desligar);
            }
            b.ContextMenu = menu;
            b.Click += (a, e) => { menu.PlacementTarget = b; menu.IsOpen = true; Log.Info($"Saves R4: menu de ligar de {s.Rel}: " + string.Join(" | ", menu.Items.OfType<MenuItem>().Select(m => m.Header))); };
            return b;
        }

        private void Ligar(SavesR4Service.Save s, string destino, bool novo)
        {
            var fulldex = ConfigService.Atual.SavesR4Fulldex.Length > 0 && destino.StartsWith(ConfigService.Atual.SavesR4Fulldex, StringComparison.OrdinalIgnoreCase)
                ? "\n\nO Fulldex manda este save para a nuvem dele. Depois de trocar, se ele perguntar qual save manter ao abrir, escolha o deste PC." : "";
            var aviso = fulldex + (novo ? $"\n\nO arquivo ainda não existe: ele vai ser criado quando você levar o save ao PC. O nome precisa ser igual ao da ROM no PC e no Switch (sem o .nds/.gba); se não for, use “Escolher o arquivo do save”." : "");
            if (MessageBox.Show(_dono, $"Ligar o save “{s.Nome}” ({s.Pasta}) a este save do PC?\n\n{destino}{aviso}\n\nNada é copiado agora.", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SavesR4Service.Ligar(s.Rel, destino);
            Atualizar();
        }

        private void EscolherArquivo(SavesR4Service.Save s)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Save de “{s.Nome}” no PC",
                Filter = "Saves de DS e GBA (*.sav;*.srm;*.dsv)|*.sav;*.srm;*.dsv|Todos os arquivos (*.*)|*.*",
                InitialDirectory = SavesR4Service.PastaRetroArch ?? "",
            };
            if (dlg.ShowDialog(_dono) != true) return;
            Ligar(s, dlg.FileName, false);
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
                if (_situacoes.TryGetValue(s.Rel, out var x))
                {
                    detalhe += $"\n🔗 No PC: {Curto(x.Lig.Destino)}\n" + (x.Estado switch { "igual" => "✔ ", "erro" => "⚠ ", "conflito" => "⚠ ", _ => "➜ " }) + x.Texto;
                    if (x.Estado is "paracartao" or "conflito") lado.Children.Insert(0, Peca.Botao("⬆  Mandar ao cartão", x.Estado == "paracartao" ? "BtnPrimario" : "BtnSecundario", () => Um(c, x, true)));
                    if (x.Estado is "parapc" or "conflito") lado.Children.Insert(0, Peca.Botao("⬇  Levar ao PC", x.Estado == "parapc" ? "BtnPrimario" : "BtnSecundario", () => Um(c, x, false)));
                    lado.Children.Add(BotaoLigar(s, true));
                }
                else lado.Children.Add(BotaoLigar(s, false));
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

        /// <summary>Caminho do save do PC encurtado: dentro do RetroArch, só "melonDS\Jogo.sav".</summary>
        private static string Curto(string caminho)
        {
            var ra = SavesR4Service.PastaRetroArch;
            if (ra != null && caminho.StartsWith(ra.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return "RetroArch\\saves\\" + caminho.Substring(ra.TrimEnd('\\').Length + 1);
            var fd = ConfigService.Atual.SavesR4Fulldex;
            if (fd.Length > 0 && caminho.StartsWith(Path.Combine(fd, "saves") + "\\", StringComparison.OrdinalIgnoreCase)) return "Fulldex\\saves\\" + Path.GetFileName(caminho);
            return caminho;
        }

        private static string Tamanho(long b) => b >= 1024L * 1024 * 1024 ? $"{b / 1073741824.0:0.0} GB" : b >= 1024 * 1024 ? $"{b / 1048576.0:0.0} MB" : b >= 1024 ? $"{b / 1024.0:0.#} KB" : $"{b} B";
        private static void Abrir(string alvo) { try { Process.Start(new ProcessStartInfo(alvo) { UseShellExecute = true }); } catch (Exception ex) { Log.Error("Abrir " + alvo, ex); } }
    }
}
