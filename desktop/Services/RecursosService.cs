// ======================================================================================================
//  ARQUIVO: Services/RecursosService.cs
//  OPCOES DE INSTALACAO (3.4.34, so na Padrao): liga e desliga as partes grandes do app: "Sincronizacoes" (tela Sincronizar na nuvem + motor do EmuSync) e "Segunda Tela".
//  Desligar a nuvem: para o motor, apaga o que foi BAIXADO (motor + cache da tela dele), tira a tela da lateral e fecha as portas /retroarch/, /3ds/ e /switch/. NUNCA apaga saves, a nuvem, a lista de jogos
//    nem as copias de seguranca. So com a caixinha marcada apaga o login e a identificacao deste PC no EmuSync (ApagarLogin).
//  Tambem faz a mudanca da 3.4.33 para a 3.4.34: quem tinha o addon "GamePad do Cemu" fica com a Segunda Tela ligada e o addon sai.
//  Telas: Views/OpcoesInstalacaoView.cs (Geral) e Views/InstalarMotorView.cs (instala o EmuSync dentro da tela da nuvem).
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
        /// <summary>Tamanhos do motor do EmuSync 1.0.10, para avisar ANTES de baixar (medidos: 48,5 milhões de bytes no GitHub, 110 MB extraídos, 150 MB de memória).</summary>
        public const int MotorBaixarMB = 47, MotorInstaladoMB = 110, MotorMemoriaMB = 150;

        public static bool NuvemLigada => ConfigService.Atual.NuvemLigada;
        public static bool SegundaTelaLigada => ConfigService.Atual.SegundaTelaLigada == true;
        /// <summary>Ligou ou desligou alguma parte (a janela mostra/esconde os botões da lateral).</summary>
        public static event Action Mudou;

        /// <summary>Addons que viraram parte do app: não aparecem mais na loja nem na lista de instalados.</summary>
        public static bool VirouParteDoApp(string id) => id is IdMotor or IdAddonCemu;

        public static AddonManifest Motor => AddonService.Instalados.FirstOrDefault(a => a.Oficial && a.Id == IdMotor && a.Componente != null);
        public static bool MotorPronto => Motor is { } m && ComponenteService.Pronto(m);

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
            if (!c.NuvemLigada) Task.Run(() => ApagarPasta(CacheDaTela));   // sobrou da última vez (a tela do EmuSync ainda segurava os arquivos)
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

        /// <summary>O que volta para o disco ao desligar a nuvem: só o que foi baixado.</summary>
        public static long LiberaNuvem() => Tamanho(PastaMotor) + Tamanho(CacheDaTela);
        public static long TamanhoPersonalizacao() => ArquivosPersonalizados().Sum(f => { try { return new FileInfo(f).Length; } catch { return 0; } });

        static IEnumerable<string> ArquivosPersonalizados() => Directory.Exists(SegundaTelaService.Pasta)
            ? Directory.GetFiles(SegundaTelaService.Pasta).Where(f => Path.GetFileName(f).StartsWith("musica") || Path.GetFileName(f).StartsWith("fundo") || Path.GetFileName(f).StartsWith("icone-")) : Array.Empty<string>();

        // ---------- sincronizações ----------
        public sealed record ResumoNuvem(long Libera, bool MotorInstalado, bool OutroEmuSync, int Jogos, int Automaticos, bool RetroArch, int SavesRetroArch, bool TemLogin);

        public static async Task<ResumoNuvem> LerNuvem()
        {
            var s = await NuvemService.LerAsync();
            return await Task.Run(() =>
            {
                int ra = 0; try { if (Directory.Exists(RetroArchNuvemService.Pasta)) ra = Directory.GetFiles(RetroArchNuvemService.Pasta, "*", SearchOption.AllDirectories).Length; } catch { }
                bool outro = Motor is { } m ? ComponenteService.ModoAtual(m) == ComponenteService.Modo.Externo : s != null;
                return new ResumoNuvem(LiberaNuvem(), MotorPronto, outro, s?.Jogos.Count ?? 0, s?.Jogos.Count(j => j.Automatico) ?? 0,
                    ConfigService.Atual.RetroArchServidor, ra, (!outro || Teste != "") && PastaDados is { } d && (Directory.Exists(Path.Combine(d, "google-token")) || File.Exists(Path.Combine(d, "sync-source.json"))));
            });
        }

        /// <summary>GMH_EMUSYNC_DADOS_TESTE=<pasta>: faz o papel da pasta de dados do EmuSync nos testes.</summary>
        static string Teste => Environment.GetEnvironmentVariable("GMH_EMUSYNC_DADOS_TESTE") ?? "";
        static string PastaDados
        {
            get
            {
                var d = Teste == "" ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), ".emusync-data") : Teste;
                return Directory.Exists(d) ? d : null;
            }
        }

        public static void LigarNuvem()
        {
            ConfigService.Atual.NuvemLigada = true; ConfigService.Salvar(true);
            Log.Info("Sincronizações: ligadas");
            Mudou?.Invoke();
        }

        /// <summary>Desliga e apaga o que foi baixado. Devolve quanto espaço voltou. Chamar na thread da tela (a página do EmuSync precisa ser fechada).</summary>
        public static async Task<long> DesligarNuvem(bool apagarLogin)
        {
            long antes = await Task.Run(LiberaNuvem);
            ConfigService.Atual.NuvemLigada = false; ConfigService.Salvar(true);
            Mudou?.Invoke();   // a tela da nuvem fecha e solta os arquivos
            await Task.Delay(300);
            if (AddonService.Achar(IdMotor) != null) AddonService.Remover(IdMotor);   // para o motor (se for o nosso) e apaga o que foi baixado
            await Task.Run(() =>
            {
                ApagarPasta(PastaMotor); ApagarPasta(CacheDaTela);
                if (apagarLogin) ApagarLogin();
            });
            long livre = Math.Max(0, antes - await Task.Run(LiberaNuvem));
            Log.Info("Sincronizações: desligadas, liberou " + Texto(livre) + (apagarLogin ? ", login deste PC apagado" : ""));
            return livre;
        }

        /// <summary>Login da nuvem e identificação deste PC. A pasta game-backups (cópias de saves) fica sempre.</summary>
        static void ApagarLogin()
        {
            if (PastaDados is not { } d) return;
            ApagarPasta(Path.Combine(d, "google-token"));
            foreach (var f in new[] { "sync-source.json", "local-sync-log.log", "ludusavi-cached-scan.json", "ludusavi-last-etag.json", "ludusavi-manifest.json" })
                try { File.Delete(Path.Combine(d, f)); } catch (Exception ex) { Log.Warn("Apagar login: " + ex.Message); }
        }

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
