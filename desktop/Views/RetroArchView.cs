// ======================================================================================================
//  ARQUIVO: Views/RetroArchView.cs
//  Aba "RetroArch" da tela "Sincronizar na nuvem" (3.4.30, só na edição Padrão): liga/desliga o servidor de saves do
//  RetroArch (Server/RetroArchDav.cs), mostra o endereço, o usuário e a senha para digitar no Switch (ou no Deck, ou em
//  outro PC), um passo a passo, quantos saves já estão no PC, a atividade recente e o botão para mandar a pasta também ao
//  EmuSync (Google Drive). Regras de segurança em Services/RetroArchNuvemService.cs.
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
            bg.Children.Add(Botao("📂  Abrir a pasta dos saves", "BtnSecundario", () => Abrir(R.Pasta)));
            bg.Children.Add(Botao("🗄  Abrir as cópias de segurança", "BtnSecundario", () => Abrir(R.PastaBackups)));
            guard.Children.Add(bg);
            Children.Add(Cartao(guard, new Thickness(0, 12, 0, 0)));

            // ---- atividade ----
            Children.Add(Rotulo("ATIVIDADE RECENTE"));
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

        private void MontarEmuSync(StackPanel p, EmuladoresService.EstadoEmuSync emu)
        {
            p.Children.Clear();
            p.Children.Add(new TextBlock { Text = "Também no Google Drive (EmuSync)", FontWeight = FontWeights.SemiBold, FontSize = 15 });
            if (emu == null)
            {
                p.Children.Add(Sub("O EmuSync não está ligado. Com ele, a pasta dos saves do RetroArch também vai para a sua nuvem, e você fica com uma cópia fora de casa.", new Thickness(0, 4, 0, 8)));
                var b = new WrapPanel();
                b.Children.Add(Botao("🔄  Abrir a aba EmuSync", "BtnSecundario", () => _irPara?.Invoke("nuvem:emusync")));
                b.Children.Add(Botao("↻  Conferir de novo", "BtnSecundario", Atualizar));
                p.Children.Add(b);
                return;
            }
            var pasta = R.Pasta;
            var jogo = emu.Jogos.FirstOrDefault(j => j.Locais.TryGetValue(emu.EsteAparelho, out var l) && EmuladoresService.Igual(l, pasta));
            if (jogo != null)
            {
                p.Children.Add(Sub($"✅ Ligado ao EmuSync como \"{jogo.Nome}\"" + (jogo.Automatico ? " (automático)." : " (sem automático: sincronize pela aba Jogos)."), new Thickness(0, 4, 0, 8)));
                var b = new WrapPanel();
                b.Children.Add(Botao("☁  Ver na aba Jogos", "BtnSecundario", () => _irPara?.Invoke("nuvem:jogos")));
                p.Children.Add(b);
                return;
            }
            p.Children.Add(Sub("A pasta dos saves do RetroArch ainda não vai para a nuvem do EmuSync. Ligando, ela vira um jogo novo chamado \"RetroArch\" no EmuSync, só deste PC (não mexe nos outros jogos nem nos outros aparelhos).", new Thickness(0, 4, 0, 8)));
            var bl = new WrapPanel();
            bl.Children.Add(Botao("☁  Mandar também para o EmuSync", "BtnPrimario", async () =>
            {
                if (MessageBox.Show(_dono, "Criar o jogo \"RetroArch\" no EmuSync com a pasta:\n\n" + pasta + "\n\nO EmuSync passa a enviar essa pasta para a sua nuvem (automático ligado).", AppInfo.Nome, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                Directory.CreateDirectory(pasta);
                var erro = await EmuladoresService.CriarAsync("RetroArch", pasta, true, emu.EsteAparelho);
                if (erro != null) MessageBox.Show(_dono, erro, AppInfo.Nome, MessageBoxButton.OK, MessageBoxImage.Warning);
                else R.Registrar("Pasta ligada ao EmuSync como \"RetroArch\"", false);
                Atualizar();
            }));
            p.Children.Add(bl);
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
