// ======================================================================================================
//  ARQUIVO: Views/RetroArchView.cs
//  Aba "RetroArch" da tela "Sincronizar na nuvem" (3.4.30, só na edição Padrão): liga/desliga o servidor de saves do
//  RetroArch (Server/RetroArchDav.cs), mostra o endereço, o usuário e a senha para digitar no Switch (ou no Deck, ou em
//  outro PC), um passo a passo, quantos saves já estão no PC, a atividade recente e o botão para mandar a pasta também ao
//  EmuSync (Google Drive). 3.4.31/32: escolher as pastas de saves e states do RetroArch deste PC (lista vinda do EmuSync, do
//  retroarch.cfg e das pastas padrão, ou "Escolher outra pasta…"), trocar depois e ligar ao EmuSync a que faltar. Regras de segurança em Services/RetroArchNuvemService.cs.
// ======================================================================================================
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameModeHub.Core;
using GameModeHub.Services;
using R = GameModeHub.Services.RetroArchNuvemService;

namespace GameModeHub.Views
{
    public sealed class RetroArchView : StackPanel
    {
        private readonly Window _dono;
        private readonly Action<string> _irPara;
        private readonly StackPanel _atividade = new();
        private bool _ocupado;

        public RetroArchView(Window dono, Action<string> irPara)
        {
            _dono = dono; _irPara = irPara;
            R.Mudou += () => Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) MontarAtividade(); }));
        }

        public async void Atualizar()
        {
            if (_ocupado) return;
            _ocupado = true;
            try
            {
                Children.Clear();
                Montar();
                // EmuSync por último (pode demorar se estiver desligado)
                if (!R.Ligado) return;
                var cartaoEmu = new StackPanel();
                cartaoEmu.Children.Add(Sub("Conferindo o EmuSync…", new Thickness(0)));
                Children.Insert(Math.Min(3, Children.Count), Cartao(cartaoEmu, new Thickness(0, 12, 0, 0)));
                var emu = await EmuladoresService.LerAsync();
                MontarEmuSync(cartaoEmu, emu);
            }
            catch (Exception ex)
            {
                Log.Error("Tela RetroArch", ex);
                Children.Add(Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0)));
            }
            finally { _ocupado = false; }
        }

        private void Montar()
        {
            bool ligado = R.Ligado;

            // ---- topo: ligar / desligar ----
            var topo = new StackPanel();
            topo.Children.Add(new TextBlock
            {
                Text = ligado ? "🟢  O servidor de saves do RetroArch está ligado" : "O servidor de saves do RetroArch está desligado",
                FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            topo.Children.Add(Sub("O RetroArch do Switch desbloqueado (e também o do Steam Deck ou de outro PC) guarda os saves aqui neste PC pela rede de casa, usando a \"Sincronização na nuvem\" que já vem nele. Assim você continua o mesmo jogo em qualquer aparelho.", new Thickness(0, 4, 0, 10)));
            var bt = new WrapPanel();
            if (ligado)
            {
                bt.Children.Add(Botao("⏻  Desligar o servidor", "BtnSecundario", () => { R.Ligar(false); Atualizar(); }));
            }
            else
            {
                bt.Children.Add(Botao("⏻  Ligar o servidor", "BtnPrimario", () => { R.Ligar(true); Atualizar(); }));
            }
            topo.Children.Add(bt);
            if (App.Servidor == null || !App.Servidor.Rodando)
                topo.Children.Add(Sub("⚠ O servidor do celular está parado (" + (App.Servidor?.Erro ?? "desligado") + "). O RetroArch usa a mesma porta: arrume em Geral → Avançado.", new Thickness(0, 6, 0, 0)));
            Children.Add(Cartao(topo, new Thickness(0, 16, 0, 0)));

            if (!ligado)
            {
                Children.Add(Rotulo("COMO FUNCIONA"));
                Children.Add(Cartao(Passos(), new Thickness(0)));
                return;
            }

            // ---- dados para digitar ----
            var dados = new StackPanel();
            dados.Children.Add(new TextBlock { Text = "Digite isto no RetroArch", FontWeight = FontWeights.SemiBold, FontSize = 15 });
            dados.Children.Add(Sub("Em Configurações → Salvamento → Sincronização na nuvem (Settings → Saving → Cloud Sync).", new Thickness(0, 2, 0, 10)));
            dados.Children.Add(Campo("Endereço (URL)", R.Endereco));
            dados.Children.Add(Campo("Usuário (Username)", R.Usuario));
            dados.Children.Add(Campo("Senha (Password)", R.Senha));
            var bd = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            bd.Children.Add(Botao("🔑  Trocar a senha", "BtnSecundario", () =>
            {
                if (MessageBox.Show(_dono, "Trocar a senha?\n\nTodos os aparelhos que já usam o servidor vão precisar da senha nova.", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                R.NovaSenha(); Atualizar();
            }));
            dados.Children.Add(bd);
            dados.Children.Add(Sub("Funciona só com o Switch na mesma rede Wi-Fi deste PC, com o PC ligado e o " + AppInfo.Nome + " aberto (pode ficar minimizado). Fora de casa, o RetroArch só avisa que não conseguiu e tenta de novo depois.", new Thickness(0, 6, 0, 0)));
            Children.Add(Cartao(dados, new Thickness(0, 12, 0, 0)));

            // ---- o que já está aqui ----
            var (saves, states, bytes) = R.Resumo();
            var guard = new StackPanel();
            guard.Children.Add(new TextBlock
            {
                Text = saves + states == 0 ? "Ainda não chegou nenhum save." : $"Guardados neste PC: {saves} save(s) e {states} state(s) · {EmuladoresService.Tamanho(bytes)}",
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            guard.Children.Add(Sub("Antes de trocar ou apagar qualquer save eu guardo uma cópia (as " + R.CopiasPorArquivo + " mais novas de cada arquivo). E se algum aparelho tentar mandar um save em branco por cima de um save com conteúdo, eu recuso.", new Thickness(0, 4, 0, 8)));
            var bg = new WrapPanel();
            bg.Children.Add(Botao("📂  Abrir a pasta dos saves", "BtnSecundario", () => Abrir(R.PastaDe("saves"))));
            bg.Children.Add(Botao("🗄  Abrir as cópias de segurança", "BtnSecundario", () => Abrir(R.PastaBackups)));
            guard.Children.Add(bg);
            Children.Add(Cartao(guard, new Thickness(0, 12, 0, 0)));

            // ---- atividade ----
            Children.Add(Rotulo("ATIVIDADE RECENTE"));
            if (_atividade.Parent is Border antigo) antigo.Child = null;   // a tela é montada de novo a cada visita: solta do cartão anterior
            Children.Add(Cartao(_atividade, new Thickness(0)));
            MontarAtividade();

            // ---- passo a passo ----
            Children.Add(Rotulo("PASSO A PASSO NO SWITCH"));
            Children.Add(Cartao(Passos(), new Thickness(0)));
        }

        private void MontarAtividade()
        {
            _atividade.Children.Clear();
            var ev = R.Eventos();
            if (R.UltimoContato is DateTime u)
                _atividade.Children.Add(Sub($"Último contato: {u:dd/MM HH:mm} ({R.UltimoAparelho})", new Thickness(0, 0, 0, 6)));
            if (ev.Count == 0) { _atividade.Children.Add(Sub("Nada ainda desde que o " + AppInfo.Nome + " abriu. Quando o RetroArch sincronizar, aparece aqui.", new Thickness(0))); return; }
            foreach (var e in ev.Take(12))
            {
                var t = new TextBlock { Text = $"{e.Quando:HH:mm}  {(e.Problema ? "⚠ " : "")}{e.Texto}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                if (e.Problema) t.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40));
                else t.SetResourceReference(StyleProperty, "Sub");
                _atividade.Children.Add(t);
            }
        }

        private bool _trocando;   // "Trocar pastas" aberto mesmo já ligado

        private void MontarEmuSync(StackPanel p, EmuladoresService.EstadoEmuSync emu)
        {
            p.Children.Clear();
            p.Children.Add(new TextBlock { Text = "Junto com o PC, o Deck e o celular", FontWeight = FontWeights.SemiBold, FontSize = 15 });

            if (R.PastasDoPc && !_trocando) { MontarLigado(p, emu); return; }

            // ---- escolher as pastas ----
            p.Children.Add(Sub(R.PastasDoPc
                ? "Escolha as novas pastas. Eu comparo com as de agora, guardo cópia das duas e pergunto se o mesmo jogo tiver saves diferentes."
                : "Hoje os saves do Switch ficam numa pasta só dele. Escolha as pastas de saves e states do RetroArch deste PC: o Switch passa a usar as mesmas, e com o EmuSync elas vão também para os outros aparelhos.",
                new Thickness(0, 4, 0, 10)));
            var escolhas = new System.Collections.Generic.Dictionary<string, ComboBox>();
            foreach (var topo in R.Topos)
            {
                var cand = R.Candidatas(topo, emu);
                p.Children.Add(new TextBlock { Text = topo == "saves" ? "Pasta dos saves (.srm)" : "Pasta dos states (save states)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2) });
                var cb = new ComboBox { Margin = new Thickness(0, 0, 0, 2), MinWidth = 420, HorizontalAlignment = HorizontalAlignment.Stretch };
                foreach (var c in cand) cb.Items.Add(new ComboBoxItem { Content = c.Pasta + "   —   " + c.Origem, Tag = c.Pasta, ToolTip = c.Pasta });
                cb.Items.Add(new ComboBoxItem { Content = "📂  Escolher outra pasta…", Tag = "?" });
                cb.Items.Add(new ComboBoxItem { Content = R.PastasDoPc ? "(deixar como está)" : "(não ligar esta)", Tag = "" });
                var dica = Sub("", new Thickness(0, 0, 0, 8));
                cb.SelectionChanged += (s, e) =>
                {
                    if (cb.SelectedItem is not ComboBoxItem it) return;
                    if ((string)it.Tag == "?")
                    {
                        using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "Escolha a pasta de " + topo + " do RetroArch deste PC", UseDescriptionForTitle = true, ShowNewFolderButton = false };
                        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && Directory.Exists(dlg.SelectedPath))
                        {
                            var novo = new ComboBoxItem { Content = dlg.SelectedPath + "   —   escolhida por você", Tag = dlg.SelectedPath, ToolTip = dlg.SelectedPath };
                            cb.Items.Insert(0, novo); cb.SelectedItem = novo;
                        }
                        else cb.SelectedIndex = cb.Items.Count - 1;
                        return;
                    }
                    dica.Text = DicaPasta((string)it.Tag, topo, emu);
                };
                cb.SelectedIndex = cand.Count > 0 ? 0 : cb.Items.Count - 1;
                escolhas[topo] = cb;
                p.Children.Add(cb);
                p.Children.Add(dica);
            }
            if (R.Candidatas("saves", emu).Count == 0 && R.Candidatas("states", emu).Count == 0)
                p.Children.Add(Sub("Não achei o RetroArch neste PC. Se ele estiver em outro lugar, use “Escolher outra pasta…” (é a pasta “saves” que fica junto do retroarch.exe, ou a que estiver em Configurações → Diretório → Arquivos de jogo salvo).", new Thickness(0, 0, 0, 8)));

            var b = new WrapPanel();
            b.Children.Add(Botao(R.PastasDoPc ? "🔁  Trocar para estas pastas" : "🔗  Ligar a estas pastas", "BtnPrimario", () =>
            {
                string Valor(string t) => escolhas[t].SelectedItem is ComboBoxItem it && (string)it.Tag is string v && v != "?" && v.Length > 0 ? v : null;
                var (sv, st) = (Valor("saves"), Valor("states"));
                if (sv == null && st == null) { MessageBox.Show(_dono, "Escolha pelo menos uma pasta.", AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Information); return; }
                if (sv != null && st != null && string.Equals(Path.GetFullPath(sv).TrimEnd('\\'), Path.GetFullPath(st).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                { MessageBox.Show(_dono, "Saves e states precisam ser pastas diferentes.", AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                LigarPastas(sv, st);
            }));
            if (_trocando) b.Children.Add(Botao("Cancelar", "BtnSecundario", () => { _trocando = false; Atualizar(); }));
            p.Children.Add(b);

            // quem não tem RetroArch no PC ainda pode mandar a pasta própria do servidor ao EmuSync
            if (!R.PastasDoPc && emu != null && !emu.Jogos.Any(j => j.Locais.TryGetValue(emu.EsteAparelho, out var l) && EmuladoresService.Igual(l, R.Pasta)))
            {
                var outro = Botao("☁  Não uso RetroArch no PC: mandar a pasta do servidor ao EmuSync", "BtnSecundario", async () =>
                {
                    if (MessageBox.Show(_dono, "Criar o jogo \"RetroArch\" no EmuSync com a pasta própria do servidor?\n\n" + R.Pasta, AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    Directory.CreateDirectory(R.Pasta);
                    var erro = await EmuladoresService.CriarAsync("RetroArch", R.Pasta, true, emu.EsteAparelho);
                    if (erro != null) MessageBox.Show(_dono, erro, AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Warning);
                    Atualizar();
                });
                outro.Margin = new Thickness(0, 8, 0, 0);
                p.Children.Add(outro);
            }
        }

        /// <summary>O que tem na pasta e qual jogo do EmuSync já leva ela.</summary>
        private static string DicaPasta(string pasta, string topo, EmuladoresService.EstadoEmuSync emu)
        {
            if (string.IsNullOrEmpty(pasta)) return "";
            int n = 0; long bytes = 0;
            foreach (var (_, f) in R.Arquivos(pasta).Take(5000)) { n++; bytes += f.Length; }
            var txt = n == 0 ? "Pasta vazia." : $"{n} arquivo(s), {EmuladoresService.Tamanho(bytes)}.";
            if (emu == null) return txt + " (EmuSync desligado: não sei se ele leva esta pasta.)";
            var jogo = emu.Jogos.FirstOrDefault(j => j.Locais.TryGetValue(emu.EsteAparelho, out var l) && EmuladoresService.Igual(l, pasta));
            return txt + (jogo != null ? $" No EmuSync: “{jogo.Nome}” ({jogo.Locais.Count - 1} outro(s) aparelho(s))." : " Nenhum jogo do EmuSync leva esta pasta ainda (dá para ligar depois).");
        }

        /// <summary>Já ligado: mostra as pastas, quem leva cada uma no EmuSync e deixa ligar ao EmuSync a que faltar.</summary>
        private void MontarLigado(StackPanel p, EmuladoresService.EstadoEmuSync emu)
        {
            p.Children.Add(Sub("✅ O Switch usa as mesmas pastas do RetroArch deste PC. Um save que chega do Switch vai direto para elas, e um save que o EmuSync traz do Deck ou do celular o Switch baixa na próxima sincronização.", new Thickness(0, 4, 0, 8)));
            var cfg = ConfigService.Atual;
            foreach (var topo in R.Topos)
            {
                var escolhida = topo == "saves" ? cfg.RetroArchPastaSaves : cfg.RetroArchPastaStates;
                var pasta = R.PastaDe(topo);
                p.Children.Add(new TextBlock { Text = (topo == "saves" ? "Saves: " : "States: ") + pasta + (string.IsNullOrWhiteSpace(escolhida) ? "  (pasta própria do servidor)" : ""), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2) });
                if (string.IsNullOrWhiteSpace(escolhida)) continue;
                if (emu == null) { p.Children.Add(Sub("EmuSync desligado: não sei se ele leva esta pasta.", new Thickness(0, 0, 0, 4))); continue; }
                var jogo = emu.Jogos.FirstOrDefault(j => j.Locais.TryGetValue(emu.EsteAparelho, out var l) && EmuladoresService.Igual(l, pasta));
                if (jogo != null) { p.Children.Add(Sub($"No EmuSync: “{jogo.Nome}”, junto com {jogo.Locais.Count - 1} outro(s) aparelho(s).", new Thickness(0, 0, 0, 4))); continue; }
                p.Children.Add(PainelEmuSync(topo, pasta, emu));
            }
            var b = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            b.Children.Add(Botao("📂  Abrir a pasta dos saves", "BtnSecundario", () => Abrir(R.PastaDe("saves"))));
            b.Children.Add(Botao("🔁  Trocar pastas", "BtnSecundario", () => { _trocando = true; Atualizar(); }));
            b.Children.Add(Botao("↩  Voltar a usar a pasta própria", "BtnSecundario", () =>
            {
                if (MessageBox.Show(_dono, "Voltar a guardar os saves do Switch numa pasta só dele?\n\nNada é apagado nem movido, mas o Switch deixa de receber os saves dos outros aparelhos.", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                R.Desligar(); Atualizar();
            }));
            p.Children.Add(b);
        }

        /// <summary>Pasta ligada sem jogo no EmuSync: juntar a um jogo que já existe nos outros aparelhos ou criar um novo.</summary>
        private UIElement PainelEmuSync(string topo, string pasta, EmuladoresService.EstadoEmuSync emu)
        {
            var p = new StackPanel { Margin = new Thickness(12, 2, 0, 8) };
            p.Children.Add(Sub("⚠ Nenhum jogo do EmuSync leva esta pasta: ela ainda não vai para os outros aparelhos.", new Thickness(0, 0, 0, 4)));
            var cb = new ComboBox { MinWidth = 320, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
            cb.Items.Add(new ComboBoxItem { Content = "➕  Criar um jogo novo no EmuSync", Tag = null });
            var ordem = emu.Jogos.OrderByDescending(j => j.Nome.Contains("retroarch", StringComparison.OrdinalIgnoreCase) && j.Nome.Contains(topo.TrimEnd('s'), StringComparison.OrdinalIgnoreCase))
                                 .ThenByDescending(j => j.Nome.Contains("retroarch", StringComparison.OrdinalIgnoreCase)).ThenBy(j => j.Nome);
            foreach (var j in ordem) cb.Items.Add(new ComboBoxItem { Content = $"Juntar com “{j.Nome}” ({j.Locais.Count} aparelho(s))", Tag = j });
            var nome = new TextBox { Text = "RetroArch " + (topo == "saves" ? "Saves" : "States"), MinWidth = 320, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 4) };
            cb.SelectionChanged += (s, e) => nome.Visibility = (cb.SelectedItem as ComboBoxItem)?.Tag == null ? Visibility.Visible : Visibility.Collapsed;
            cb.SelectedIndex = cb.Items.Count > 1 && ordem.First().Nome.Contains("retroarch", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            var status = Sub("", new Thickness(0, 2, 0, 0));
            p.Children.Add(cb); p.Children.Add(nome);
            var b = Botao("🔗  Ligar ao EmuSync", "BtnSecundario", async () =>
            {
                var juntar = (cb.SelectedItem as ComboBoxItem)?.Tag as EmuladoresService.JogoEmuSync;
                var erro = await LigarEmuSync(pasta, juntar, nome.Text.Trim(), status);
                if (erro != null) { status.Text = erro; return; }
                Atualizar();
            });
            p.Children.Add(b); p.Children.Add(status);
            return p;
        }

        /// <summary>As mesmas regras da aba Emuladores: confere a pasta e o EmuSync de novo, nunca junta pasta em branco com nuvem cheia, guarda cópia antes.</summary>
        private async System.Threading.Tasks.Task<string> LigarEmuSync(string pasta, EmuladoresService.JogoEmuSync juntar, string nomeNovo, TextBlock status)
        {
            status.Text = "Conferindo a pasta…";
            var c = await System.Threading.Tasks.Task.Run(() => EmuladoresService.Olhar(pasta));
            if (c.Erro != null) return c.Erro;
            var emu = await EmuladoresService.LerAsync();
            if (emu == null) return "O EmuSync parou de responder. Abra a aba dele e tente de novo.";
            if (emu.Jogos.FirstOrDefault(j => j.Locais.TryGetValue(emu.EsteAparelho, out var l) && EmuladoresService.Igual(l, pasta)) is { } ja) return $"Esta pasta já está no jogo “{ja.Nome}”.";
            if (juntar != null)
            {
                juntar = emu.Jogos.FirstOrDefault(j => j.Id == juntar.Id);
                if (juntar == null) return "Esse jogo não existe mais no EmuSync.";
                if (c.EmBranco && juntar.BytesNuvem > 0)
                    return "Os arquivos desta pasta estão em branco e a nuvem tem saves desse jogo: o branco poderia ir por cima do bom. Nada foi ligado.";
                if (juntar.Locais.TryGetValue(emu.EsteAparelho, out var velha) && !EmuladoresService.Igual(velha, pasta) &&
                    MessageBox.Show(_dono, $"O jogo “{juntar.Nome}” já usa outra pasta neste PC:\n\n{velha}\n\nTrocar por esta?\n\n{pasta}\n\nNenhum arquivo é apagado.", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return "Nada foi alterado.";
                if (c.Arquivos > 0 && juntar.BytesNuvem > 0 &&
                    MessageBox.Show(_dono, $"Esta pasta já tem saves ({EmuladoresService.Resumo(c)}) e a nuvem também tem saves de “{juntar.Nome}”.\n\nO EmuSync vai decidir qual é o mais novo. Eu guardo uma cópia desta pasta antes.\n\nContinuar?", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return "Nada foi alterado.";
            }
            else
            {
                if (nomeNovo.Length == 0) return "Escreva um nome para o jogo.";
                if (emu.Jogos.Any(j => string.Equals(j.Nome.Trim(), nomeNovo, StringComparison.CurrentCultureIgnoreCase))) return $"Já existe um jogo chamado “{nomeNovo}”. Escolha juntar com ele ou use outro nome.";
            }
            if (c.Arquivos > 0)
            {
                if (c.Bytes > EmuladoresService.LimiteBackup) return $"A pasta tem {EmuladoresService.Tamanho(c.Bytes)}, grande demais para a cópia automática. Nada foi ligado.";
                status.Text = "Guardando uma cópia de segurança…";
                try { await System.Threading.Tasks.Task.Run(() => EmuladoresService.Backup(pasta, juntar?.Nome ?? nomeNovo)); }
                catch (Exception ex) { return "Não consegui fazer a cópia de segurança (" + ex.Message + "). Nada foi ligado."; }
            }
            status.Text = "Avisando o EmuSync…";
            var erro = juntar != null ? await EmuladoresService.JuntarAsync(juntar.Id, pasta, emu.EsteAparelho)
                                      : await EmuladoresService.CriarAsync(nomeNovo, pasta, true, emu.EsteAparelho);
            if (erro == null) R.Registrar($"Pasta {pasta} ligada ao EmuSync ({juntar?.Nome ?? nomeNovo})", false);
            return erro;
        }
        /// <summary>Compara, pergunta (e, se houver, mostra os conflitos), faz cópia de segurança e liga às pastas do PC.</summary>
        private async void LigarPastas(string saves, string states)
        {
            try
            {
                var plano = await System.Threading.Tasks.Task.Run(() => R.Planejar(saves, states));
                var msg = (R.PastasDoPc ? "Trocar as pastas do servidor?\n\n" : "Ligar o servidor às pastas do RetroArch deste PC?\n\n") +
                          "Saves: " + (saves ?? "(fica como está)") + "\nStates: " + (states ?? "(fica como está)") + "\n\n" +
                          $"• {plano.Copiar.Count} arquivo(s) que ainda não estão lá vão ser copiados\n" +
                          $"• {plano.Iguais} já são iguais nos dois\n" +
                          (plano.BrancosIgnorados > 0 ? $"• {plano.BrancosIgnorados} em branco não vão (não passam por cima de nada)\n" : "") +
                          "• Antes de tudo, cópia de segurança das duas pastas. Nada é apagado.";
                bool usarDoSwitch = false;
                if (plano.Conflitos.Count == 0)
                {
                    if (MessageBox.Show(_dono, msg, AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                }
                else
                {
                    var lista = string.Join("\n", plano.Conflitos.Take(12).Select(c =>
                        $"• {c.Rel}\n    Switch: {EmuladoresService.Tamanho(c.DoServidor.Length)}, chegou {c.DoServidor.LastWriteTime:dd/MM HH:mm}   |   PC: {EmuladoresService.Tamanho(c.DoPc.Length)}, de {c.DoPc.LastWriteTime:dd/MM HH:mm}"));
                    if (plano.Conflitos.Count > 12) lista += $"\n… e mais {plano.Conflitos.Count - 12}";
                    var r = MessageBox.Show(_dono, msg + $"\n\n⚠ {plano.Conflitos.Count} jogo(s) têm saves DIFERENTES no Switch e no PC:\n\n{lista}\n\n" +
                        "Qual versão fica?\n\nSim = a do SWITCH (a do PC vai para a cópia de segurança)\nNão = a do PC (o Switch baixa ela na próxima sincronização; a dele fica na cópia de segurança)\nCancelar = não ligar agora",
                        AppInfo.Nome, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
                    if (r == MessageBoxResult.Cancel || r == MessageBoxResult.None) return;
                    usarDoSwitch = r == MessageBoxResult.Yes;
                }
                var resumo = await System.Threading.Tasks.Task.Run(() => R.Ligar(plano, usarDoSwitch));
                _trocando = false;
                MessageBox.Show(_dono, resumo + ".\n\nNa próxima vez que o Switch sincronizar, ele recebe os saves do PC que ainda não tem.", AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Log.Error("RetroArch: ligar às pastas do PC", ex);
                MessageBox.Show(_dono, "Não consegui ligar às pastas (nada foi trocado na configuração): " + ex.Message, AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            Atualizar();
        }
        private static StackPanel Passos()
        {
            var p = new StackPanel();
            string[] passos =
            {
                "1. Precisa de um RetroArch com \"Sincronização na nuvem\". No Switch, a 1.22.1 (e as versões estáveis até agora) vem sem ela: instale a versão nightly (link abaixo). Antes, copie a pasta \"retroarch\" do cartão SD para o PC, por garantia.",
                "2. Aqui no " + AppInfo.Nome + ": ligue o servidor (botão lá em cima).",
                "3. No RetroArch: Configurações → Salvamento → Sincronização na nuvem. Ligue \"Sincronização na nuvem\" e escolha o serviço \"webdav\".",
                "4. Digite o Endereço, o Usuário e a Senha que aparecem nesta tela. Deixe ligado \"Sincronizar saves\" (e states, se quiser).",
                "5. Deixe DESLIGADA a \"Sincronização destrutiva\": assim nada é apagado de verdade, só guardado na pasta \"deleted\".",
                "6. Saia do menu. O RetroArch sincroniza sozinho quando abre e quando você fecha um jogo. Nesta tela, em \"Atividade recente\", você vê o que chegou.",
                "Importante: o nome do arquivo do jogo (ROM) e o núcleo (core) precisam ser iguais em todos os aparelhos, e a opção \"Organizar saves em pastas por núcleo\" igual em todos. É assim que o RetroArch sabe que é o mesmo save.",
            };
            foreach (var s in passos) p.Children.Add(new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            var b = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            b.Children.Add(Botao("🌐  Baixar a nightly do RetroArch (Switch)", "BtnSecundario", () => AbrirLink("https://buildbot.libretro.com/nightly/nintendo/switch/libnx/")));
            b.Children.Add(Botao("📖  Guia oficial da Sincronização na nuvem", "BtnSecundario", () => AbrirLink("https://docs.libretro.com/guides/cloud-sync/")));
            p.Children.Add(b);
            return p;
        }

        private UIElement Campo(string rotulo, string valor)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var r = Sub(rotulo, new Thickness(0)); r.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(r);
            var v = new TextBox { Text = valor, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 15, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
            Grid.SetColumn(v, 1); g.Children.Add(v);
            var c = Botao("📋 Copiar", "BtnSecundario", () => { try { Clipboard.SetText(valor); } catch { } });
            c.Margin = new Thickness(0);
            Grid.SetColumn(c, 2); g.Children.Add(c);
            return g;
        }

        private static void Abrir(string pasta)
        {
            try { Directory.CreateDirectory(pasta); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + pasta + "\"") { UseShellExecute = false }); }
            catch (Exception ex) { Log.Warn("Não abriu a pasta: " + ex.Message); }
        }

        private static void AbrirLink(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Log.Warn("Não abriu o link: " + ex.Message); }
        }

        private static TextBlock Rotulo(string t) { var x = new TextBlock { Text = t }; x.SetResourceReference(StyleProperty, "Rotulo"); return x; }
        private static TextBlock Sub(string t, Thickness m) { var x = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = m }; x.SetResourceReference(StyleProperty, "Sub"); return x; }
        private static Border Cartao(UIElement c, Thickness m) { var b = new Border { Child = c, Margin = m }; b.SetResourceReference(StyleProperty, "Card"); return b; }
        private static Button Botao(string texto, string estilo, Action acao)
        {
            var b = new Button { Content = texto, Margin = new Thickness(0, 0, 8, 6) };
            b.SetResourceReference(StyleProperty, estilo);
            b.Click += (s, e) => acao();
            return b;
        }
    }
}
