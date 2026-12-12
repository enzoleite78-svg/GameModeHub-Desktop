// ======================================================================================================
//  ARQUIVO: Views/EmuladoresView.cs
//  Tela "Emuladores" da lateral (3.4.26): um cartao por emulador do catalogo (Services/EmuladoresService.cs), com as pastas
//  de save achadas neste PC, o conteudo de cada uma, se ja esta ligada ao EmuSync, um tutorial "como achar a pasta" e o
//  painel "Ligar ao EmuSync" (juntar com um jogo que ja existe nos outros aparelhos ou criar um novo).
//  Montada em codigo; 3.4.27: e a aba Emuladores de Views/NuvemView.cs. So na edicao Padrao.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;
using static GameModeHub.Services.EmuladoresService;

namespace GameModeHub.Views
{
    public sealed class EmuladoresView : StackPanel
    {
        private readonly Window _dono;
        private readonly Action<string> _irPara;
        private bool _ocupado;
        private bool _lojaConferida;
        private EstadoEmuSync _emu;

        /// <summary>Uma pasta achada para um item de um emulador, com o que tem dentro e o jogo do EmuSync que já usa ela.</summary>
        private sealed record Achado(Candidato Candidato, Conteudo Conteudo, JogoEmuSync Ligado);
        private sealed record ItemVisto(Emulador Emu, Item Item, List<Achado> Achados, JogoEmuSync LigadoEmOutraPasta);

        public EmuladoresView(Window dono, Action<string> irPara) { _dono = dono; _irPara = irPara; }

        /// <summary>Chamado toda vez que a tela é aberta e pelo botão "Procurar de novo".</summary>
        public async void Atualizar()
        {
            if (_ocupado) return;
            _ocupado = true;
            try
            {
                Children.Clear();
                Children.Add(Sub("Procurando emuladores neste PC…", new Thickness(0, 16, 0, 0)));
                if (!_lojaConferida) { _lojaConferida = true; await AtualizarDaLojaAsync(); }
                _emu = await LerAsync();
                var emus = Carregar();
                var vistos = await Task.Run(() => emus.Select(e => e.Itens.Select(i => Ver(e, i)).ToList()).ToList());
                Children.Clear();
                Montar(emus, vistos);
            }
            catch (Exception ex)
            {
                Log.Error("Tela Emuladores", ex);
                Children.Clear();
                Children.Add(Sub("Não consegui montar esta tela: " + ex.Message, new Thickness(0, 10, 0, 0)));
            }
            finally { _ocupado = false; }
        }

        private ItemVisto Ver(Emulador e, Item it)
        {
            var achados = new List<Achado>();
            foreach (var c in Achar(e, it))
                achados.Add(new Achado(c, Olhar(c.Pasta), JogoDaPasta(c.Pasta)));
            // já ligado neste PC numa pasta que a busca não achou (ex.: escolhida no próprio EmuSync)
            JogoEmuSync outra = null;
            if (_emu != null && achados.All(a => a.Ligado == null))
                outra = _emu.Jogos.FirstOrDefault(j => j.Locais.TryGetValue(_emu.EsteAparelho, out var p) && Parece(it, p));
            return new ItemVisto(e, it, achados, outra);
        }

        private JogoEmuSync JogoDaPasta(string pasta) =>
            _emu?.Jogos.FirstOrDefault(j => j.Locais.TryGetValue(_emu.EsteAparelho, out var p) && Igual(p, pasta));

