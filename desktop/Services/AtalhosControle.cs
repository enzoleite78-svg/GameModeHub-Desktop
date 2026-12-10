// ======================================================================================================
//  ARQUIVO: Services/AtalhosControle.cs
//  Atalhos do controle: catalogo de acoes (abrir modo, tecla, programa, Modo TV, mouse...), atalhos de fabrica (DeFabrica), execucao, e nomes/cores dos botoes conforme o estilo (xbox/playstation/nintendo: Rotular troca tokens {A}{B}{X}{Y}{LB}...).
//  GamepadService casa a mascara EXATA de botoes e chama aqui. Texto novo que cite botoes deve passar por Rotular.
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using GameModeHub.Core;
using GameModeHub.Views;

namespace GameModeHub.Services
{
    /// <summary>Tipo de informação extra que a ação precisa.</summary>
    public enum ParametroAtalho { Nenhum, Modo, Tecla, Programa }

    public sealed record AcaoControle(string Id, string Nome, ParametroAtalho Parametro = ParametroAtalho.Nenhum, bool Repete = false);

    /// <summary>
    /// NOVO 3.4.19: os atalhos do controle agora são todos configuráveis (tela "Controle e atalhos").
    /// Aqui ficam o catálogo de ações, os atalhos de fábrica, os nomes dos botões e quem executa.
    /// </summary>
    public static class AtalhosControle
    {
        public static readonly AcaoControle[] Acoes =
        {
            new("modo.padrao", "Ativar o modo padrão"),
            new("modo", "Ativar um modo específico", ParametroAtalho.Modo),
            new("restaurar", "Restaurar o desktop"),
            new("mouse.alternar", "Ligar / desligar o modo mouse"),
            new("teclado", "Abrir / fechar o teclado na tela"),
            new("fechar.jogo", "Fechar o jogo travado (e soltar o mouse)"),
            new("audio.trocar", "Trocar a saída de áudio (A ⇄ B)"),
            new("volume.mais", "Aumentar o volume", Repete: true),
            new("volume.menos", "Diminuir o volume", Repete: true),
            new("audio.mudo", "Mudo (ligar / desligar)"),
            new("midia.playpause", "Música: tocar / pausar"),
            new("midia.proxima", "Música: próxima"),
            new("midia.anterior", "Música: anterior"),
            new("tv", "Abrir o Modo TV"),
            new("app.abrir", "Abrir o " + AppInfo.Nome + ""),
            new("alttab", "Trocar de janela (Alt+Tab)"),
            new("desktop", "Mostrar a área de trabalho (Win+D)"),
            new("tecla", "Apertar uma tecla ou combinação do teclado", ParametroAtalho.Tecla),
            new("programa", "Abrir um programa", ParametroAtalho.Programa),
        };

        public static AcaoControle Acao(string id) => Acoes.FirstOrDefault(a => a.Id == id);

        private static ushort M(params Botao[] b) => b.Aggregate((ushort)0, (m, x) => (ushort)(m | (ushort)x));

        /// <summary>Atalhos de fábrica (os que o app sempre teve, mais teclado virtual e modo mouse).</summary>
        public static List<AtalhoControle> DeFabrica() => new()
        {
            new() { Botoes = M(Botao.LB, Botao.RB, Botao.Start), SegurarMs = 2000, Acao = "modo.padrao" },
            new() { Botoes = M(Botao.LB, Botao.RB, Botao.Back), SegurarMs = 1500, Acao = "restaurar" },
            new() { Botoes = M(Botao.LB, Botao.RB, Botao.Esq), SegurarMs = 1500, Acao = "fechar.jogo" },
            new() { Botoes = M(Botao.LB, Botao.RB, Botao.Dir), SegurarMs = 0, Acao = "audio.trocar" },
            new() { Botoes = M(Botao.LB, Botao.RB, Botao.Cima), SegurarMs = 0, Acao = "volume.mais" },
            new() { Botoes = M(Botao.LB, Botao.RB, Botao.Baixo), SegurarMs = 0, Acao = "volume.menos" },
            new() { Botoes = M(Botao.Back, Botao.X), SegurarMs = 0, Acao = "teclado" },
            new() { Botoes = M(Botao.Back, Botao.Start), SegurarMs = 1000, Acao = "mouse.alternar" },
            new() { Botoes = M(Botao.Guia), SegurarMs = 3500, Acao = "tv" },
        };

