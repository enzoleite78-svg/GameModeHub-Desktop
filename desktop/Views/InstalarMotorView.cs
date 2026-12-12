// ======================================================================================================
//  ARQUIVO: Views/InstalarMotorView.cs
//  Cartao "Instalar o motor da sincronizacao" (3.4.34), mostrado dentro da tela Sincronizar na nuvem quando o EmuSync ainda nao foi baixado. Substitui a instalacao pela loja de addons.
//  Diz ANTES quantos MB baixa, quanto ocupa e de onde vem. Ao clicar: baixa o manifesto assinado da loja (gmh.emusync), baixa o pacote (ComponenteService confere o SHA-256) e liga o motor.
// ======================================================================================================
using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Views
{
    public sealed class InstalarMotorView : StackPanel
    {
        const string Original = "https://github.com/emu-sync/EmuSync";
        readonly Action _pronto;
        readonly Button _botao;
        readonly ProgressBar _barra = new() { Height = 8, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        readonly TextBlock _estado = Peca.Sub("", new Thickness(0, 10, 0, 0));
        public static bool Baixando { get; private set; }

        public InstalarMotorView(Action pronto)
        {
            _pronto = pronto;
            var p = new StackPanel();
            p.Children.Add(Peca.Forte("⬇  Falta instalar o motor da sincronização (EmuSync)", 16));
            p.Children.Add(Peca.Texto("É ele quem leva os saves para a sua nuvem (Google Drive, Dropbox ou OneDrive). Roda escondido dentro do GameModeHub: nenhum outro programa é instalado no Windows.", new Thickness(0, 8, 0, 14)));
            var t = new WrapPanel();
            t.Children.Add(Peca.Etiqueta(RecursosService.MotorBaixarMB + " MB", "para baixar agora"));
            t.Children.Add(Peca.Etiqueta(RecursosService.MotorInstaladoMB + " MB", "no PC depois de instalar"));
            t.Children.Add(Peca.Etiqueta("~" + RecursosService.MotorMemoriaMB + " MB", "de memória, ligado"));
            p.Children.Add(t);
            p.Children.Add(Peca.Sub("De onde vem: do GitHub do GameModeHub. É uma cópia sem alterações do EmuSync 1.0.10, programa livre e gratuito criado por emu-sync (licença GPLv3 / MIT). O app confere se o arquivo é o certo antes de usar.", new Thickness(0, 6, 0, 12)));
            var b = new WrapPanel();
            _botao = Peca.Botao($"⬇  Baixar e instalar ({RecursosService.MotorBaixarMB} MB)", "BtnPrimario", Instalar);
            b.Children.Add(_botao);
            b.Children.Add(Peca.Botao("Ver o projeto original  ↗", "BtnSecundario", () => ProcessService.Abrir(Original)));
            p.Children.Add(b);
            _barra.BorderThickness = new Thickness(0); _barra.SetResourceReference(BackgroundProperty, "Surface2Brush"); _barra.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
            p.Children.Add(_barra);
            p.Children.Add(_estado);
            Children.Add(Peca.Cartao(p));
        }

        async void Instalar()
        {
            if (Baixando) return;
            Baixando = true; _botao.IsEnabled = false; _barra.Visibility = Visibility.Visible; _barra.Value = 0;
            _estado.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            try
            {
                _estado.Text = "Procurando no GitHub…";
                var a = RecursosService.Motor;
                if (a == null)
                {
                    var item = (await AddonService.LerLoja()).FirstOrDefault(i => i.Id == RecursosService.IdMotor && i.Oficial) ?? throw new InvalidOperationException("a loja não respondeu com o arquivo certo. Tente mais tarde.");
                    await AddonService.BaixarDaLoja(item);
                    a = RecursosService.Motor ?? throw new InvalidOperationException("o arquivo veio incompleto. Tente de novo.");
                }
                if (!ComponenteService.Pronto(a))
                {
                    var prog = new Progress<(long lido, long total)>(x =>
                    {
                        _barra.Value = x.total > 0 ? 100.0 * x.lido / x.total : 0;
                        _estado.Text = x.lido >= x.total ? "Conferindo e instalando…" : $"Baixando… {x.lido / 1048576.0:0} de {Math.Ceiling(x.total / 1048576.0):0} MB";
                    });
                    await ComponenteService.BaixarAsync(a, prog, CancellationToken.None);
                }
                _estado.Text = "Ligando o motor…";
                var r = await ComponenteService.IniciarAsync(a);
                if (!r.Ok) throw new InvalidOperationException(r.Erro);
                ToastWindow.Mostrar("EmuSync instalado", "Agora entre na sua conta da nuvem, na aba EmuSync.", "☁");
                Baixando = false;
                _pronto?.Invoke();
            }
            catch (Exception ex)
            {
                Log.Warn("Instalar EmuSync: " + ex.Message);
                _estado.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
                _estado.Text = ex is System.Net.Http.HttpRequestException ? "Sem conexão ou o GitHub não respondeu. Tente de novo." : "Não deu certo: " + ex.Message;
                _barra.Visibility = Visibility.Collapsed; _botao.Content = "↻  Tentar de novo"; _botao.IsEnabled = true;
            }
            finally { Baixando = false; }
        }
    }
}