        // ================= MONTAGEM =================
        private void Montar(List<Emulador> emus, List<List<ItemVisto>> vistos)
        {
            // ---- topo: EmuSync ligado? ----
            var topo = new StackPanel();
            if (_emu == null)
            {
                topo.Children.Add(new TextBlock { Text = "O EmuSync não está ligado.", FontWeight = FontWeights.SemiBold, FontSize = 15 });
                topo.Children.Add(Sub("Dá para ver as pastas e os tutoriais, mas para ligar uma pasta à nuvem o motor (EmuSync) precisa estar instalado e ligado.", new Thickness(0, 4, 0, 10)));
                var b = new WrapPanel();
                b.Children.Add(Botao("🔄  Abrir a aba EmuSync", "BtnSecundario", () => _irPara?.Invoke("emusync")));
                b.Children.Add(Botao("↻  Procurar de novo", "BtnSecundario", Atualizar));
                topo.Children.Add(b);
            }
            else
            {
                int ligados = vistos.SelectMany(v => v).Count(v => v.Achados.Any(a => a.Ligado != null) || v.LigadoEmOutraPasta != null);
                int soltos = vistos.SelectMany(v => v).Count(v => v.Achados.Count > 0 && v.Achados.All(a => a.Ligado == null) && v.LigadoEmOutraPasta == null);
                topo.Children.Add(new TextBlock
                {
                    Text = soltos == 0 ? "Tudo o que eu achei já está ligado ao EmuSync." : soltos == 1 ? "1 pasta de save achada ainda não está na nuvem." : $"{soltos} pastas de save achadas ainda não estão na nuvem.",
                    FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
                });
                topo.Children.Add(Sub($"Conectado ao EmuSync deste PC ({_emu.NomeAparelho}) · {ligados} ligada(s) · {_emu.Jogos.Count} jogo(s) no EmuSync", new Thickness(0, 4, 0, 10)));
                var b = new WrapPanel();
                b.Children.Add(Botao("↻  Procurar de novo", "BtnSecundario", Atualizar));
                topo.Children.Add(b);
            }
            topo.Children.Add(Sub("Ligar uma pasta não apaga nada: antes eu mostro o que tem dentro e guardo uma cópia de segurança. Quem envia e baixa os saves é o EmuSync, do mesmo jeito que nos seus outros aparelhos.", new Thickness(0, 4, 0, 0)));
            var cTopo = Cartao(topo); cTopo.Margin = new Thickness(0, 16, 0, 0);
            Children.Add(cTopo);

            // ---- emuladores achados primeiro ----
            var pares = emus.Zip(vistos).ToList();
            var achados = pares.Where(p => p.Second.Any(v => v.Achados.Count > 0 || v.LigadoEmOutraPasta != null)).ToList();
            var outros = pares.Except(achados).ToList();
            if (achados.Count > 0)
            {
                Children.Add(Rotulo("ACHADOS NESTE PC"));
                foreach (var (e, v) in achados) Children.Add(CartaoEmulador(e, v, true));
            }
            if (outros.Count > 0)
            {
                Children.Add(Rotulo("OUTROS EMULADORES"));
                Children.Add(Sub("Não achei estes neste PC. Se você usa algum, abra o tutorial ou escolha a pasta à mão.", new Thickness(0, 0, 0, 8)));
                foreach (var (e, v) in outros) Children.Add(CartaoEmulador(e, v, false));
            }

            // ---- ponte: acrescentar emuladores ----
            var ponte = new StackPanel();
            ponte.Children.Add(new TextBlock { Text = "Falta algum emulador ou programa?", FontWeight = FontWeights.SemiBold });
            ponte.Children.Add(Sub("Qualquer pessoa pode acrescentar um emulador (ou outro programa de código aberto que guarde saves numa pasta) sem programar: basta descrever onde ele guarda os saves num arquivo de texto. Ele aparece aqui junto com os outros.", new Thickness(0, 4, 0, 10)));
            if (!string.IsNullOrEmpty(ErroExtra)) ponte.Children.Add(Sub("⚠ O arquivo tem um erro e foi ignorado: " + ErroExtra, new Thickness(0, 0, 0, 8)));
            var bp = new WrapPanel();
            bp.Children.Add(Botao("📝  Abrir o arquivo de emuladores extras", "BtnSecundario", () =>
            {
                try { Process.Start(new ProcessStartInfo("notepad.exe", "\"" + PrepararArquivoExtra() + "\"") { UseShellExecute = false }); }
                catch (Exception ex) { Log.Warn("Não abriu o arquivo extra: " + ex.Message); }
            }));
            ponte.Children.Add(bp);
            Children.Add(Rotulo("PARA QUEM QUER IR ALÉM"));
            Children.Add(Cartao(ponte));
        }

