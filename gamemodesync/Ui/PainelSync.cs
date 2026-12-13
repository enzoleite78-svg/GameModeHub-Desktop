// ======================================================================================================
//  ARQUIVO: GameModeSync/Ui/PainelSync.cs
//  A TELA INTEIRA do GameModeSync, em abas: JOGOS (cada jogo com o selo de situação: ✔ sincronizado, ⟳ sincronizando,
//  ⬆⬇ vai enviar/baixar, ✋ manual, ⚠ conflito, ✖ não sincronizou, ○ não está neste aparelho), APARELHOS, ATIVIDADE e
//  CONFIGURAÇÕES (idioma PT-BR/EN/ES e tema claro/escuro). Textos sempre por L.T/L.F (Core/Idioma.cs).
//  Feita para morar em dois lugares: no app separado (GameModeSync/App) e, depois, numa aba do GameModeHub. Quem hospeda
//  só cria "new PainelSync(ambiente)" e chama Fechar() ao sair. O automático só roda se este processo for o "dono"
//  (Ambiente.TentarSerDono): com o app separado e o GameModeHub abertos juntos, só um sincroniza sozinho.
//  Trocar idioma ou tema monta a tela de novo (Montar), sem mexer no motor.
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

        enum Aba { Jogos, Aparelhos, Atividade, Configuracoes }
        Aba _aba = Aba.Jogos;

        // peças recriadas em Montar()
        StackPanel _lista = new();
        TextBlock _nuvem, _auto;
        ListBox _registro;
        Border _conteudo;
        StackPanel _abas;

        readonly DispatcherTimer _relogio = new(), _segundos = new();
        readonly HashSet<string> _ocupados = new();
        string _textoNuvem = "";
        IDisposable _dono;
        bool _atualizando, _cicloRodando;
        DateTime _proximoCiclo = DateTime.MinValue;

        Window Dono => Window.GetWindow(this);

        // ícones (fonte de ícones do Windows)
        const string ICerto = "", IGira = "", ISobe = "", IDesce = "", IAviso = "", IErro = "",
                     IMao = "", IPasta = "", IInfo = "";

        public PainelSync(Ambiente ambiente)
        {
            Ambiente = ambiente;
            L.Usar(Ambiente.Estado.Idioma);
            Estilo.Aplicar(Ambiente.Estado.Tema);
            Ambiente.Registro.AoRegistrar += l => Dispatcher.BeginInvoke(() => MostrarLinha(l));

            _dono = Ambiente.TentarSerDono();
            Montar();
            MontarMotor();
            _relogio.Interval = TimeSpan.FromSeconds(30);
            _relogio.Tick += async (_, _) => await Tique();
            _relogio.Start();
            _segundos.Interval = TimeSpan.FromSeconds(1);
            _segundos.Tick += (_, _) => AtualizarTextoAuto();
            _segundos.Start();
            Loaded += async (_, _) => { Estilo.BarraDeTitulo(Dono); await Atualizar(); };
        }

        /// <summary>Quem hospeda chama ao fechar: para o automático e solta a trava de dono.</summary>
        public void Fechar()
        {
            _relogio.Stop(); _segundos.Stop();
            _dono?.Dispose(); _dono = null;
        }

        // =============================== ESQUELETO ===============================
        /// <summary>Monta (ou remonta, depois de trocar idioma/tema) o topo, as abas e a aba aberta.</summary>
        void Montar()
        {
            Children.Clear(); RowDefinitions.Clear();
            Background = Estilo.Fundo;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topo = new StackPanel { Margin = new Thickness(20, 14, 20, 6) };
            topo.Children.Add(Estilo.Txt("GameModeSync", 22, Estilo.Texto, true));
            topo.Children.Add(Estilo.Txt(L.T("Os seus saves iguais em todos os aparelhos, com cópia antes de trocar e pergunta quando muda dos dois lados."), 12, Estilo.Fraco));
            SetRow(topo, 0); Children.Add(topo);

            _abas = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 4, 20, 0) };
            var barra = new Border { BorderBrush = Estilo.Borda, BorderThickness = new Thickness(0, 0, 0, 1), Child = _abas };
            SetRow(barra, 1); Children.Add(barra);

            _conteudo = new Border();
            SetRow(_conteudo, 2); Children.Add(_conteudo);

            _nuvem = Estilo.Txt(_textoNuvem, 12, Estilo.Fraco);
            _auto = Estilo.Txt("", 12, Estilo.Fraco);
            _registro = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Estilo.Fraco, FontSize = 12 };
            ScrollViewer.SetHorizontalScrollBarVisibility(_registro, ScrollBarVisibility.Disabled);   // linhas longas quebram em vez de rolar para o lado
            foreach (var l in Ambiente.Registro.Ultimas()) MostrarLinha(l);
            _lista = new StackPanel();
            AbrirAba(_aba);
            AtualizarTextoAuto();
        }

        void AbrirAba(Aba a)
        {
            _aba = a;
            _abas.Children.Clear();
            foreach (var (aba, nome) in new[] { (Aba.Jogos, L.T("Jogos")), (Aba.Aparelhos, L.T("Aparelhos")), (Aba.Atividade, L.T("Atividade")), (Aba.Configuracoes, L.T("Configurações")) })
                _abas.Children.Add(Estilo.Aba(nome, aba == a, () => AbrirAba(aba)));
            DesgrudarAntigos();
            _conteudo.Child = a switch
            {
                Aba.Jogos => PaginaJogos(),
                Aba.Aparelhos => PaginaAparelhos(),
                Aba.Atividade => PaginaAtividade(),
                _ => PaginaConfiguracoes(),
            };
            if (a == Aba.Jogos) _ = Atualizar();
        }

        /// <summary>Peças fixas (lista, textos, registro) só podem ter um "pai": solta antes de pôr em outra página.</summary>
        void DesgrudarAntigos()
        {
            foreach (FrameworkElement e in new FrameworkElement[] { _lista, _nuvem, _auto, _registro })
                switch (e.Parent)
                {
                    case Panel p: p.Children.Remove(e); break;
                    case Border b: b.Child = null; break;
                    case ScrollViewer s: s.Content = null; break;
                }
        }

        UIElement PaginaJogos()
        {
            var g = new DockPanel();
            var cab = new StackPanel { Margin = new Thickness(20, 12, 20, 4) };
            cab.Children.Add(_nuvem);
            cab.Children.Add(_auto);
            cab.Children.Add(Estilo.Linha(
                Estilo.Botao("+ " + L.T("Adicionar jogo"), AdicionarJogo, true),
                Estilo.Botao("⟳ " + L.T("Sincronizar tudo"), () => _ = SincronizarTudo())));
            DockPanel.SetDock(cab, Dock.Top); g.Children.Add(cab);
            g.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20, 4, 20, 8), Content = _lista });
            return g;
        }

        UIElement PaginaAtividade()
        {
            var d = new DockPanel { Margin = new Thickness(20, 12, 20, 12) };
            var t = Estilo.Txt(L.T("O que o GameModeSync fez neste aparelho (as mais novas em cima). Em amarelo: problemas e avisos."), 12, Estilo.Fraco);
            t.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(t, Dock.Top); d.Children.Add(t);
            d.Children.Add(new Border { BorderBrush = Estilo.Borda, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Background = Estilo.Cartao, Padding = new Thickness(4), Child = _registro });
            return d;
        }

        UIElement PaginaAparelhos()
        {
            var lista = new StackPanel();
            lista.Children.Add(Estilo.Txt(L.T("Os aparelhos que já usaram esta nuvem. Cada um aparece aqui depois de abrir o GameModeSync uma vez."), 12, Estilo.Fraco));
            lista.Children.Add(new Border { Height = 10 });
            var carregando = Estilo.Txt(L.T("Lendo a nuvem…"), 13, Estilo.Fraco);
            lista.Children.Add(carregando);
            _ = CarregarAparelhos(lista, carregando);
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20, 12, 20, 12), Content = lista };
        }

        async Task CarregarAparelhos(StackPanel lista, UIElement carregando)
        {
            List<AparelhoInfo> aps;
            try { aps = Motor == null ? null : await Motor.AparelhosAsync(); }
            catch (Exception ex) { lista.Children.Remove(carregando); lista.Children.Add(Estilo.Caixa(Estilo.Txt(L.F("Não consegui ler a nuvem: {0}", ex.Message), 13, Estilo.Vermelho))); return; }
            lista.Children.Remove(carregando);
            if (aps == null) { lista.Children.Add(Estilo.Caixa(Estilo.Txt(L.T("Escolha primeiro onde guardar os saves (aba Configurações)."), 13, Estilo.Fraco))); return; }
            foreach (var a in aps.OrderByDescending(x => x.Id == Ambiente.Estado.Aparelho).ThenByDescending(x => x.VistoUtc))
            {
                var linha = new DockPanel();
                var letra = new Border
                {
                    Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Estilo.Neutro, Margin = new Thickness(0, 0, 12, 0),
                    Child = Estilo.Txt((a.Sistema ?? "?")[..1], 16, Estilo.Texto, true),
                };
                ((TextBlock)letra.Child).HorizontalAlignment = HorizontalAlignment.Center; ((TextBlock)letra.Child).VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(letra, Dock.Left); linha.Children.Add(letra);
                var info = new StackPanel();
                var este = a.Id == Ambiente.Estado.Aparelho;
                info.Children.Add(Estilo.Txt((a.Nome ?? a.Id) + (este ? "  " + L.T("(este aparelho)") : ""), 15, Estilo.Texto, true));
                info.Children.Add(Estilo.Txt($"{a.Sistema} · {a.Programa} · " + L.F("visto pela última vez {0}", L.Ha(a.VistoUtc)) + $" ({L.Data(a.VistoUtc.ToLocalTime())})", 12, Estilo.Fraco));
                linha.Children.Add(info);
                lista.Children.Add(Estilo.Caixa(linha));
            }
        }

        UIElement PaginaConfiguracoes()
        {
            var p = new StackPanel();
            var e = Ambiente.Estado;

            // ---- idioma ----
            var idi = new StackPanel();
            idi.Children.Add(Estilo.Txt(L.T("Idioma"), 15, Estilo.Texto, true));
            var opIdi = new List<UIElement> { Estilo.Opcao(L.T("Igual ao Windows"), e.Idioma is null or "auto", () => TrocarIdioma("auto")) };
            foreach (var (cod, nome) in L.Disponiveis) opIdi.Add(Estilo.Opcao(nome, e.Idioma == cod, () => TrocarIdioma(cod)));
            idi.Children.Add(Estilo.Linha(opIdi.ToArray()));
            p.Children.Add(Estilo.Caixa(idi));

            // ---- tema ----
            var tema = new StackPanel();
            tema.Children.Add(Estilo.Txt(L.T("Tema"), 15, Estilo.Texto, true));
            tema.Children.Add(Estilo.Linha(
                Estilo.Opcao(L.T("Igual ao Windows"), e.Tema is null or "auto", () => TrocarTema("auto")),
                Estilo.Opcao(L.T("Claro"), e.Tema == "claro", () => TrocarTema("claro")),
                Estilo.Opcao(L.T("Escuro"), e.Tema == "escuro", () => TrocarTema("escuro"))));
            p.Children.Add(Estilo.Caixa(tema));

            // ---- nuvem ----
            var nuv = new StackPanel();
            nuv.Children.Add(Estilo.Txt(L.T("Onde guardar os saves"), 15, Estilo.Texto, true));
            nuv.Children.Add(Estilo.Txt(Motor?.Provedor.Nome ?? (e.Provedor == "google" ? L.T("Google Drive (precisa entrar)") : L.T("nada escolhido")), 13, Estilo.Fraco));
            nuv.Children.Add(Estilo.Linha(Estilo.Botao("☁ " + L.T("Onde guardar…"), EscolherNuvem)));
            p.Children.Add(Estilo.Caixa(nuv));

            // ---- automático e cópias ----
            var aut = new StackPanel();
            aut.Children.Add(Estilo.Txt(L.T("Automático e cópias de segurança"), 15, Estilo.Texto, true));
            aut.Children.Add(Estilo.Txt(!e.AutomaticoLigado ? L.T("Automático: desligado neste aparelho.") : L.F("Automático: a cada {0} min, nos jogos com automático ligado.", e.MinutosAutomatico), 13, Estilo.Fraco));
            aut.Children.Add(Estilo.Txt(L.F("A nuvem guarda as últimas {0} versões de cada jogo, e este aparelho guarda {1} cópias antes de trocar um save.", Motor.VersoesGuardadas, Motor.BackupsPorJogo), 13, Estilo.Fraco));
            aut.Children.Add(Estilo.Linha(
                Estilo.Botao("⚙ " + L.T("Automático…"), OpcoesAutomatico),
                Estilo.Botao("📂 " + L.T("Cópias de segurança"), () => AbrirPasta(Ambiente.PastaBackups))));
            p.Children.Add(Estilo.Caixa(aut));

            // ---- sobre ----
            var sobre = new StackPanel();
            sobre.Children.Add(Estilo.Txt(L.T("Sobre"), 15, Estilo.Texto, true));
            sobre.Children.Add(Estilo.Txt(Ambiente.Programa + " · " + L.T("parte do projeto GameModeHub. Código escrito do zero."), 13, Estilo.Fraco));
            sobre.Children.Add(Estilo.Txt(L.F("Este aparelho: {0}", e.NomeAparelho) + " · " + L.F("dados em {0}", Ambiente.Pasta), 12, Estilo.Fraco));
            sobre.Children.Add(Estilo.Linha(Estilo.Botao(L.T("Política de privacidade"), () => AbrirSite("https://github.com/enzoleite78-svg/GameModeHub-Desktop/blob/main/PRIVACIDADE.md"))));
            p.Children.Add(Estilo.Caixa(sobre));

            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20, 12, 20, 12), Content = p };
        }

        void TrocarIdioma(string cod)
        {
            Ambiente.Mudar(s => s.Idioma = cod);
            L.Usar(cod);
            MontarMotor();
            Montar();
        }

        void TrocarTema(string tema)
        {
            Ambiente.Mudar(s => s.Tema = tema);
            Estilo.Aplicar(tema);
            Montar();
            if (Dono != null) { Dono.Background = Estilo.Fundo; Estilo.BarraDeTitulo(Dono); }
        }

        void MostrarLinha(Registro.Linha l)
        {
            if (_registro == null || _registro.Items.OfType<TextBlock>().Any(t => ReferenceEquals(t.Tag, l))) return;   // a mesma linha nunca entra duas vezes
            _registro.Items.Insert(0, new TextBlock { Tag = l, Text = $"{L.Data(l.Quando)}  {l.Texto}", Foreground = l.Problema ? Estilo.Amarelo : Estilo.Fraco, TextWrapping = TextWrapping.Wrap });
            while (_registro.Items.Count > 200) _registro.Items.RemoveAt(_registro.Items.Count - 1);
        }

        // =============================== NUVEM ===============================
        static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(15) };
        LoginGoogle _login;

        LoginGoogle Login()
        {
            if (_login != null) return _login;
            var chave = ChaveDoApp.Ler();
            return chave == null ? null : _login = new LoginGoogle(chave, new CofreWindows(Path.Combine(Ambiente.Pasta, "google.bin")), Http);
        }

        void MostrarNuvem(string texto) { _textoNuvem = texto; if (_nuvem != null) _nuvem.Text = texto; }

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
                    if (login == null) aviso = L.T("Google Drive escolhido, mas esta cópia do GameModeSync foi compilada sem a chave do Google.");
                    else if (!login.Conectado) aviso = L.T("Google Drive: precisa entrar de novo (aba Configurações → Onde guardar).");
                    else
                    {
                        var g = new ProvedorGoogle(login, Http);
                        Motor = new Motor(Ambiente, g);
                        _ = g.LerContaAsync().ContinueWith(_ => Dispatcher.BeginInvoke(() => { if (Motor?.Provedor == g) MostrarNuvem(TextoNuvem(g.Nome)); }));
                    }
                }
            }
            catch (Exception ex) { Ambiente.Registro.Erro(L.F("Não consegui abrir a nuvem: {0}", ex.Message)); }
            MostrarNuvem(aviso ?? (Motor == null ? L.T("Nuvem: ainda não escolhida.") : TextoNuvem(Motor.Provedor.Nome)));
            _ = Motor?.AnunciarAparelhoAsync().ContinueWith(t => { if (t.Exception != null) Ambiente.Registro.Erro(L.F("Nuvem fora do ar: {0}", t.Exception.InnerException?.Message)); });
            AtualizarTextoAuto();
        }

        string TextoNuvem(string nome) => L.F("Nuvem: {0}", nome) + "   ·   " + L.F("Este aparelho: {0}", Ambiente.Estado.NomeAparelho);

        /// <summary>Trocar de nuvem solta os jogos deste aparelho (eles moram na nuvem antiga). Nada é apagado. false = cancelou.</summary>
        bool PodeTrocarDeNuvem(Window dono, string nova)
        {
            var e = Ambiente.Estado;
            if (e.Jogos.Count == 0 || e.Provedor == null) return true;
            if (!Estilo.Perguntar(dono, L.T("Trocar de nuvem"), L.F("Este aparelho tem {0} jogo(s) ligado(s) à nuvem atual.\n\nAo trocar para {1}, eles ficam soltos aqui (NADA é apagado: nem as pastas de saves, nem a nuvem antiga). Depois é só adicionar de novo na nuvem nova.\n\nContinuar?", e.Jogos.Count, nova))) return false;
            Ambiente.Mudar(s => s.Jogos.Clear());
            Ambiente.Registro.Info(L.T("Nuvem trocada: os jogos deste aparelho foram soltos (nada apagado)"));
            return true;
        }

        async void EntrarGoogle(Window dono)
        {
            var login = Login();
            if (login == null)
            {
                Estilo.Avisar(dono, "Google Drive", L.T("Esta cópia do GameModeSync foi compilada sem a chave do Google (o arquivo google-oauth.json do cadastro no Google Cloud)."), true);
                return;
            }
            // entrar de novo depois que o login venceu mantém os jogos; trocar de nuvem (ou de conta) solta
            if ((Ambiente.Estado.Provedor != "google" || login.Conectado) && !PodeTrocarDeNuvem(dono, Ambiente.Estado.Provedor == "google" ? L.T("outra conta do Google") : "Google Drive")) return;
            dono?.Close();
            MostrarNuvem(L.T("Google Drive: esperando você entrar no navegador… (a senha é digitada no site do Google, nunca aqui)"));
            var erro = await login.EntrarAsync(url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));
            if (erro != null)
            {
                Ambiente.Registro.Erro("Google: " + erro);
                Estilo.Avisar(Dono, "Google Drive", erro, true);
                MontarMotor();
                return;
            }
            Ambiente.Mudar(s => s.Provedor = "google");
            Ambiente.Registro.Info(L.T("Conectado ao Google Drive (pasta \"GameModeSync\")"));
            MontarMotor();
            if (_aba == Aba.Configuracoes) AbrirAba(Aba.Configuracoes);
            await Atualizar();
        }

        void AtualizarTextoAuto()
        {
            if (_auto == null) return;
            var e = Ambiente.Estado;
            if (Motor == null) { _auto.Text = ""; return; }
            if (!e.AutomaticoLigado) { _auto.Text = "✋ " + L.T("Automático desligado neste aparelho: use \"Sincronizar agora\"."); return; }
            if (_dono == null) { _auto.Text = L.T("Automático: quem está cuidando é o outro programa aberto (GameModeHub ou outra janela do GameModeSync)."); return; }
            if (_cicloRodando) { _auto.Text = "⟳ " + L.T("Automático: conferindo os jogos agora…"); return; }
            var falta = _proximoCiclo - DateTime.Now;
            var quando = falta <= TimeSpan.Zero ? L.T("em instantes") : falta.TotalMinutes >= 1 ? L.F("em {0} min {1} s", (int)falta.TotalMinutes, falta.Seconds) : L.F("em {0} s", falta.Seconds);
            _auto.Text = L.F("Automático: a cada {0} min · próxima verificação {1}", e.MinutosAutomatico, quando);
        }

        async Task Tique()
        {
            if (Motor == null) return;
            if (_dono == null) { _dono = Ambiente.TentarSerDono(); AtualizarTextoAuto(); }
            if (_dono != null && Ambiente.Estado.AutomaticoLigado && DateTime.Now >= _proximoCiclo && !_cicloRodando)
            {
                _cicloRodando = true; AtualizarTextoAuto();
                _proximoCiclo = DateTime.Now.AddMinutes(Math.Max(1, Ambiente.Estado.MinutosAutomatico));
                try { await Motor.CicloAutomaticoAsync(); } catch (Exception ex) { Ambiente.Registro.Erro(L.F("Automático: {0}", ex.Message)); }
                finally { _cicloRodando = false; AtualizarTextoAuto(); }
            }
            if (_aba == Aba.Jogos) await Atualizar();
        }

        // =============================== LISTA DE JOGOS ===============================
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
                    p.Children.Add(Estilo.Selo(IErro, Estilo.Vermelho, L.T("Não sincronizou")));
                    p.Children.Add(Estilo.Txt(ex.Message, 13, Estilo.Texto));
                    p.Children.Add(Estilo.Linha(Estilo.Botao(L.T("Entrar no Google"), () => EntrarGoogle(null), true)));
                    _lista.Children.Add(Estilo.Caixa(p));
                    return;
                }
                catch (Exception ex)
                {
                    _lista.Children.Clear();
                    var p = new StackPanel();
                    p.Children.Add(Estilo.Selo(IErro, Estilo.Vermelho, L.T("Não sincronizou")));
                    p.Children.Add(Estilo.Txt(L.F("Não consegui ler a nuvem: {0}", ex.Message), 13, Estilo.Texto));
                    _lista.Children.Add(Estilo.Caixa(p));
                    return;
                }
                _lista.Children.Clear();
                if (jogos.Count == 0)
                    _lista.Children.Add(Estilo.Caixa(Estilo.Txt(L.T("Nenhum jogo ainda. Clique em \"+ Adicionar jogo\" e escolha a pasta de saves de um emulador ou jogo."), 13, Estilo.Fraco)));
                foreach (var j in jogos.OrderBy(j => j.Local == null).ThenBy(j => j.Nome, StringComparer.CurrentCultureIgnoreCase))
                    _lista.Children.Add(CartaoJogo(j));
            }
            finally { _atualizando = false; }
        }

        UIElement CartaoBoasVindas()
        {
            var p = new StackPanel();
            p.Children.Add(Estilo.Txt(L.T("Primeiro passo: onde guardar os saves"), 16, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt("\n• " + L.T("Google Drive: os saves ficam na pasta \"GameModeSync\" do seu Drive. O app só enxerga o que ele mesmo criou.") + "\n• " +
                L.T("Ou uma PASTA: do Google Drive para computador, OneDrive, Dropbox, Syncthing, ou só de teste."), 13, Estilo.Fraco));
            var entrar = Estilo.Botao(L.T("Entrar no Google Drive"), () => EntrarGoogle(null), true);
            entrar.IsEnabled = ChaveDoApp.Ler() != null;
            p.Children.Add(Estilo.Linha(entrar, Estilo.Botao("📂 " + L.T("Usar uma pasta"), EscolherNuvem)));
            return Estilo.Caixa(p);
        }

        /// <summary>O selo de cada jogo: ícone, cor, texto e se gira.</summary>
        (string icone, Brush cor, string texto, bool gira) Selo(EstadoJogo j)
        {
            if (_ocupados.Contains(j.Id)) return (IGira, Estilo.Azul, L.T("Sincronizando…"), true);
            var falhou = Motor?.FalhaDe(j.Id);
            bool auto = j.Nuvem?.Automatico ?? true;
            switch (j.Situacao)
            {
                case Situacao.EmDia: return (ICerto, Estilo.Verde, L.T("Sincronizado"), false);
                case Situacao.Enviar or Situacao.Baixar when falhou != null: return (IErro, Estilo.Vermelho, L.T("Não sincronizou"), false);
                case Situacao.Enviar or Situacao.Baixar when !auto || !Ambiente.Estado.AutomaticoLigado:
                    return (IMao, Estilo.Amarelo, j.Situacao == Situacao.Enviar ? L.T("Manual: precisa enviar") : L.T("Manual: precisa baixar"), false);
                case Situacao.Enviar: return (ISobe, Estilo.Azul, L.T("Vai enviar"), false);
                case Situacao.Baixar: return (IDesce, Estilo.Azul, L.T("Vai baixar"), false);
                case Situacao.Conflito: return (IAviso, Estilo.Amarelo, L.T("Conflito: escolha"), false);
                case Situacao.PastaVazia or Situacao.SemPasta or Situacao.Erro: return (IErro, Estilo.Vermelho, L.T("Não sincronizou"), false);
                case Situacao.SemSave: return (IInfo, Estilo.Fraco, L.T("Sem save ainda"), false);
                default: return (IPasta, Estilo.Fraco, L.T("Não está neste aparelho"), false);
            }
        }

        UIElement CartaoJogo(EstadoJogo j)
        {
            var p = new StackPanel();
            var cab = new DockPanel();
            var (ic, cor, st, gira) = Selo(j);
            var selo = Estilo.Selo(ic, cor, st, gira); DockPanel.SetDock(selo, Dock.Right);
            cab.Children.Add(selo);
            cab.Children.Add(Estilo.Txt(j.Nome, 16, Estilo.Texto, true));
            p.Children.Add(cab);

            var falhou = Motor?.FalhaDe(j.Id);
            bool ruim = j.Situacao is Situacao.Conflito or Situacao.PastaVazia or Situacao.Erro or Situacao.SemPasta;
            var detalhe = falhou != null && j.Situacao is Situacao.Enviar or Situacao.Baixar ? falhou : j.Detalhe;
            p.Children.Add(Estilo.Txt(detalhe, 12, ruim || (falhou != null && j.Situacao is Situacao.Enviar or Situacao.Baixar) ? cor : Estilo.Fraco));

            var a = j.Nuvem?.Atual;
            if (a != null)
                p.Children.Add(Estilo.Txt(L.F("Nuvem: versão {0}, de {1}, {2}, {3} arquivo(s), {4}", a.Numero, a.NomeAparelho, L.Data(a.QuandoUtc.ToLocalTime()), a.Arquivos.Count, Pastas.Tamanho(a.Arquivos.Sum(x => x.Tamanho)))
                    + (a.EmBranco ? " " + L.T("(em branco)") : "") + (j.Nuvem.Automatico ? "" : "   ·   " + L.T("automático DESLIGADO")), 12, Estilo.Fraco));
            if (j.Local != null)
            {
                var r = j.Retrato;
                var aqui = r == null || r.Erro != null ? "" : r.Vazia ? " " + L.T("(vazia)") : " (" + L.F("{0} arquivo(s), {1}", r.Arquivos.Count, Pastas.Tamanho(r.Bytes))
                    + (r.MaisNovoUtc is { } d ? ", " + L.F("mudou em {0}", L.Data(d.ToLocalTime())) : "") + (r.EmBranco ? ", " + L.T("em branco") : "") + ")";
                p.Children.Add(Estilo.Txt(L.F("Neste aparelho: {0}", j.Local.Pasta) + aqui, 12, Estilo.Fraco));
                if (j.Local.UltimaSyncUtc is { } u) p.Children.Add(Estilo.Txt(L.F("Última sincronização neste aparelho: {0}", L.Ha(u)), 12, Estilo.Fraco));
                if (j.Local.Processos?.Count > 0) p.Children.Add(Estilo.Txt(L.F("Não troca o save com aberto: {0}", string.Join(", ", j.Local.Processos)), 12, Estilo.Fraco));
            }

            bool livre = !_ocupados.Contains(j.Id);
            var botoes = new List<UIElement>();
            if (j.Local == null && j.Nuvem != null)
                botoes.Add(Estilo.Botao(L.T("Ligar a uma pasta deste aparelho…"), () => Ligar(j), true));
            else if (j.Situacao == Situacao.Conflito)
            {
                botoes.Add(Estilo.Botao(L.T("Ficar com o deste aparelho"), () => _ = Escolher(j, Escolha.FicarComEste), false, Estilo.Azul));
                botoes.Add(Estilo.Botao(L.T("Ficar com o da nuvem"), () => _ = Escolher(j, Escolha.FicarComNuvem), false, Estilo.Azul));
                botoes.Add(Estilo.Botao(L.T("Guardar os dois"), () => _ = Escolher(j, Escolha.GuardarOsDois), true));
            }
            else if (j.Situacao == Situacao.PastaVazia)
                botoes.Add(Estilo.Botao(L.T("Ficar com o da nuvem"), () => _ = Escolher(j, Escolha.FicarComNuvem), true));
            else if (j.Local != null && j.Situacao != Situacao.Erro)
                botoes.Add(Estilo.Botao(L.T("Sincronizar agora"), () => _ = Sincronizar(j.Id, j.Nome, Escolha.Auto), j.Situacao is Situacao.Enviar or Situacao.Baixar));
            if (j.Local != null) botoes.Add(Estilo.Botao("📂 " + L.T("Abrir pasta"), () => AbrirPasta(j.Local.Pasta)));
            if (j.Nuvem?.Atual != null && j.Local != null) botoes.Add(Estilo.Botao("🕘 " + L.T("Versões…"), () => Versoes(j)));
            botoes.Add(Estilo.Botao(L.T("Opções…"), () => Opcoes(j)));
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
                if (!r.Ok) Estilo.Avisar(Dono, nome, r.Mensagem, true);
            }
            finally { _ocupados.Remove(id); await Atualizar(); }
        }

        async Task Escolher(EstadoJogo j, Escolha e)
        {
            var a = j.Nuvem?.Atual;
            var r = j.Retrato;
            string desteLado = r == null ? "" : "\n\n" + L.F("Neste aparelho: {0} arquivo(s), {1}", r.Arquivos.Count, Pastas.Tamanho(r.Bytes)) + (r.MaisNovoUtc is { } d ? ", " + L.F("mudou em {0}", L.Data(d.ToLocalTime())) : "");
            string daNuvem = a == null ? "" : "\n" + L.F("Na nuvem: versão {0}, de {1}, {2}", a.Numero, a.NomeAparelho, L.Data(a.QuandoUtc.ToLocalTime()));
            string texto = e switch
            {
                Escolha.FicarComEste => L.T("O save DESTE aparelho vai para a nuvem e para os outros aparelhos.\nO da nuvem não se perde: continua em \"Versões\"."),
                Escolha.FicarComNuvem => L.T("O save da NUVEM vem para este aparelho.\nAntes, o deste aparelho é copiado para as cópias de segurança."),
                _ => L.T("O save da NUVEM vem para este aparelho, e o deste aparelho fica guardado numa cópia separada que nunca é apagada sozinha (pasta \"Cópias de segurança\")."),
            };
            if (!Estilo.Perguntar(Dono, j.Nome, texto + desteLado + daNuvem + "\n\n" + L.T("Continuar?"))) return;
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
            Estilo.Avisar(Dono, L.T("Sincronizar tudo"), (feitos == 0 ? L.T("Nada precisava mudar.") : L.F("{0} jogo(s) sincronizado(s).", feitos))
                + (parados > 0 ? "\n" + L.F("{0} jogo(s) esperando você (veja os avisos amarelos e vermelhos).", parados) : ""), parados > 0);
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
            p.Children.Add(Estilo.Txt(L.T("Onde guardar os saves"), 18, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt("\n" + L.F("Agora: {0}", Motor?.Provedor.Nome ?? (est.Provedor == "google" ? L.T("Google Drive (precisa entrar)") : L.T("nada escolhido"))), 13, Estilo.Texto));
            Window w = null;

            p.Children.Add(Estilo.Txt("\nGOOGLE DRIVE", 13, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt(L.T("Os saves ficam na pasta \"GameModeSync\" do seu Drive (dá para ver pelo navegador). O app só enxerga o que ele mesmo criou. A senha é digitada no site do Google, nunca no app.")
                + (login == null ? "\n⚠ " + L.T("Esta cópia foi compilada sem a chave do Google.") : ""), 13, Estilo.Fraco));
            var entrar = Estilo.Botao(est.Provedor == "google" && login?.Conectado == true ? L.T("Entrar com outra conta") : L.T("Entrar no Google Drive"), () => EntrarGoogle(w), true);
            entrar.IsEnabled = login != null;
            var sair = login?.Conectado == true ? Estilo.Botao(L.T("Sair do Google"), () =>
            {
                if (!Estilo.Perguntar(w, L.T("Sair do Google"), L.T("Desconectar este aparelho do Google Drive?\n\nNada é apagado (nem no Drive, nem os saves). A sincronização para até entrar de novo."))) return;
                login.Sair(); Ambiente.Registro.Info(L.T("Desconectado do Google Drive")); MontarMotor(); w.Close();
                if (_aba == Aba.Configuracoes) AbrirAba(Aba.Configuracoes); else _ = Atualizar();
            }) : null;
            p.Children.Add(Estilo.Linha(entrar, sair));

            p.Children.Add(Estilo.Txt("\n" + L.T("UMA PASTA"), 13, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt(L.T("Dentro dela o GameModeSync cria a pasta \"GameModeSync\". Pode ser uma pasta do Google Drive para computador, OneDrive, Dropbox ou Syncthing (escolha a MESMA nos outros aparelhos), ou só de teste. Trocar não apaga nada.")
                + (!string.IsNullOrEmpty(atual) ? "\n" + L.F("Última pasta usada: {0}", atual) : ""), 13, Estilo.Fraco));
            p.Children.Add(Estilo.Linha(
                Estilo.Botao("📂 " + L.T("Escolher pasta…"), () =>
                {
                    var pasta = EscolherPasta(w, L.T("Pasta que faz o papel da nuvem"), atual);
                    if (pasta == null) return;
                    var proib = Pastas.Proibida(pasta);
                    if (proib != null && !Directory.Exists(Path.Combine(pasta, "GameModeSync"))) { Estilo.Avisar(w, L.T("Pasta"), proib, true); return; }
                    if (Ambiente.Estado.Jogos.Any(j => Path.GetFullPath(pasta).StartsWith(Path.TrimEndingDirectorySeparator(j.Pasta) + "\\", StringComparison.OrdinalIgnoreCase) || Path.GetFullPath(pasta).Equals(j.Pasta, StringComparison.OrdinalIgnoreCase)))
                    { Estilo.Avisar(w, L.T("Pasta"), L.T("Essa pasta é (ou está dentro de) uma pasta de saves de um jogo. Escolha outra."), true); return; }
                    bool mesma = est.Provedor == "pasta" && string.Equals(Path.GetFullPath(pasta), Path.GetFullPath(atual ?? pasta), StringComparison.OrdinalIgnoreCase) && atual != null;
                    if (!mesma && !PodeTrocarDeNuvem(w, L.F("a pasta {0}", pasta))) return;
                    Ambiente.Mudar(s => { s.Provedor = "pasta"; s.ProvedorPasta = pasta; });
                    Ambiente.Registro.Info(L.F("Nuvem: {0}", pasta));
                    MontarMotor();
                    w.Close();
                    if (_aba == Aba.Configuracoes) AbrirAba(Aba.Configuracoes); else _ = Atualizar();
                }),
                Estilo.Botao(L.T("Cancelar"), () => w.Close())));
            w = Estilo.Janela(Dono, L.T("Onde guardar"), p, 600);
            w.ShowDialog();
        }

        void OpcoesAutomatico()
        {
            var e = Ambiente.Estado;
            var p = new StackPanel();
            p.Children.Add(Estilo.Txt(L.T("Automático"), 18, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt("\n" + L.T("De tempos em tempos o GameModeSync confere os jogos com \"automático\" ligado e envia ou baixa sozinho. Conflitos e pastas vazias NUNCA são resolvidos sozinhos: ficam esperando você."), 13, Estilo.Fraco));
            var liga = Estilo.Marcar(L.T("Ligado neste aparelho"), e.AutomaticoLigado);
            p.Children.Add(liga);
            p.Children.Add(Estilo.Txt(L.T("A cada quantos minutos (1 a 120):"), 13));
            var min = Estilo.Campo(e.MinutosAutomatico.ToString());
            p.Children.Add(min);
            Window w = null;
            p.Children.Add(Estilo.Linha(Estilo.Botao(L.T("Salvar"), () =>
            {
                if (!int.TryParse(min.Text.Trim(), out var m) || m < 1 || m > 120) { Estilo.Avisar(w, L.T("Automático"), L.T("Use um número de 1 a 120."), true); return; }
                Ambiente.Mudar(s => { s.AutomaticoLigado = liga.IsChecked == true; s.MinutosAutomatico = m; });
                _proximoCiclo = DateTime.MinValue;
                AtualizarTextoAuto();
                w.Close();
                if (_aba == Aba.Configuracoes) AbrirAba(Aba.Configuracoes);
            }, true), Estilo.Botao(L.T("Cancelar"), () => w.Close())));
            w = Estilo.Janela(Dono, L.T("Automático"), p, 480);
            w.ShowDialog();
        }

        void AdicionarJogo()
        {
            if (Motor == null) { EscolherNuvem(); if (Motor == null) return; }
            var p = new StackPanel();
            p.Children.Add(Estilo.Txt(L.T("Adicionar jogo"), 18, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt("\n" + L.T("Um \"jogo\" é uma pasta de saves: pode ser de um jogo só ou de um emulador inteiro (ex.: a pasta saves do RetroArch).\nSe o jogo já está na nuvem (veio de outro aparelho), não crie de novo: use \"Ligar a uma pasta deste aparelho\" no cartão dele."), 13, Estilo.Fraco));
            p.Children.Add(Estilo.Txt("\n" + L.T("Nome:"), 13));
            var nome = Estilo.Campo();
            p.Children.Add(nome);
            p.Children.Add(Estilo.Txt(L.T("Pasta de saves:"), 13));
            var pasta = Estilo.Campo(); pasta.IsReadOnly = true;
            p.Children.Add(pasta);
            var info = Estilo.Txt("", 12, Estilo.Fraco);
            Window w = null;
            p.Children.Add(Estilo.Linha(Estilo.Botao("📂 " + L.T("Escolher pasta…"), () =>
            {
                var esc = EscolherPasta(w, L.T("Pasta de saves do jogo ou do emulador"));
                if (esc == null) return;
                pasta.Text = esc;
                if (string.IsNullOrWhiteSpace(nome.Text)) nome.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(esc));
                var r = Pastas.Olhar(esc);
                info.Text = r.Erro ?? (r.Vazia ? L.T("A pasta está vazia.") : L.F("{0} arquivo(s), {1}", r.Arquivos.Count, Pastas.Tamanho(r.Bytes)) + (r.EmBranco ? " — ⚠ " + L.T("todos em branco (sem dado nenhum)") : ""));
            })));
            p.Children.Add(info);
            p.Children.Add(Estilo.Txt("\n" + L.T("Programa do emulador (opcional). Com ele aberto o GameModeSync não troca o save. Ex.: Cemu, pcsx2-qt, azahar, retroarch. Vários: separe por vírgula."), 12, Estilo.Fraco));
            var procs = Estilo.Campo();
            p.Children.Add(procs);
            Button adicionar = null;
            adicionar = Estilo.Botao(L.T("Adicionar e enviar"), async () =>
            {
                if (!adicionar.IsEnabled) return;
                adicionar.IsEnabled = false;   // dois cliques seguidos não criam o jogo duas vezes
                var (id, erro) = await Motor.CriarJogoAsync(nome.Text, pasta.Text, procs.Text.Split(','));
                if (erro != null) { adicionar.IsEnabled = true; Estilo.Avisar(w, L.T("Adicionar jogo"), erro, true); return; }
                w.Close();
                await Sincronizar(id, nome.Text.Trim(), Escolha.Auto);
            }, true);
            p.Children.Add(Estilo.Linha(adicionar, Estilo.Botao(L.T("Cancelar"), () => w.Close())));
            w = Estilo.Janela(Dono, L.T("Adicionar jogo"), p);
            w.ShowDialog();
        }

        void Ligar(EstadoJogo j)
        {
            var pasta = EscolherPasta(Dono, L.F("Pasta de saves de \"{0}\" neste aparelho", j.Nome));
            if (pasta == null) return;
            var r = Pastas.Olhar(pasta);
            var oque = r.Erro ?? (r.TemSave ? L.F("A pasta tem {0} arquivo(s) com save. Se for diferente do da nuvem, eu vou perguntar qual fica (nada é apagado).", r.Arquivos.Count)
                                             : L.T("A pasta não tem save: o da nuvem vai ser baixado para ela."));
            if (!Estilo.Perguntar(Dono, j.Nome, L.F("Ligar \"{0}\" à pasta\n{1}\n\n{2}\n\nContinuar?", j.Nome, pasta, oque))) return;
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
            p.Children.Add(Estilo.Txt(L.F("Versões de {0}", n.Nome), 18, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt("\n" + L.F("A nuvem guarda as últimas {0}. Voltar para uma versão antiga faz uma cópia do save deste aparelho antes e envia a versão escolhida para todos os aparelhos como versão nova.", Motor.VersoesGuardadas), 13, Estilo.Fraco));
            Window w = null;
            foreach (var v in new[] { n.Atual }.Concat(n.Anteriores))
            {
                var linha = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
                if (v != n.Atual)
                {
                    var b = Estilo.Botao(L.T("Voltar para esta"), async () =>
                    {
                        if (!Estilo.Perguntar(w, n.Nome, L.F("Voltar para a versão {0} ({1}, de {2})?\n\nO save atual deste aparelho vai para as cópias de segurança e a versão {0} vira a mais nova em todos os aparelhos.", v.Numero, L.Data(v.QuandoUtc.ToLocalTime()), v.NomeAparelho))) return;
                        w.Close();
                        if (!_ocupados.Add(j.Id)) return;
                        await Atualizar();
                        try { var r = await Motor.RestaurarAsync(j.Id, v.Numero); Estilo.Avisar(Dono, n.Nome, r.Mensagem, !r.Ok); }
                        finally { _ocupados.Remove(j.Id); await Atualizar(); }
                    });
                    DockPanel.SetDock(b, Dock.Right); linha.Children.Add(b);
                }
                linha.Children.Add(Estilo.Txt((v == n.Atual ? "★ " : "") + L.F("Versão {0} · {1} · {2} · {3} arquivo(s), {4}", v.Numero, L.Data(v.QuandoUtc.ToLocalTime()), v.NomeAparelho, v.Arquivos.Count, Pastas.Tamanho(v.Arquivos.Sum(x => x.Tamanho))) + (v.EmBranco ? " · " + L.T("em branco") : ""), 13));
                p.Children.Add(linha);
            }
            p.Children.Add(Estilo.Linha(Estilo.Botao(L.T("Fechar"), () => w.Close())));
            w = Estilo.Janela(Dono, L.T("Versões"), p, 680);
            w.ShowDialog();
        }

        void Opcoes(EstadoJogo j)
        {
            var p = new StackPanel();
            p.Children.Add(Estilo.Txt(L.F("Opções de {0}", j.Nome), 18, Estilo.Texto, true));
            p.Children.Add(Estilo.Txt("\n" + L.T("Nome (vale para todos os aparelhos):"), 13));
            var nome = Estilo.Campo(j.Nome); p.Children.Add(nome);
            var auto = Estilo.Marcar(L.T("Automático (vale para todos os aparelhos)"), j.Nuvem?.Automatico ?? true);
            p.Children.Add(auto);
            TextBox procs = null;
            if (j.Local != null)
            {
                p.Children.Add(Estilo.Txt(L.T("Programa do emulador neste aparelho (com ele aberto não troca o save; separe por vírgula):"), 13));
                procs = Estilo.Campo(string.Join(", ", j.Local.Processos ?? new())); p.Children.Add(procs);
            }
            Window w = null;
            var botoes = new List<UIElement>
            {
                Estilo.Botao(L.T("Salvar"), async () =>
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
                botoes.Add(Estilo.Botao(L.T("Soltar deste aparelho"), async () =>
                {
                    if (!Estilo.Perguntar(w, j.Nome, L.T("Soltar este jogo DESTE aparelho?\n\nNada é apagado: a pasta continua igual e a nuvem também. Só para de sincronizar aqui."))) return;
                    await Motor.DesligarAsync(j.Id); w.Close(); await Atualizar();
                }));
            botoes.Add(Estilo.Botao(L.T("Cancelar"), () => w.Close()));
            p.Children.Add(Estilo.Linha(botoes.ToArray()));
            if (j.Nuvem != null)
            {
                p.Children.Add(Estilo.Txt("\n" + L.T("Excluir da nuvem: o jogo sai da nuvem para TODOS os aparelhos e vai para a lixeira (no Google Drive dá para recuperar por 30 dias). Os saves nas pastas dos aparelhos NÃO são apagados."), 12, Estilo.Fraco));
                p.Children.Add(Estilo.Linha(Estilo.Botao("🗑 " + L.T("Excluir da nuvem…"), async () =>
                {
                    if (!Estilo.Perguntar(w, L.T("Excluir da nuvem"), L.F("Excluir \"{0}\" da nuvem?\n\n• Ele some da nuvem e de todos os aparelhos ({1} versão(ões) vão juntas para a lixeira).\n• Os saves nas pastas dos aparelhos continuam onde estão.\n• No Google Drive dá para recuperar pela lixeira por 30 dias.\n\nContinuar?",
                        j.Nome, j.Nuvem.Anteriores.Count + (j.Nuvem.Atual != null ? 1 : 0)))) return;
                    var erro = await Motor.ExcluirDaNuvemAsync(j.Id);
                    if (erro != null) { Estilo.Avisar(w, j.Nome, erro, true); return; }
                    w.Close(); await Atualizar();
                }, false, Estilo.Perigo)));
            }
            w = Estilo.Janela(Dono, L.T("Opções"), p);
            w.ShowDialog();
        }

        /// <summary>
        /// SÓ PARA TESTE (variável GMS_FOTO): fotografa cada aba em PT-BR escuro, EN claro e ES escuro, por dentro do app
        /// (funciona até com a tela do PC bloqueada). O primeiro jogo aparece "Sincronizando…" para ver o selo girando.
        /// </summary>
        public async Task Fotografar(string pasta)
        {
            Directory.CreateDirectory(pasta);
            var j = Ambiente.Estado.Jogos.FirstOrDefault();
            if (j != null) _ocupados.Add(j.Id);
            foreach (var (idi, tema) in new[] { ("pt", "escuro"), ("en", "claro"), ("es", "escuro") })
            {
                Ambiente.Mudar(s => { s.Idioma = idi; s.Tema = tema; });
                L.Usar(idi); Estilo.Aplicar(tema); MontarMotor(); Montar();
                foreach (var a in new[] { Aba.Jogos, Aba.Aparelhos, Aba.Atividade, Aba.Configuracoes })
                {
                    AbrirAba(a);
                    await Task.Delay(400); await Atualizar(); await Task.Delay(1500);
                    UpdateLayout();
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(this);
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    using var f = File.Create(Path.Combine(pasta, $"{idi}-{tema}-{(int)a}-{a}.png"));
                    png.Save(f);
                }
            }
            _ocupados.Clear();
        }

        static void AbrirPasta(string pasta)
        {
            try { Directory.CreateDirectory(pasta); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + pasta + "\"") { UseShellExecute = true }); } catch { }
        }

        static void AbrirSite(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