        /// <summary>A lista do usuário (cria com os de fábrica na primeira vez, respeitando a opção antiga do botão Guia).</summary>
        public static List<AtalhoControle> Lista
        {
            get
            {
                var c = ConfigService.Atual;
                if (c.AtalhosControle == null)
                {
                    c.AtalhosControle = DeFabrica();
                    var guia = c.AtalhosControle.First(a => a.Acao == "tv");
                    guia.Ligado = c.AbrirModoTvAoGuia;
                    ConfigService.Salvar();
                }
                return c.AtalhosControle;
            }
        }

        public static void RestaurarDeFabrica()
        {
            ConfigService.Atual.AtalhosControle = DeFabrica();
            ConfigService.Salvar(true);
        }

        // ---------- NOVO 3.4.20: nomes dos botões no desenho do seu controle (só muda o visual) ----------
        // O app sempre lê pela POSIÇÃO do botão (padrão XInput): o de baixo é A no Xbox, ✕ no PlayStation e B no Nintendo.
        public const string Xbox = "xbox", PlayStation = "playstation", Nintendo = "nintendo";

        public static string Estilo => ConfigService.Atual.EstiloBotoes is PlayStation or Nintendo ? ConfigService.Atual.EstiloBotoes : Xbox;

        public static string Nome(Botao b)
        {
            var e = Estilo;
            string Q(string xbox, string ps, string nin) => e == PlayStation ? ps : e == Nintendo ? nin : xbox;
            return b switch
            {
                Botao.A => Q("A", "✕", "B"),
                Botao.B => Q("B", "○", "A"),
                Botao.X => Q("X", "□", "Y"),
                Botao.Y => Q("Y", "△", "X"),
                Botao.LB => Q("LB", "L1", "L"),
                Botao.RB => Q("RB", "R1", "R"),
                Botao.Back => Q("Select", "Share", "Minus"),
                Botao.Start => Q("Start", "Options", "Plus"),
                Botao.Guia => Q("Xbox", "PS", "Home"),
                Botao.L3 => "L3",
                Botao.R3 => "R3",
                Botao.Cima => "▲",
                Botao.Baixo => "▼",
                Botao.Esq => "◀",
                Botao.Dir => "▶",
                _ => b.ToString()
            };
        }

        /// <summary>Troca {A} {B} {X} {Y} {LB} {RB} {LT} {RT} {Select} {Start} {Guia} pelos nomes do controle escolhido.</summary>
        public static string Rotular(string texto)
        {
            var e = Estilo;
            return texto
                .Replace("{LT}", e == PlayStation ? "L2" : e == Nintendo ? "ZL" : "LT")
                .Replace("{RT}", e == PlayStation ? "R2" : e == Nintendo ? "ZR" : "RT")
                .Replace("{A}", Nome(Botao.A)).Replace("{B}", Nome(Botao.B)).Replace("{X}", Nome(Botao.X)).Replace("{Y}", Nome(Botao.Y))
                .Replace("{LB}", Nome(Botao.LB)).Replace("{RB}", Nome(Botao.RB))
                .Replace("{Select}", Nome(Botao.Back)).Replace("{Start}", Nome(Botao.Start)).Replace("{Guia}", Nome(Botao.Guia));
        }

        /// <summary>Cor do símbolo nos botões da frente (como no controle de verdade). null = cor normal do texto.</summary>
        public static string Cor(Botao b)
        {
            if (Estilo == Xbox) return b switch { Botao.A => "#4CC25A", Botao.B => "#F0575D", Botao.X => "#4A9BF5", Botao.Y => "#E8B923", _ => null };
            if (Estilo == PlayStation) return b switch { Botao.A => "#6F9BE8", Botao.B => "#F0675F", Botao.X => "#D98AC4", Botao.Y => "#3FC1A5", _ => null };
            return null;
        }

        private static readonly Botao[] Ordem =
        {
            Botao.Guia, Botao.LB, Botao.RB, Botao.Back, Botao.Start, Botao.Cima, Botao.Baixo, Botao.Esq, Botao.Dir,
            Botao.A, Botao.B, Botao.X, Botao.Y, Botao.L3, Botao.R3
        };

        public static (Botao botao, string nome)[] NomesDosBotoes => Ordem.Select(b => (b, Nome(b))).ToArray();

        public static List<string> Botoes(ushort mascara) =>
            NomesDosBotoes.Where(n => (mascara & (ushort)n.botao) != 0).Select(n => n.nome).ToList();

        public static string Texto(ushort mascara) => mascara == 0 ? "(nenhum botão)" : string.Join(" + ", Botoes(mascara));

        public static string TempoTexto(int ms) => ms <= 0 ? "na hora" : $"segurando {ms / 1000.0:0.#} s";