        private UIElement CartaoEmulador(Emulador e, List<ItemVisto> itens, bool achado)
        {
            var p = new StackPanel();
            var titulo = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Text = $"{e.Icone}  {e.Nome}" };
            p.Children.Add(titulo);
            p.Children.Add(Sub(e.Console + (e.Origem == "extra" ? " · do seu arquivo de extras" : ""), new Thickness(0, 2, 0, 8)));

            if (achado)
                foreach (var v in itens) p.Children.Add(BlocoItem(v));

            // tutorial e escolher à mão
            var tut = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            int n = 1;
            foreach (var passo in e.Tutorial) tut.Children.Add(new TextBlock { Text = $"{n++}.  {passo}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            if (e.Site.Length > 0) tut.Children.Add(Sub("Site oficial: " + e.Site, new Thickness(0, 2, 0, 8)));
            var esc = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (e.Itens.Any(i => i.Sub.Count > 0 || i.ChaveConfig != null))
                esc.Children.Add(Botao("📁  Escolher a pasta do emulador", "BtnSecundario", () => EscolherBase(e)));
            foreach (var it in e.Itens)
                esc.Children.Add(Botao(e.Itens.Count == 1 ? "📂  Escolher a pasta do save" : $"📂  Escolher a pasta: {it.Nome}", "BtnSecundario", () => EscolherSave(e, it)));
            tut.Children.Add(esc);
            var exp = new Expander { Header = "❓  Como achar a pasta do save", Content = tut, IsExpanded = false,Margin = new Thickness(0, 4, 0, 0) };
            exp.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            p.Children.Add(exp);

            var c = Cartao(p); c.Margin = new Thickness(0, 0, 0, 10);
            return c;
        }

        private UIElement BlocoItem(ItemVisto v)
        {
            var p = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            p.Children.Add(new TextBlock { Text = v.Item.Nome, FontWeight = FontWeights.SemiBold });
            if (v.Achados.Count == 0)
            {
                p.Children.Add(Sub(v.LigadoEmOutraPasta != null
                    ? $"✔ Já ligado ao EmuSync como “{v.LigadoEmOutraPasta.Nome}”, numa pasta escolhida no EmuSync: {v.LigadoEmOutraPasta.Locais[_emu.EsteAparelho]}"
                    : "Não achei esta pasta. Veja o tutorial abaixo.", new Thickness(0, 2, 0, 0)));
                return p;
            }
            foreach (var a in v.Achados)
            {
                var linha = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                linha.Children.Add(new TextBlock { Text = a.Candidato.Pasta, TextWrapping = TextWrapping.Wrap });
                linha.Children.Add(Sub(Resumo(a.Conteudo) + "  ·  pasta " + a.Candidato.DeOnde, new Thickness(0, 2, 0, 0)));
                if (a.Ligado != null)
                    linha.Children.Add(new TextBlock
                    {
                        Text = $"✔ Ligada ao EmuSync como “{a.Ligado.Nome}”" + (a.Ligado.Automatico ? " (automático ligado)" : " (automático desligado)"),
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), FontWeight = FontWeights.SemiBold
                    });
                var botoes = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                var painel = new ContentControl { Focusable = false };
                if (a.Ligado == null && _emu != null)
                    botoes.Children.Add(Botao("🔗  Ligar ao EmuSync", "BtnPrimario", () => painel.Content = PainelLigar(v, a, painel)));
                var abrir = Botao("📂", "BtnIcone", () => AbrirPasta(a.Candidato.Pasta));
                abrir.ToolTip = "Abrir a pasta";
                botoes.Children.Add(abrir);
                linha.Children.Add(botoes);
                linha.Children.Add(painel);
                p.Children.Add(linha);
            }
            return p;
        }

        // ================= LIGAR AO EMUSYNC =================
        private sealed class OpcaoJogo
        {
            public JogoEmuSync Jogo; public string Texto;
            public override string ToString() => Texto;
        }

