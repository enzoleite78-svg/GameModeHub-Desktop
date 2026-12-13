// ======================================================================================================
//  ARQUIVO: GameModeSync/Ui/PainelSync.cs
//  A TELA INTEIRA do GameModeSync: escolher a nuvem, a lista de jogos com a situação de cada um (em dia, enviar, baixar,
//  CONFLITO...), sincronizar, versões antigas, opções do jogo e o registro do que aconteceu.
//  Feita para morar em dois lugares: no app separado (GameModeSync/App) e, depois, numa aba do GameModeHub. Quem hospeda
//  só cria "new PainelSync(ambiente)" e chama Fechar() ao sair. O automático só roda se este processo for o "dono"
//  (Ambiente.TentarSerDono): com o app separado e o GameModeHub abertos juntos, só um sincroniza sozinho.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameModeSync.Ui
{
    public sealed class PainelSync : Grid
    {
        public Ambiente Ambiente { get; }
        public Motor Motor { get; private set; }

        readonly StackPanel _lista = new();
        readonly TextBlock _nuvem = Estilo.T("", 12, Estilo.Fraco);
        readonly TextBlock _auto = Estilo.T("", 12, Estilo.Fraco);
        readonly ListBox _registro = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Estilo.Fraco, FontSize = 12 };
        readonly DispatcherTimer _relogio = new();
        readonly HashSet<string> _ocupados = new();
        IDisposable _dono;
        bool _atualizando, _cicloRodando;
        DateTime _proximoCiclo = DateTime.MinValue;

        Window Dono => Window.GetWindow(this);

        public PainelSync(Ambiente ambiente)
        {
            Ambiente = ambiente;
            Background = Estilo.Fundo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(130) });

            // ---- topo ----
            var topo = new StackPanel { Margin = new Thickness(20, 16, 20, 8) };
            topo.Children.Add(Estilo.T("GameModeSync", 24, Estilo.Texto, true));
            topo.Children.Add(Estilo.T("Os seus saves iguais em todos os aparelhos, com cópia antes de trocar e pergunta quando muda dos dois lados.", 12, Estilo.Fraco));
            topo.Children.Add(_nuvem);
            topo.Children.Add(_auto);
            topo.Children.Add(Estilo.Linha(
                Estilo.Botao("+ Adicionar jogo", AdicionarJogo, true),
                Estilo.Botao("⟳ Sincronizar tudo", () => _ = SincronizarTudo()),
                Estilo.Botao("☁ Onde guardar…", EscolherNuvem),
                Estilo.Botao("⚙ Automático…", OpcoesAutomatico),
                Estilo.Botao("📂 Cópias de segurança", () => AbrirPasta(Ambiente.PastaBackups))));
            SetRow(topo, 0); Children.Add(topo);

            var rolagem = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20, 4, 20, 4), Content = _lista };
            SetRow(rolagem, 1); Children.Add(rolagem);

            var baixo = new DockPanel { Margin = new Thickness(20, 4, 20, 12) };
            var tituloReg = Estilo.T("Atividade", 12, Estilo.Fraco, true); DockPanel.SetDock(tituloReg, Dock.Top);
            baixo.Children.Add(tituloReg);
            baixo.Children.Add(new Border { BorderBrush = Estilo.Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = _registro });
            SetRow(baixo, 2); Children.Add(baixo);

            ScrollViewer.SetHorizontalScrollBarVisibility(_registro, ScrollBarVisibility.Disabled);   // linhas longas quebram em vez de rolar para o lado
            foreach (var l in Ambiente.Registro.Ultimas()) MostrarLinha(l);
            Ambiente.Registro.AoRegistrar += l => Dispatcher.BeginInvoke(() => MostrarLinha(l));

            _dono = Ambiente.TentarSerDono();
            MontarMotor();
            _relogio.Interval = TimeSpan.FromSeconds(30);
            _relogio.Tick += async (_, _) => await Tique();
            _relogio.Start();
            Loaded += async (_, _) => await Atualizar();
        }

        /// <summary>Quem hospeda chama ao fechar: para o automático e solta a trava de dono.</summary>
        public void Fechar()
        {
            _relogio.Stop();
            _dono?.Dispose(); _dono = null;
        }

        void MostrarLinha(Registro.Linha l)
        {
            _registro.Items.Insert(0, new TextBlock { Text = $"{l.Quando:dd/MM HH:mm}  {l.Texto}", Foreground = l.Problema ? Estilo.Amarelo : Estilo.Fraco, TextWrapping = TextWrapping.Wrap });
            while (_registro.Items.Count > 200) _registro.Items.RemoveAt(_registro.Items.Count - 1);
        }

        static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(15) };
        LoginGoogle _login;

        LoginGoogle Login()
        {
            if (_login != null) return _login;
            var chave = ChaveDoApp.Ler();
            return chave == null ? null : _login = new LoginGoogle(chave, new CofreWindows(Path.Combine(Ambiente.Pasta, "google.bin")), Http);
        }

        void MontarMotor()
        {
            var e = Ambiente.Estado;
            Motor = null;
            string aviso = null;
            try
            {
                if (e.Provedor == "pasta" && !string.IsNullOrWhiteSpace(e.ProvedorPasta)) Motor = new Motor(Ambiente, new ProvedorPasta(e.ProvedorPasta));
                else if (e.Provedor == "google")
                {
                    var login = Login();
                    if (login == null) aviso = "Google Drive escolhido, mas esta cópia do GameModeSync foi compilada sem a chave do Google.";
                    else if (!login.Conectado) aviso = "Google Drive: precisa entrar de novo (clique em \"Onde guardar…\").";
                    else
                    {
                        var g = new ProvedorGoogle(login, Http);
                        Motor = new Motor(Ambiente, g);
                        _ = g.LerContaAsync().ContinueWith(_ => Dispatcher.BeginInvoke(() => { if (Motor?.Provedor == g) _nuvem.Text = $"Nuvem: {g.Nome}   ·   Este aparelho: {e.NomeAparelho}"; }));
                    }
                }
            }
            catch (Exception ex) { Ambiente.Registro.Erro("Não consegui abrir a nuvem: " + ex.Message); }
            _nuvem.Text = aviso ?? (Motor == null ? "Nuvem: ainda não escolhida." : $"Nuvem: {Motor.Provedor.Nome}   ·   Este aparelho: {e.NomeAparelho}");
            _ = Motor?.AnunciarAparelhoAsync().ContinueWith(t => { if (t.Exception != null) Ambiente.Registro.Erro("Nuvem fora do ar: " + t.Exception.InnerException?.Message); });
            AtualizarTextoAuto();
        }

        /// <summary>Trocar de nuvem solta os jogos deste aparelho (eles moram na nuvem antiga). Nada é apagado. false = cancelou.</summary>
        bool PodeTrocarDeNuvem(Window dono, string nova)
        {
            var e = Ambiente.Estado;
            if (e.Jogos.Count == 0 || e.Provedor == null) return true;
            if (!Estilo.Perguntar(dono, "Trocar de nuvem", $"Este aparelho tem {e.Jogos.Count} jogo(s) ligado(s) à nuvem atual.\n\nAo trocar para {nova}, eles ficam soltos aqui (NADA é apagado: nem as pastas de saves, nem a nuvem antiga). " +
                "Depois é só adicionar de novo na nuvem nova.\n\nContinuar?")) return false;
            Ambiente.Mudar(s => s.Jogos.Clear());
            Ambiente.Registro.Info("Nuvem trocada: os jogos deste aparelho foram soltos (nada apagado)");
            return true;
        }

        async void EntrarGoogle(Window dono)
        {
            var login = Login();
            if (login == null)
            {
                Estilo.Avisar(dono, "Google Drive", "Esta cópia do GameModeSync foi compilada sem a chave do Google (o arquivo google-oauth.json do cadastro no Google Cloud).", true);
                return;
            }
            // entrar de novo depois que o login venceu mantém os jogos; trocar de nuvem (ou de conta) solta
            if ((Ambiente.Estado.Provedor != "google" || login.Conectado) && !PodeTrocarDeNuvem(dono, Ambiente.Estado.Provedor == "google" ? "outra conta do Google" : "o Google Drive")) return;
            dono?.Close();
            _nuvem.Text = "Google Drive: esperando você entrar no navegador… (a senha é digitada no site do Google, nunca aqui)";
            var erro = await login.EntrarAsync(url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));
            if (erro != null)
            {
                Ambiente.Registro.Erro("Google: " + erro);
                Estilo.Avisar(Dono, "Google Drive", erro, true);
                MontarMotor();
                return;
            }
            Ambiente.Mudar(s => s.Provedor = "google");
            Ambiente.Registro.Info("Conectado ao Google Drive (pasta \"GameModeSync\")");
            MontarMotor();
            await Atualizar();
        }

        void AtualizarTextoAuto()
        {
            var e = Ambiente.Estado;
            _auto.Text = !e.AutomaticoLigado ? "Automático: desligado neste aparelho."
                : _dono == null ? "Automático: quem está cuidando é o outro programa aberto (GameModeHub ou outra janela do GameModeSync)."
                : $"Automático: a cada {e.MinutosAutomatico} min, nos jogos com automático ligado.";
        }

        async Task Tique()
        {
            if (Motor == null) return;
            if (_dono == null) { _dono = Ambiente.TentarSerDono(); if (_dono != null) AtualizarTextoAuto(); }
            if (_dono != null && Ambiente.Estado.AutomaticoLigado && DateTime.Now >= _proximoCiclo && !_cicloRodando)
            {
                _cicloRodando = true;
                _proximoCiclo = DateTime.Now.AddMinutes(Math.Max(1, Ambiente.Estado.MinutosAutomatico));
                try { await Motor.CicloAutomaticoAsync(); } catch (Exception ex) { Ambiente.Registro.Erro("Automático: " + ex.Message); }
                finally { _cicloRodando = false; }
            }
            await Atualizar();
        }

        // =============================== LISTA ===============================
        public async Task Atualizar()
        {
            if (_atualizando) return;
            _atualizando = true;
            try
            {
                if (Motor == null) { _lista.Children.Clear(); _lista.Children.Add(CartaoBoasVindas()); return; }
                List<EstadoJogo> jogos;
                try { jogos = await Motor.VerTodosAsync(); }
                catch (LoginVencidoException ex)
                {
                    _lista.Children.Clear();
                    var p = new StackPanel();
                    p.Children.Add(Estilo.T(ex.Message, 13, Estilo.Amarelo));
                    p.Children.Add(Estilo.Linha(Estilo.Botao("Entrar no Google", () => EntrarGoogle(null), true)));
                    _lista.Children.Add(Estilo.Caixa(p));
                    return;
                }
                catch (Exception ex)
                {
                    _lista.Children.Clear();
                    _lista.Children.Add(Estilo.Caixa(Estilo.T("Não consegui ler a nuvem: " + ex.Message, 13, Estilo.Vermelho)));
                    return;
                }
                _lista.Children.Clear();
                if (jogos.Count == 0)
                    _lista.Children.Add(Estilo.Caixa(Estilo.T("Nenhum jogo ainda. Clique em \"+ Adicionar jogo\" e escolha a pasta de saves de um emulador ou jogo.", 13, Estilo.Fraco)));
                foreach (var j in jogos.OrderBy(j => j.Local == null).ThenBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase))
                    _lista.Children.Add(CartaoJogo(j));
            }
            finally { _atualizando = false; }
        }

        UIElement CartaoBoasVindas()
        {
            var p = new StackPanel();
            p.Children.Add(Estilo.T("Primeiro passo: onde guardar os saves", 16, Estilo.Texto, true));
            p.Children.Add(Estilo.T("\n• Google Drive: os saves ficam na pasta \"GameModeSync\" do seu Drive. O app só enxerga o que ele mesmo criou.\n" +
                "• Ou uma PASTA: do Google Drive para computador, OneDrive, Dropbox, Syncthing, ou só de teste.", 13, Estilo.Fraco));
            var entrar = Estilo.Botao("Entrar no Google Drive", () => EntrarGoogle(null), true);
            entrar.IsEnabled = ChaveDoApp.Ler() != null;
            p.Children.Add(Estilo.Linha(entrar, Estilo.Botao("📂 Usar uma pasta", EscolherNuvem)));
            return Estilo.Caixa(p);
        }

        static (string texto, Brush cor) Selo(Situacao s) => s switch
        {
            Situacao.EmDia => ("✔ Em dia", Estilo.Verde),
            Situacao.Enviar => ("⬆ Vai enviar", Estilo.Azul),
            Situacao.Baixar => ("⬇ Vai baixar", Estilo.Azul),
            Situacao.Conflito => ("⚠ Conflito: escolha", Estilo.Amarelo),
            Situacao.PastaVazia => ("⛔ Pasta vazia/em branco", Estilo.Vermelho),
            Situacao.SemSave => ("· Sem save ainda", Estilo.Fraco),
            Situacao.SemPasta => ("⛔ Pasta não existe", Estilo.Vermelho),
            Situacao.NaoLigado => ("○ Não está neste aparelho", Estilo.Fraco),
            _ => ("⛔ Problema", Estilo.Vermelho),
        };

        UIElement CartaoJogo(EstadoJogo j)
        {
            var p = new StackPanel();
            var cab = new DockPanel();
            var (st, cor) = _ocupados.Contains(j.Id) ? ("⏳ Trabalhando…", Estilo.Azul) : Selo(j.Situacao);
            var selo = Estilo.T(st, 13, cor, true); DockPanel.SetDock(selo, Dock.Right);
            cab.Children.Add(selo);
            cab.Children.Add(Estilo.T(j.Nome, 16, Estilo.Texto, true));
            p.Children.Add(cab);
            p.Children.Add(Estilo.T(j.Detalhe, 12, j.Situacao is Situacao.Conflito or Situacao.PastaVazia or Situacao.Erro or Situacao.SemPasta ? cor : Estilo.Fraco));

            var a = j.Nuvem?.Atual;
            if (a != null)
                p.Children.Add(Estilo.T($"Nuvem: versão {a.Numero}, de {a.NomeAparelho}, {a.QuandoUtc.ToLocalTime():dd/MM/yyyy HH:mm}, {a.Arquivos.Count} arquivo(s), {Pastas.Tamanho(a.Arquivos.Sum(x => x.Tamanho))}"
                    + (a.EmBranco ? " (em branco)" : "") + (j.Nuvem.Automatico ? "" : "   ·   automático DESLIGADO"), 12, Estilo.Fraco));
            if (j.Local != null)
            {
                var r = j.Retrato;
                var aqui = r == null || r.Erro != null ? "" : r.Vazia ? " (vazia)" : $" ({r.Arquivos.Count} arquivo(s), {Pastas.Tamanho(r.Bytes)}" + (r.MaisNovoUtc is { } d ? $", mudou em {d.ToLocalTime():dd/MM/yyyy HH:mm}" : "") + (r.EmBranco ? ", em branco" : "") + ")";
                p.Children.Add(Estilo.T("Neste aparelho: " + j.Local.Pasta + aqui, 12, Estilo.Fraco));
                if (j.Local.Processos?.Count > 0) p.Children.Add(Estilo.T("Não troca o save com aberto: " + string.Join(", ", j.Local.Processos), 12, Estilo.Fraco));
            }

            bool livre = !_ocupados.Contains(j.Id);
            var botoes = new List<UIElement>();
            if (j.Local == null && j.Nuvem != null)
                botoes.Add(Estilo.Botao("Ligar a uma pasta deste aparelho…", () => Ligar(j), true));
            else if (j.Situacao == Situacao.Conflito)
            {
                botoes.Add(Estilo.Botao("Ficar com o deste aparelho", () => _ = Escolher(j, Escolha.FicarComEste), false, Estilo.Cor("#3A5A9A")));
                botoes.Add(Estilo.Botao("Ficar com o da nuvem", () => _ = Escolher(j, Escolha.FicarComNuvem), false, Estilo.Cor("#3A5A9A")));
                botoes.Add(Estilo.Botao("Guardar os dois", () => _ = Escolher(j, Escolha.GuardarOsDois), true));
            }
            else if (j.Situacao == Situacao.PastaVazia)
                botoes.Add(Estilo.Botao("Ficar com o da nuvem", () => _ = Escolher(j, Escolha.FicarComNuvem), true));
            else if (j.Local != null && j.Situacao != Situacao.Erro)
                botoes.Add(Estilo.Botao("Sincronizar agora", () => _ = Sincronizar(j.Id, j.Nome, Escolha.Auto), j.Situacao is Situacao.Enviar or Situacao.Baixar));
            if (j.Local != null) botoes.Add(Estilo.Botao("📂 Abrir pasta", () => AbrirPasta(j.Local.Pasta)));
            if (j.Nuvem?.Atual != null && j.Local != null) botoes.Add(Estilo.Botao("🕘 Versões…", () => Versoes(j)));
            botoes.Add(Estilo.Botao("Opções…", () => Opcoes(j)));
            foreach (var b in botoes) if (b is Button bt) bt.IsEnabled = livre;
            p.Children.Add(Estilo.Linha(botoes.ToArray()));
            return Estilo.Caixa(p);
        }

        // =============================== AÇÕES ===============================
        async Task Sincronizar(string id, string nome, Escolha e)
        {
            if (Motor == null || !_ocupados.Add(id)) return;
            await Atualizar();
            try
            {
                var r = await Motor.SincronizarAsync(id, e);
                if (!r.Ok && e != Escolha.Auto) Estilo.Avisar(Dono, nome, r.Mensagem, true);
                else if (!r.Ok) Estilo.Avisar(Dono, nome, r.Mensagem, true);
            }
            finally { _ocupados.Remove(id); await Atualizar(); }
        }

        async Task Escolher(EstadoJogo j, Escolha e)
        {
            var a = j.Nuvem?.Atual;
            var r = j.Retrato;
            string desteLado = r == null ? "" : $"\n\nNeste aparelho: {r.Arquivos.Count} arquivo(s), {Pastas.Tamanho(r.Bytes)}" + (r.MaisNovoUtc is { } d ? $", mudou em {d.ToLocalTime():dd/MM/yyyy HH:mm}" : "");
            string daNuvem = a == null ? "" : $"\nNa nuvem: versão {a.Numero}, de {a.NomeAparelho}, {a.QuandoUtc.ToLocalTime():dd/MM/yyyy HH:mm}";
            string texto = e switch
            {
                Escolha.FicarComEste => "O save DESTE aparelho vai para a nuvem e para os outros aparelhos.\nO da nuvem não se perde: continua em \"Versões\".",
                Escolha.FicarComNuvem => "O save da NUVEM vem para este aparelho.\nAntes, o deste aparelho é copiado para as cópias de segurança.",
                _ => "O save da NUVEM vem para este aparelho, e o deste aparelho fica guardado numa cópia separada que nunca é apagada sozinha (pasta \"Cópias de segurança\").",
            };
            if (!Estilo.Perguntar(Dono, j.Nome, texto + desteLado + daNuvem + "\n\nContinuar?")) return;
            await Sincronizar(j.Id, j.Nome, e);
        }

        async Task SincronizarTudo()
        {
            if (Motor == null) { EscolherNuvem(); return; }
            var jogos = await Motor.VerTodosAsync();
            int feitos = 0, parados = 0;
            foreach (var j in jogos.Where(x => x.Local != null))
            {
                if (j.Situacao is Situacao.Enviar or Situacao.Baixar)
                {
                    _ocupados.Add(j.Id); await Atualizar();
                    try { var r = await Motor.SincronizarAsync(j.Id); if (r.Ok) feitos++; else parados++; }
                    finally { _ocupados.Remove(j.Id); }
                }
                else if (j.Situacao is Situacao.Conflito or Situacao.PastaVazia or Situacao.SemPasta or Situacao.Erro) parados++;
            }
            await Atualizar();
            Estilo.Avisar(Dono, "Sincronizar tudo", (feitos == 0 ? "Nada precisava mudar." : $"{feitos} jogo(s) sincronizado(s).")
                + (parados > 0 ? $"\n{parados} jogo(s) esperando você (veja os avisos amarelos e vermelhos)." : ""), parados > 0);
        }

        static string EscolherPasta(Window dono, string titulo, string inicial = null)
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = titulo };
            if (!string.IsNullOrEmpty(inicial) && Directory.Exists(inicial)) d.InitialDirectory = inicial;
            return d.ShowDialog(dono) == true ? d.FolderName : null;
        }

        void EscolherNuvem()
        {
            var est = Ambiente.Estado;
            var atual = est.ProvedorPasta;
            var login = Login();
            var p = new StackPanel();
            p.Children.Add(Estilo.T("Onde guardar os saves", 18, Estilo.Texto, true));
            p.Children.Add(Estilo.T("\nAgora: " + (Motor?.Provedor.Nome ?? (est.Provedor == "google" ? "Google Drive (precisa entrar)" : "nada escolhido")), 13, Estilo.Texto));
            Window w = null;

            p.Children.Add(Estilo.T("\nGOOGLE DRIVE", 13, Estilo.Texto, true));
            p.Children.Add(Estilo.T("Os saves ficam na pasta \"GameModeSync\" do seu Drive (dá para ver pelo navegador). O app só enxerga o que ele mesmo criou. " +
                "A senha é digitada no site do Google, nunca no app." + (login == null ? "\n⚠ Esta cópia foi compilada sem a chave do Google." : ""), 13, Estilo.Fraco));
            var entrar = Estilo.Botao(est.Provedor == "google" && login?.Conectado == true ? "Entrar com outra conta" : "Entrar no Google Drive", () => EntrarGoogle(w), true);
            entrar.IsEnabled = login != null;
            var sair = login?.Conectado == true ? Estilo.Botao("Sair do Google", () =>
            {
                if (!Estilo.Perguntar(w, "Sair do Google", "Desconectar este aparelho do Google Drive?\n\nNada é apagado (nem no Drive, nem os saves). A sincronização para até entrar de novo.")) return;
                login.Sair(); Ambiente.Registro.Info("Desconectado do Google Drive"); MontarMotor(); w.Close(); _ = Atualizar();
            }) : null;
            p.Children.Add(Estilo.Linha(entrar, sair));

            p.Children.Add(Estilo.T("\nUMA PASTA", 13, Estilo.Texto, true));
            p.Children.Add(Estilo.T("Dentro dela o GameModeSync cria a pasta \"GameModeSync\". Pode ser uma pasta do Google Drive para computador, OneDrive, Dropbox ou Syncthing " +
                "(escolha a MESMA nos outros aparelhos), ou só de teste. Trocar não apaga nada." + (!string.IsNullOrEmpty(atual) ? "\nÚltima pasta usada: " + atual : ""), 13, Estilo.Fraco));
            p.Children.Add(Estilo.Linha(
                Estilo.Botao("📂 Escolher pasta…", () =>
                {
                    var pasta = EscolherPasta(w, "Pasta que faz o papel da nuvem", atual);
                    if (pasta == null) return;
                    var proib = Pastas.Proibida(pasta);
                    if (proib != null && !Directory.Exists(Path.Combine(pasta, "GameModeSync"))) { Estilo.Avisar(w, "Pasta", proib, true); return; }
                    if (Ambiente.Estado.Jogos.Any(j => Path.GetFullPath(pasta).StartsWith(Path.TrimEndingDirectorySeparator(j.Pasta) + "\\", StringComparison.OrdinalIgnoreCase) || Path.GetFullPath(pasta).Equals(j.Pasta, StringComparison.OrdinalIgnoreCase)))
                    { Estilo.Avisar(w, "Pasta", "Essa pasta é (ou está dentro de) uma pasta de saves de um jogo. Escolha outra.", true); return; }
                    bool mesma = est.Provedor == "pasta" && string.Equals(Path.GetFullPath(pasta), Path.GetFullPath(atual ?? pasta), StringComparison.OrdinalIgnoreCase) && atual != null;
                    if (!mesma && !PodeTrocarDeNuvem(w, "a pasta " + pasta)) return;
                    Ambiente.Mudar(s => { s.Provedor = "pasta"; s.ProvedorPasta = pasta; });
                    Ambiente.Registro.Info("Nuvem: " + pasta);
                    MontarMotor();
                    w.Close();
                    _ = Atualizar();
                }),
                Estilo.Botao("Cancelar", () => w.Close())));
            w = Estilo.Janela(Dono, "Onde guardar", p, 600);
            w.ShowDialog();
        }

        void OpcoesAutomatico()
        {
            var e = Ambiente.Estado;
            var p = new StackPanel();
            p.Children.Add(Estilo.T("Automático", 18, Estilo.Texto, true));
            p.Children.Add(Estilo.T("\nDe tempos em tempos o GameModeSync confere os jogos com \"automático\" ligado e envia ou baixa sozinho. " +
                "Conflitos e pastas vazias NUNCA são resolvidos sozinhos: ficam esperando você.", 13, Estilo.Fraco));
            var liga = new CheckBox { Content = "Ligado neste aparelho", IsChecked = e.AutomaticoLigado, Foreground = Estilo.Texto, Margin = new Thickness(0, 12, 0, 8) };
            p.Children.Add(liga);
            p.Children.Add(Estilo.T("A cada quantos minutos (1 a 120):", 13));
            var min = Estilo.Campo(e.MinutosAutomatico.ToString());
            p.Children.Add(min);
            Window w = null;
            p.Children.Add(Estilo.Linha(Estilo.Botao("Salvar", () =>
            {
                if (!int.TryParse(min.Text.Trim(), out var m) || m < 1 || m > 120) { Estilo.Avisar(w, "Automático", "Use um número de 1 a 120.", true); return; }
                Ambiente.Mudar(s => { s.AutomaticoLigado = liga.IsChecked == true; s.MinutosAutomatico = m; });
                _proximoCiclo = DateTime.MinValue;
                AtualizarTextoAuto();
                w.Close();
            }, true), Estilo.Botao("Cancelar", () => w.Close())));
            w = Estilo.Janela(Dono, "Automático", p, 480);
            w.ShowDialog();
        }

        void AdicionarJogo()
        {
            if (Motor == null) { EscolherNuvem(); if (Motor == null) return; }
            var p = new StackPanel();
            p.Children.Add(Estilo.T("Adicionar jogo", 18, Estilo.Texto, true));
            p.Children.Add(Estilo.T("\nUm \"jogo\" é uma pasta de saves: pode ser de um jogo só ou de um emulador inteiro (ex.: a pasta saves do RetroArch).\n" +
                "Se o jogo já está na nuvem (veio de outro aparelho), não crie de novo: use \"Ligar a uma pasta deste aparelho\" no cartão dele.", 13, Estilo.Fraco));
            p.Children.Add(Estilo.T("\nNome:", 13));
            var nome = Estilo.Campo();
            p.Children.Add(nome);
            p.Children.Add(Estilo.T("Pasta de saves:", 13));
            var pasta = Estilo.Campo(); pasta.IsReadOnly = true;
            p.Children.Add(pasta);
            var info = Estilo.T("", 12, Estilo.Fraco);
            Window w = null;
            p.Children.Add(Estilo.Linha(Estilo.Botao("📂 Escolher pasta…", () =>
            {
                var esc = EscolherPasta(w, "Pasta de saves do jogo ou do emulador");
                if (esc == null) return;
                pasta.Text = esc;
                if (string.IsNullOrWhiteSpace(nome.Text)) nome.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(esc));
                var r = Pastas.Olhar(esc);
                info.Text = r.Erro ?? (r.Vazia ? "A pasta está vazia." : $"{r.Arquivos.Count} arquivo(s), {Pastas.Tamanho(r.Bytes)}" + (r.EmBranco ? " — ⚠ todos em branco (sem dado nenhum)" : ""));
            })));
            p.Children.Add(info);
            p.Children.Add(Estilo.T("\nPrograma do emulador (opcional). Com ele aberto o GameModeSync não troca o save. Ex.: Cemu, pcsx2-qt, azahar, retroarch. Vários: separe por vírgula.", 12, Estilo.Fraco));
            var procs = Estilo.Campo();
            p.Children.Add(procs);
            Button adicionar = null;
            adicionar = Estilo.Botao("Adicionar e enviar", async () =>
            {
                if (!adicionar.IsEnabled) return;
                adicionar.IsEnabled = false;   // dois cliques seguidos não criam o jogo duas vezes
                var (id, erro) = await Motor.CriarJogoAsync(nome.Text, pasta.Text, procs.Text.Split(','));
                if (erro != null) { adicionar.IsEnabled = true; Estilo.Avisar(w, "Adicionar jogo", erro, true); return; }
                w.Close();
                await Sincronizar(id, nome.Text.Trim(), Escolha.Auto);
            }, true);
            p.Children.Add(Estilo.Linha(adicionar, Estilo.Botao("Cancelar", () => w.Close())));
            w = Estilo.Janela(Dono, "Adicionar jogo", p);
            w.ShowDialog();
        }

        void Ligar(EstadoJogo j)
        {
            var pasta = EscolherPasta(Dono, $"Pasta de saves de \"{j.Nome}\" neste aparelho");
            if (pasta == null) return;
            var r = Pastas.Olhar(pasta);
            var oque = r.Erro ?? (r.TemSave ? $"A pasta tem {r.Arquivos.Count} arquivo(s) com save. Se for diferente do da nuvem, eu vou perguntar qual fica (nada é apagado)."
                                             : "A pasta não tem save: o da nuvem vai ser baixado para ela.");
            if (!Estilo.Perguntar(Dono, j.Nome, $"Ligar \"{j.Nome}\" à pasta\n{pasta}\n\n{oque}\n\nContinuar?")) return;
            _ = Task.Run(async () =>
            {
                var erro = await Motor.LigarAsync(j.Id, pasta);
                await Dispatcher.InvokeAsync(async () =>
                {
                    if (erro != null) { Estilo.Avisar(Dono, j.Nome, erro, true); return; }
                    var est = (await Motor.VerTodosAsync()).FirstOrDefault(x => x.Id == j.Id);
                    if (est?.Situacao is Situacao.Baixar or Situacao.Enviar) await Sincronizar(j.Id, j.Nome, Escolha.Auto);
                    else await Atualizar();
                });
            });
        }

        void Versoes(EstadoJogo j)
        {
            var n = j.Nuvem;
            var p = new StackPanel();
            p.Children.Add(Estilo.T("Versões de " + n.Nome, 18, Estilo.Texto, true));
            p.Children.Add(Estilo.T($"\nA nuvem guarda as últimas {Motor.VersoesGuardadas}. Voltar para uma versão antiga faz uma cópia do save deste aparelho antes e envia a versão escolhida para todos os aparelhos como versão nova.", 13, Estilo.Fraco));
            Window w = null;
            foreach (var v in new[] { n.Atual }.Concat(n.Anteriores))
            {
                var linha = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                if (v != n.Atual)
                {
                    var b = Estilo.Botao("Voltar para esta", async () =>
                    {
                        if (!Estilo.Perguntar(w, n.Nome, $"Voltar para a versão {v.Numero} ({v.QuandoUtc.ToLocalTime():dd/MM/yyyy HH:mm}, de {v.NomeAparelho})?\n\nO save atual deste aparelho vai para as cópias de segurança e a versão {v.Numero} vira a mais nova em todos os aparelhos.")) return;
                        w.Close();
                        if (!_ocupados.Add(j.Id)) return;
                        await Atualizar();
                        try { var r = await Motor.RestaurarAsync(j.Id, v.Numero); Estilo.Avisar(Dono, n.Nome, r.Mensagem, !r.Ok); }
                        finally { _ocupados.Remove(j.Id); await Atualizar(); }
                    });
                    DockPanel.SetDock(b, Dock.Right); linha.Children.Add(b);
                }
                linha.Children.Add(Estilo.T($"{(v == n.Atual ? "★ " : "")}Versão {v.Numero} · {v.QuandoUtc.ToLocalTime():dd/MM/yyyy HH:mm} · {v.NomeAparelho} · {v.Arquivos.Count} arquivo(s), {Pastas.Tamanho(v.Arquivos.Sum(x => x.Tamanho))}{(v.EmBranco ? " · em branco" : "")}", 13));
                p.Children.Add(linha);
            }
            p.Children.Add(Estilo.Linha(Estilo.Botao("Fechar", () => w.Close())));
            w = Estilo.Janela(Dono, "Versões", p, 680);
            w.ShowDialog();
        }

        void Opcoes(EstadoJogo j)
        {
            var p = new StackPanel();
            p.Children.Add(Estilo.T("Opções de " + j.Nome, 18, Estilo.Texto, true));
            p.Children.Add(Estilo.T("\nNome (vale para todos os aparelhos):", 13));
            var nome = Estilo.Campo(j.Nome); p.Children.Add(nome);
            var auto = new CheckBox { Content = "Automático (vale para todos os aparelhos)", IsChecked = j.Nuvem?.Automatico ?? true, Foreground = Estilo.Texto, Margin = new Thickness(0, 0, 0, 10) };
            p.Children.Add(auto);
            TextBox procs = null;
            if (j.Local != null)
            {
                p.Children.Add(Estilo.T("Programa do emulador neste aparelho (com ele aberto não troca o save; separe por vírgula):", 13));
                procs = Estilo.Campo(string.Join(", ", j.Local.Processos ?? new())); p.Children.Add(procs);
            }
            Window w = null;
            var botoes = new List<UIElement>
            {
                Estilo.Botao("Salvar", async () =>
                {
                    if (j.Nuvem != null)
                    {
                        var erro = await Motor.AlterarAsync(j.Id, nome.Text, auto.IsChecked == true);
                        if (erro != null) { Estilo.Avisar(w, j.Nome, erro, true); return; }
                    }
                    if (procs != null) Motor.TrocarProcessos(j.Id, procs.Text.Split(','));
                    w.Close(); await Atualizar();
                }, true),
            };
            if (j.Local != null)
                botoes.Add(Estilo.Botao("Soltar deste aparelho", async () =>
                {
                    if (!Estilo.Perguntar(w, j.Nome, "Soltar este jogo DESTE aparelho?\n\nNada é apagado: a pasta continua igual e a nuvem também. Só para de sincronizar aqui.")) return;
                    await Motor.DesligarAsync(j.Id); w.Close(); await Atualizar();
                }));
            botoes.Add(Estilo.Botao("Cancelar", () => w.Close()));
            p.Children.Add(Estilo.Linha(botoes.ToArray()));
            if (j.Nuvem != null)
            {
                p.Children.Add(Estilo.T("\nExcluir da nuvem: o jogo sai da nuvem para TODOS os aparelhos e vai para a lixeira " +
                    "(no Google Drive dá para recuperar por 30 dias). Os saves nas pastas dos aparelhos NÃO são apagados.", 12, Estilo.Fraco));
                p.Children.Add(Estilo.Linha(Estilo.Botao("🗑 Excluir da nuvem…", async () =>
                {
                    if (!Estilo.Perguntar(w, "Excluir da nuvem", $"Excluir \"{j.Nome}\" da nuvem?\n\n" +
                        $"• Ele some da nuvem e de todos os aparelhos ({j.Nuvem.Anteriores.Count + (j.Nuvem.Atual != null ? 1 : 0)} versão(ões) vão juntas para a lixeira).\n" +
                        "• Os saves nas pastas dos aparelhos continuam onde estão.\n• No Google Drive dá para recuperar pela lixeira por 30 dias.\n\nContinuar?")) return;
                    var erro = await Motor.ExcluirDaNuvemAsync(j.Id);
                    if (erro != null) { Estilo.Avisar(w, j.Nome, erro, true); return; }
                    w.Close(); await Atualizar();
                }, false, Estilo.Cor("#8A2E3A"))));
            }
            w = Estilo.Janela(Dono, "Opções", p);
            w.ShowDialog();
        }

        static void AbrirPasta(string pasta)
        {
            try { Directory.CreateDirectory(pasta); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + pasta + "\"") { UseShellExecute = true }); } catch { }
        }
    }
}