        public static string Descricao(AtalhoControle a)
        {
            var acao = Acao(a.Acao);
            if (acao == null) return "Ação desconhecida";
            return acao.Parametro switch
            {
                ParametroAtalho.Modo => "Ativar o modo “" + (ConfigService.Perfil.Modos.FirstOrDefault(m => m.Id == a.Parametro)?.Nome ?? "não existe neste perfil") + "”",
                ParametroAtalho.Tecla => "Apertar " + (string.IsNullOrWhiteSpace(a.Parametro) ? "(tecla não escolhida)" : a.Parametro),
                ParametroAtalho.Programa => "Abrir " + (string.IsNullOrWhiteSpace(a.Parametro) ? "(programa não escolhido)" : Path.GetFileNameWithoutExtension(a.Parametro)),
                _ => acao.Nome
            };
        }

        /// <summary>"ctrl+shift+esc" → aperta. Devolve false se a tecla não existir.</summary>
        public static bool ApertarTecla(string texto)
        {
            var partes = (texto ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (partes.Length == 0) return false;
            return InputService.TeclaEspecial(partes[^1], string.Join(",", partes.Take(partes.Length - 1)));
        }

        public static bool TeclaValida(string texto)
        {
            var partes = (texto ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (partes.Length == 0 || InputService.CodigoDaTecla(partes[^1]) == 0) return false;
            return partes.Take(partes.Length - 1).All(p => p.ToLowerInvariant() is "ctrl" or "control" or "alt" or "shift" or "win");
        }

        private static void NaTela(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

        /// <summary>Executa a ação de um atalho (chamado fora da tela, numa tarefa).</summary>
        public static void Executar(AtalhoControle a)
        {
            try
            {
                var controle = App.Controle;
                switch (a.Acao)
                {
                    case "modo.padrao":
                        {
                            var p = ConfigService.Perfil;
                            var id = p.Modos.Any(m => m.Id == p.ModoIdAtalhoPadrao) ? p.ModoIdAtalhoPadrao : p.Modos.FirstOrDefault()?.Id;
                            if (id != null) ModeService.Ativar(id);
                            break;
                        }
                    case "modo":
                        if (ConfigService.Perfil.Modos.Any(m => m.Id == a.Parametro)) ModeService.Ativar(a.Parametro);
                        else ToastWindow.Mostrar("Modo não encontrado", "Este atalho aponta para um modo que não existe neste perfil.", "⚠");
                        break;
                    case "restaurar": ModeService.Restaurar(); break;
                    case "mouse.alternar": ModoMouseService.Alternar(); break;
                    case "teclado": controle?.Vibrar(90); TecladoVirtual.Alternar(); break;
                    case "fechar.jogo": controle?.Vibrar(300); App.FecharJogoTravado(); break;
                    case "audio.trocar":
                        {
                            var n = AudioService.Alternar();
                            controle?.Vibrar(120);
                            ToastWindow.Mostrar("Áudio", n ?? "Saída não encontrada — configure em Geral → Saídas de áudio", n != null ? "🔊" : "⚠");
                            break;
                        }
                    case "volume.mais":
                    case "volume.menos":
                        {
                            var v = AudioService.LerVolume();
                            if (v < 0) break;
                            v = Math.Clamp(v + (a.Acao == "volume.mais" ? 5 : -5), 0, 100);
                            AudioService.DefinirVolume(v);
                            ToastWindow.Mostrar("Volume " + v + "%", null, v == 0 ? "🔈" : "🔊");
                            break;
                        }
                    case "audio.mudo": AudioService.DefinirMudo(); break;
                    case "midia.playpause": InputService.TeclaEspecial("playpause"); break;
                    case "midia.proxima": InputService.TeclaEspecial("next"); break;
                    case "midia.anterior": InputService.TeclaEspecial("prev"); break;
                    case "tv": NaTela(App.AbrirTv); break;
                    case "app.abrir": NaTela(App.MostrarPrincipal); break;
                    case "alttab": InputService.AltTab(); break;
                    case "desktop": InputService.TeclaEspecial("desktop"); break;
                    case "tecla": ApertarTecla(a.Parametro); break;
                    case "programa":
                        if (File.Exists(a.Parametro)) Process.Start(new ProcessStartInfo(a.Parametro) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(a.Parametro) })?.Dispose();
                        else ToastWindow.Mostrar("Programa não encontrado", a.Parametro, "⚠");
                        break;
                }
            }
            catch (Exception ex) { Log.Error("Atalho do controle", ex); }
        }
    }
}