        private UIElement PainelLigar(ItemVisto v, Achado a, ContentControl dono)
        {
            var c = a.Conteudo;
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = "Ligar esta pasta ao EmuSync", FontWeight = FontWeights.SemiBold, FontSize = 14 });
            p.Children.Add(Sub("O que tem nela agora: " + Resumo(c), new Thickness(0, 4, 0, 8)));
            if (c.Erro != null)
            {
                p.Children.Add(new TextBlock { Text = "Não dá para ligar uma pasta que eu não consigo ler.", TextWrapping = TextWrapping.Wrap });
                p.Children.Add(Botao("Fechar", "BtnTexto", () => dono.Content = null));
                return Moldura(p);
            }

            // jogos do EmuSync: os parecidos (mesmo emulador nos outros aparelhos) primeiro
            var opcoes = _emu.Jogos
                .Select(j => new
                {
                    j,
                    parecido = j.Locais.Any(kv => kv.Key != _emu.EsteAparelho && Parece(v.Item, kv.Value)),
                    outros = j.Locais.Keys.Count(k => k != _emu.EsteAparelho),
                    aqui = j.Locais.TryGetValue(_emu.EsteAparelho, out var aquiP) ? aquiP : null
                })
                .OrderByDescending(x => x.parecido).ThenBy(x => x.j.Nome, StringComparer.CurrentCultureIgnoreCase)
                .Select(x => new OpcaoJogo
                {
                    Jogo = x.j,
                    Texto = x.j.Nome + (x.parecido ? "  ★ parece ser este" : "")
                        + $"  ·  {x.outros} outro(s) aparelho(s)" + (x.j.BytesNuvem > 0 ? $" · {Tamanho(x.j.BytesNuvem)} na nuvem" : " · nada na nuvem")
                        + (x.aqui != null ? " · já usa outra pasta neste PC" : "")
                })
                .ToList();
            bool temParecido = opcoes.Count > 0 && opcoes[0].Texto.Contains("★");

            var rbJuntar = new RadioButton { Content = "Juntar com um jogo que já existe", GroupName = "ligar" + a.GetHashCode(), IsEnabled = opcoes.Count > 0 };
            var rbNovo = new RadioButton { Content = "Criar um jogo novo", GroupName = "ligar" + a.GetHashCode() };
            rbJuntar.SetResourceReference(StyleProperty, "Segmento"); rbNovo.SetResourceReference(StyleProperty, "Segmento");
            var seg = new WrapPanel(); seg.Children.Add(rbJuntar); seg.Children.Add(rbNovo);
            p.Children.Add(seg);

            // juntar
            var pJuntar = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var cmb = new ComboBox { ItemsSource = opcoes, SelectedIndex = opcoes.Count > 0 ? 0 : -1, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 320 };
            pJuntar.Children.Add(cmb);
            pJuntar.Children.Add(Sub("Use isto quando o mesmo emulador já sincroniza em outro aparelho (Steam Deck, outro PC, celular). Este PC passa a usar o mesmo save. As pastas dos outros aparelhos não mudam.", new Thickness(0, 6, 0, 0)));
            p.Children.Add(pJuntar);

            // novo
            var pNovo = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var nomeSugerido = v.Emu.Itens.Count == 1 ? v.Emu.Nome : $"{v.Emu.Nome} - {v.Item.Nome}";
            var txtNome = new TextBox { Text = nomeSugerido, MaxLength = 100, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 280 };
            pNovo.Children.Add(Sub("Nome no EmuSync:", new Thickness(0, 0, 0, 4)));
            pNovo.Children.Add(txtNome);
            var chkAuto = new CheckBox { Content = "Sincronizar automaticamente (vale para todos os aparelhos deste jogo)", IsChecked = false, Margin = new Thickness(0, 10, 0, 0) };
            chkAuto.SetResourceReference(StyleProperty, "Interruptor");
            pNovo.Children.Add(chkAuto);
            pNovo.Children.Add(Sub("Desligado, o EmuSync só envia e baixa quando você mandar na aba dele.", new Thickness(52, 2, 0, 0)));
            p.Children.Add(pNovo);

