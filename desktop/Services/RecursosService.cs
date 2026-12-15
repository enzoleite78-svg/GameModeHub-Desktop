// ======================================================================================================
//  ARQUIVO: Services/RecursosService.cs
//  OPCOES DE INSTALACAO (3.4.34, so na Padrao): liga e desliga a "Segunda Tela".
//  3.4.45: a sincronizacao de saves saiu do GameModeHub (agora e o app GameModeSync). Retirar (uma vez) apaga so o que tinha sido BAIXADO do EmuSync
//    (programa e cache da tela); a pasta de dados dele (C:\ProgramData\.emusync-data), os saves e as copias de seguranca ficam.
//  Tambem faz a mudanca da 3.4.33 para a 3.4.34: quem tinha o addon "GamePad do Cemu" fica com a Segunda Tela ligada e o addon sai.
//  Tela: Views/OpcoesInstalacaoView.cs (Geral).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    public static class RecursosService
    {
        public const string IdMotor = "gmh.emusync", IdAddonCemu = "gmh.cemupad";
        public static bool SegundaTelaLigada => ConfigService.Atual.SegundaTelaLigada == true;
        /// <summary>Ligou ou desligou alguma parte (a janela mostra/esconde os botões da lateral).</summary>
        public static event Action Mudou;

        /// <summary>Addons que viraram parte do app: não aparecem mais na loja nem na lista de instalados.</summary>
        public static bool VirouParteDoApp(string id) => id is IdMotor or IdAddonCemu;

        /// <summary>Chamado no início, depois de carregar os addons.</summary>
        public static void Preparar()
        {
            var c = ConfigService.Atual;
            bool tinha = AddonService.Achar(IdAddonCemu) is { Oficial: true };
            if (c.SegundaTelaLigada == null)
            {
                c.SegundaTelaLigada = tinha;   // quem já usava continua com tudo ligado; instalação nova começa desligada
                ConfigService.Salvar(true);
                if (tinha) Log.Info("Segunda Tela: o addon GamePad do Cemu virou parte do app");
            }
            if (tinha) try { AddonService.Remover(IdAddonCemu); } catch (Exception ex) { Log.Warn("Tirar addon antigo: " + ex.Message); }
            SepararPersonalizacao();
            AposentarEmuSync();
        }

        /// <summary>
        /// 3.4.45: a sincronização agora é do GameModeSync (app separado). Tira o EmuSync baixado (~110 MB) uma vez.
        /// Fica: C:\ProgramData\.emusync-data (login e cópias do EmuSync), os saves e as cópias de segurança do GameModeHub.
        /// </summary>
        static void AposentarEmuSync()
        {
            bool tinha = AddonService.Achar(IdMotor) != null || Directory.Exists(PastaMotor) || Directory.Exists(CacheDaTela);
            if (!tinha) return;
            try { if (AddonService.Achar(IdMotor) != null) AddonService.Remover(IdMotor); } catch (Exception ex) { Log.Warn("Tirar o EmuSync: " + ex.Message); }
            Task.Run(() => { ApagarPasta(PastaMotor); ApagarPasta(CacheDaTela); Log.Info("Sincronização: o EmuSync baixado foi tirado (agora é o GameModeSync)"); });
        }

        /// <summary>3.4.36: fundo e música eram dos dois consoles; agora cada um tem o seu. O 3DS começa com uma CÓPIA do que já valia (apagar um não estraga o outro).</summary>
        static void SepararPersonalizacao()
        {
            var s = ConfigService.Atual.SegundaTela;
            if (s.Fundo3ds != null && s.Musica3ds != null && s.Volume3ds != null) return;
            string Copiar(string de, string nome)
            {
                if (string.IsNullOrEmpty(de) || !File.Exists(de)) return "";
                try
                {
                    var para = Path.Combine(SegundaTelaService.Pasta, nome + "-" + DateTime.Now.ToString("yyyyMMddHHmmss") + Path.GetExtension(de));
                    File.Copy(de, para, true); return para;
                }
                catch (Exception ex) { Log.Warn("Segunda Tela: separar " + nome + ": " + ex.Message); return ""; }
            }
            s.Fundo3ds ??= Copiar(s.Fundo, "fundo3ds");
            s.Musica3ds ??= Copiar(s.Musica, "musica3ds");
            s.Volume3ds ??= s.Volume;
            ConfigService.Salvar(true);
        }

        // ---------- tamanhos ----------
        static string PastaMotor => Path.Combine(Paths.DataDir, "componentes", IdMotor);
        static string CacheDaTela => Path.Combine(Paths.WebDir, IdMotor);

        public static long Tamanho(string pasta)
        {
            long t = 0;
            try { if (Directory.Exists(pasta)) foreach (var f in new DirectoryInfo(pasta).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) t += f.Length; } catch { }
            return t;
        }

        public static string Texto(long bytes) => bytes <= 0 ? "0 MB" : bytes < 1024 * 1024 ? Math.Max(1, bytes / 1024) + " KB" : bytes < 10L * 1024 * 1024 ? (bytes / 1048576.0).ToString("0.0") + " MB" : Math.Round(bytes / 1048576.0) + " MB";

        public static long TamanhoPersonalizacao() => ArquivosPersonalizados().Sum(f => { try { return new FileInfo(f).Length; } catch { return 0; } });

        static IEnumerable<string> ArquivosPersonalizados() => Directory.Exists(SegundaTelaService.Pasta)
            ? Directory.GetFiles(SegundaTelaService.Pasta).Where(f => Path.GetFileName(f).StartsWith("musica") || Path.GetFileName(f).StartsWith("fundo") || Path.GetFileName(f).StartsWith("icone-")) : Array.Empty<string>();

        /// <summary>Tenta por até 10 s: o navegador embutido demora um pouco para soltar os arquivos.</summary>
        static void ApagarPasta(string pasta)
        {
            for (int i = 0; i < 20; i++)
            {
                try { if (!Directory.Exists(pasta)) return; Directory.Delete(pasta, true); return; }
                catch (Exception ex) { if (i == 19) Log.Warn("Apagar " + Path.GetFileName(pasta) + ": " + ex.Message); else Thread.Sleep(500); }
            }
        }

        // ---------- segunda tela ----------
        public static void LigarSegundaTela()
        {
            ConfigService.Atual.SegundaTelaLigada = true; ConfigService.Salvar(true);
            Log.Info("Segunda Tela: ligada");
            SegundaTelaService.Ajustar();
            Mudou?.Invoke();
        }

        public static void DesligarSegundaTela(bool apagarArquivos)
        {
            var c = ConfigService.Atual;
            c.SegundaTelaLigada = false;   // a vigia para sozinha
            if (apagarArquivos)
            {
                foreach (var f in ArquivosPersonalizados().ToList()) try { File.Delete(f); } catch (Exception ex) { Log.Warn("Segunda Tela: apagar: " + ex.Message); }
                var s = c.SegundaTela; s.Fundo = s.Musica = s.IconePro = s.IconeGamepad = s.Icone3dsUma = s.Icone3dsDuas = "";
            }
            ConfigService.Salvar(true);
            Log.Info("Segunda Tela: desligada");
            Mudou?.Invoke();
        }
    }
}