            void Trocar()
            {
                pJuntar.Visibility = rbJuntar.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                pNovo.Visibility = rbNovo.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            }
            rbJuntar.Checked += (s, e) => Trocar(); rbNovo.Checked += (s, e) => Trocar();
            if (temParecido) rbJuntar.IsChecked = true; else rbNovo.IsChecked = true;
            Trocar();

            p.Children.Add(Sub(c.Arquivos > 0
                ? "Antes de ligar, eu guardo uma cópia desta pasta em: " + PastaBackups
                : "A pasta está vazia, então não há o que copiar antes.", new Thickness(0, 12, 0, 0)));
            p.Children.Add(Sub("Feche o emulador antes de ligar.", new Thickness(0, 2, 0, 8)));

            var status = Sub("", new Thickness(0, 6, 0, 0));
            var botoes = new WrapPanel();
            Button ligar = null;
            ligar = Botao("🔗  Ligar agora", "BtnPrimario", async () =>
            {
                ligar.IsEnabled = false;
                try
                {
                    var erro = await Ligar(v, a, rbJuntar.IsChecked == true ? (cmb.SelectedItem as OpcaoJogo)?.Jogo : null, txtNome.Text.Trim(), chkAuto.IsChecked == true, status);
                    if (erro == null) { Atualizar(); return; }
                    status.Text = "⚠ " + erro;
                }
                finally { ligar.IsEnabled = true; }
            });
            botoes.Children.Add(ligar);
            botoes.Children.Add(Botao("Cancelar", "BtnTexto", () => dono.Content = null));
            p.Children.Add(botoes);
            p.Children.Add(status);
            return Moldura(p);
        }

        /// <summary>Confere as regras de segurança, faz a cópia e cadastra. Devolve null se deu certo, ou a mensagem do problema.</summary>
        private async Task<string> Ligar(ItemVisto v, Achado a, JogoEmuSync juntarCom, string nomeNovo, bool auto, TextBlock status)
        {
            var pasta = a.Candidato.Pasta;
            status.Text = "Conferindo a pasta de novo…";
            var c = await Task.Run(() => Olhar(pasta));   // pode ter mudado desde que a tela abriu
            if (c.Erro != null) return c.Erro;

            // o EmuSync pode ter mudado (outra aba, outro aparelho): lê de novo
            var emu = await LerAsync();
            if (emu == null) return "O EmuSync parou de responder. Abra a aba dele e tente de novo.";
            _emu = emu;
            if (JogoDaPasta(pasta) is { } ja) return $"Esta pasta já está ligada ao jogo “{ja.Nome}”.";

            if (juntarCom != null)
            {
                juntarCom = emu.Jogos.FirstOrDefault(j => j.Id == juntarCom.Id);
                if (juntarCom == null) return "Esse jogo não existe mais no EmuSync. Clique em Procurar de novo.";
                // a regra que evita repetir o caso dos memory cards em branco
                if (c.EmBranco && juntarCom.BytesNuvem > 0)
                    return "Os arquivos desta pasta estão em branco (sem nenhum dado) e a nuvem tem um save desse jogo. "
                         + "Se eu ligar assim, o save em branco pode ir por cima do bom. Mova os arquivos em branco para outra pasta "
                         + "(a pasta pode ficar vazia: aí o EmuSync baixa o save da nuvem) e tente de novo.";
                if (juntarCom.Locais.TryGetValue(emu.EsteAparelho, out var velha) && !Igual(velha, pasta))
                {
                    if (MessageBox.Show(_dono, $"O jogo “{juntarCom.Nome}” já usa outra pasta neste PC:\n\n{velha}\n\nTrocar por esta?\n\n{pasta}\n\nNenhum arquivo é apagado, só muda qual pasta o EmuSync usa neste PC.",
                            "GameModeHub — Emuladores", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return "Nada foi alterado.";
                }
                if (c.Arquivos > 0 && juntarCom.BytesNuvem > 0)
                {
                    if (MessageBox.Show(_dono, $"Esta pasta já tem saves ({Resumo(c)}) e a nuvem também tem saves de “{juntarCom.Nome}”.\n\n"
                            + "O EmuSync vai decidir qual é o mais novo. Eu guardo uma cópia desta pasta antes, para você poder voltar atrás.\n\nContinuar?",
                            "GameModeHub — Emuladores", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return "Nada foi alterado.";
                }
            }
            else
            {
                if (nomeNovo.Length == 0) return "Escreva um nome para o jogo.";
                if (emu.Jogos.Any(j => string.Equals(j.Nome.Trim(), nomeNovo, StringComparison.CurrentCultureIgnoreCase)))
                    return $"Já existe um jogo chamado “{nomeNovo}” no EmuSync. Escolha “Juntar com um jogo que já existe” ou use outro nome.";
                if (auto && MessageBox.Show(_dono, "Ligar a sincronização automática vale para todos os aparelhos que usarem este jogo, não só para este PC.\n\nContinuar?",
                        "GameModeHub — Emuladores", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return "Nada foi alterado.";
            }

            // cópia de segurança antes de qualquer coisa
            if (c.Arquivos > 0)
            {
                if (c.Bytes > LimiteBackup)
                    return $"A pasta tem {Tamanho(c.Bytes)}, grande demais para eu copiar sozinho. Faça uma cópia à mão e use a aba do EmuSync para ligar.";
                status.Text = "Guardando uma cópia de segurança…";
                try { await Task.Run(() => Backup(pasta, juntarCom?.Nome ?? nomeNovo)); }
                catch (Exception ex)
                {
                    Log.Warn("Emuladores: cópia de segurança falhou: " + ex.Message);
                    return "Não consegui fazer a cópia de segurança (" + ex.Message + "). Feche o emulador e tente de novo. Nada foi ligado.";
                }
            }

            status.Text = "Avisando o EmuSync…";
            var erro = juntarCom != null
                ? await JuntarAsync(juntarCom.Id, pasta, emu.EsteAparelho)
                : await CriarAsync(nomeNovo, pasta, auto, emu.EsteAparelho);
            if (erro != null) return erro;
            ToastWindow.Mostrar("Pasta ligada ao EmuSync", juntarCom != null ? $"{v.Emu.Nome} → {juntarCom.Nome}" : $"{v.Emu.Nome} → {nomeNovo} (novo)", "🔗");
            return null;
        }

        // ================= ESCOLHER À MÃO =================
        private void EscolherBase(Emulador e)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = $"Escolha a pasta do {e.Nome} (onde fica o programa ou a pasta de usuário dele)", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            if (!BaseServe(e, dlg.SelectedPath))
            {
                MessageBox.Show(_dono, $"Não achei as pastas de save do {e.Nome} dentro de:\n\n{dlg.SelectedPath}\n\nVeja o tutorial ou use “Escolher a pasta do save”.", "GameModeHub — Emuladores", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            GuardarEscolha("base:" + e.Id, dlg.SelectedPath);
            Atualizar();
        }

        private void EscolherSave(Emulador e, Item it)
        {
            using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = $"Escolha a pasta de {it.Nome.ToLowerInvariant()} do {e.Nome}", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var pasta = dlg.SelectedPath;
            if (Path.GetPathRoot(pasta)?.TrimEnd('\\') == pasta.TrimEnd('\\'))
            {
                MessageBox.Show(_dono, "Escolha a pasta dos saves, não o disco inteiro.", "GameModeHub — Emuladores", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            GuardarEscolha($"save:{e.Id}/{it.Id}", pasta);
            Atualizar();
        }

        private static void AbrirPasta(string p)
        {
            try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Warn("Não abriu a pasta: " + ex.Message); }
        }

        // ================= PEÇAS =================
        private static Border Moldura(UIElement c)
        {
            var b = new Border { Child = c, Padding = new Thickness(14), Margin = new Thickness(0, 8, 0, 4), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
            b.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            b.SetResourceReference(Border.BackgroundProperty, "Surface2Brush");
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
