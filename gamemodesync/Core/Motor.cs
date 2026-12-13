// ======================================================================================================
//  ARQUIVO: GameModeSync/Core/Motor.cs
//  O MOTOR do GameModeSync. Escrito do zero (nada copiado do EmuSync). Plano completo: docs/MOTOR-PROPRIO.md.
//
//  DECISÃO DE TRÊS LADOS (Decidir): compara a pasta deste aparelho, a versão atual da nuvem e a "base" (o que este
//  aparelho enviou ou baixou da última vez). Só um lado mudou -> envia ou baixa. Os dois mudaram -> CONFLITO (pergunta).
//  "Mudou" = SHA-256 diferente, não data: abrir e fechar o emulador sem jogar não gera envio.
//
//  REGRAS DOS SAVES (regra de ouro 4 do CLAUDE.md):
//   1. Nunca envia pasta vazia; nunca envia arquivos em branco por cima de save com conteúdo (só se ele escolher).
//   2. Antes de baixar por cima: cópia da pasta inteira em <dados>\backups (10 por jogo; as de conflito nunca saem).
//   3. Baixa numa pasta temporária, confere tamanho e SHA-256 de cada arquivo e só então troca.
//   4. Emulador aberto (JogoLocal.Processos) = não troca o save.
//   5. Arquivo que só existe neste aparelho NUNCA é apagado ao baixar.
//   6. Conflito sempre pergunta, até no automático.
//   7. Dois aparelhos ao mesmo tempo: o jogo.json só é gravado se ninguém mudou desde a leitura (etiqueta).
//   8. Pastas perigosas (C:\, pasta do usuário...) são recusadas (Pastas.Proibida).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GameModeSync
{
    public enum Situacao { EmDia, Enviar, Baixar, Conflito, PastaVazia, SemSave, SemPasta, NaoLigado, Erro }
    public enum Escolha { Auto, FicarComEste, FicarComNuvem, GuardarOsDois }

    public sealed class EstadoJogo
    {
        public string Id { get; init; }
        public string Nome { get; init; }
        public JogoNuvem Nuvem { get; init; }
        /// <summary>null = este jogo não está ligado a nenhuma pasta deste aparelho.</summary>
        public JogoLocal Local { get; init; }
        public Retrato Retrato { get; init; }
        public Situacao Situacao { get; init; }
        public string Detalhe { get; init; }
    }

    public sealed record Resultado(bool Ok, string Mensagem);

    public sealed class Motor
    {
        public const int VersoesGuardadas = 10;
        public const int BackupsPorJogo = 10;

        public Ambiente Ambiente { get; }
        public IProvedor Provedor { get; }
        Registro Reg => Ambiente.Registro;
        string EsteAparelho => Ambiente.Estado.Aparelho;

        public Motor(Ambiente ambiente, IProvedor provedor)
        {
            Ambiente = ambiente;
            Provedor = provedor;
        }

        static string CJogo(string id) => $"jogos/{id}/jogo.json";

        // =============================== LER ===============================
        public async Task AnunciarAparelhoAsync()
        {
            var e = Ambiente.Estado;
            var info = new AparelhoInfo
            {
                Id = e.Aparelho, Nome = e.NomeAparelho, Programa = Ambiente.Programa, VistoUtc = DateTime.UtcNow,
                Sistema = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsAndroid() ? "Android" : OperatingSystem.IsLinux() ? "Linux" : "Outro",
            };
            await Provedor.GravarAsync($"aparelhos/{e.Aparelho}.json", Json.Bytes(info), null);
        }

        public async Task<List<AparelhoInfo>> AparelhosAsync()
        {
            var r = new List<AparelhoInfo>();
            foreach (var n in await Provedor.ListarAsync("aparelhos"))
            {
                if (!n.EndsWith(".json")) continue;
                try { var l = await Provedor.LerAsync("aparelhos/" + n); if (l != null) r.Add(Json.Ler<AparelhoInfo>(l.Dados)); } catch { }
            }
            return r;
        }

        async Task<(JogoNuvem jogo, string etiqueta)> LerJogoAsync(string id)
        {
            var l = await Provedor.LerAsync(CJogo(id));
            if (l == null) return (null, null);
            var j = Json.Ler<JogoNuvem>(l.Dados);
            j.Anteriores ??= new();
            return (j, l.Etiqueta);
        }

        public async Task<List<JogoNuvem>> JogosDaNuvemAsync()
        {
            var r = new List<JogoNuvem>();
            foreach (var id in await Provedor.ListarAsync("jogos"))
            {
                try { var (j, _) = await LerJogoAsync(id); if (j != null) r.Add(j); }
                catch (Exception ex) { Reg.Erro(L.F("Não consegui ler o jogo {0} da nuvem ({1})", id, ex.Message)); }
            }
            r.Sort((a, b) => string.Compare(a.Nome, b.Nome, StringComparison.CurrentCultureIgnoreCase));
            return r;
        }

        /// <summary>As pastas deste jogo nos outros aparelhos (só para mostrar).</summary>
        public async Task<List<LocalAparelho>> LocaisAsync(string id)
        {
            var r = new List<LocalAparelho>();
            foreach (var n in await Provedor.ListarAsync($"jogos/{id}/locais"))
            {
                try { var l = await Provedor.LerAsync($"jogos/{id}/locais/{n}"); if (l != null) r.Add(Json.Ler<LocalAparelho>(l.Dados)); } catch { }
            }
            return r;
        }

        /// <summary>Todos os jogos da nuvem, com a situação neste aparelho. Só lê: não muda nada.</summary>
        public async Task<List<EstadoJogo>> VerTodosAsync()
        {
            var nuvem = await JogosDaNuvemAsync();
            return await Task.Run(() =>
            {
                var r = nuvem.Select(n => Avaliar(n, Ambiente.Jogo(n.Id))).ToList();
                foreach (var l in Ambiente.Estado.Jogos.ToList())
                    if (!nuvem.Any(n => n.Id == l.Id))
                        r.Add(new EstadoJogo { Id = l.Id, Nome = L.T("(jogo que não está mais na nuvem)"), Local = l, Situacao = Situacao.Erro,
                            Detalhe = L.F("Este jogo sumiu da nuvem. A pasta deste aparelho não foi mexida: {0}", l.Pasta) });
                return r;
            });
        }

        public EstadoJogo Avaliar(JogoNuvem n, JogoLocal l)
        {
            if (l == null) return new EstadoJogo { Id = n.Id, Nome = n.Nome, Nuvem = n, Situacao = Situacao.NaoLigado, Detalhe = L.T("Não está ligado a nenhuma pasta deste aparelho.") };
            var r = Pastas.Olhar(l.Pasta);
            var (s, d) = Decidir(l, r, n);
            return new EstadoJogo { Id = n.Id, Nome = n.Nome, Nuvem = n, Local = l, Retrato = r, Situacao = s, Detalhe = d };
        }

        public static (Situacao, string) Decidir(JogoLocal l, Retrato r, JogoNuvem n)
        {
            if (r.Erro != null) return (Directory.Exists(l.Pasta) ? Situacao.Erro : Situacao.SemPasta, r.Erro);
            var atual = n.Atual;
            if (atual == null)
                return r.TemSave ? (Situacao.Enviar, L.T("A nuvem ainda não tem save deste jogo."))
                                 : (Situacao.SemSave, r.Vazia ? L.T("Ainda não há save nem aqui nem na nuvem.") : L.T("A pasta só tem arquivos em branco: nada para enviar."));
            if (Pastas.Iguais(r.Arquivos, atual.Arquivos)) return (Situacao.EmDia, L.T("Igual à nuvem."));

            if (l.BaseNumero == null)   // primeira vez neste aparelho
            {
                if (!r.TemSave) return (Situacao.Baixar, L.T("Este aparelho ainda não tem save: vai baixar o da nuvem."));
                if (atual.EmBranco) return (Situacao.Enviar, L.T("A nuvem só tem arquivos em branco: vai enviar o deste aparelho."));
                return (Situacao.Conflito, L.T("Este aparelho e a nuvem têm saves DIFERENTES deste jogo. Escolha qual fica."));
            }

            bool localMudou = !Pastas.Iguais(r.Arquivos, l.BaseArquivos);
            bool nuvemMudou = atual.Numero != l.BaseNumero;
            if (localMudou && !r.TemSave && !atual.EmBranco)
                return (Situacao.PastaVazia, (r.Vazia ? L.T("A pasta deste aparelho ficou VAZIA, mas a nuvem tem save. Não vou enviar. Para trazer o da nuvem, use \"Ficar com o da nuvem\".") : L.T("Os arquivos deste aparelho ficaram EM BRANCO, mas a nuvem tem save. Não vou enviar. Para trazer o da nuvem, use \"Ficar com o da nuvem\"."))
                    );
            if (!localMudou && !nuvemMudou) return (Situacao.EmDia, L.T("Em dia."));
            if (localMudou && !nuvemMudou) return (Situacao.Enviar, L.T("O save deste aparelho mudou."));
            if (!localMudou) return (Situacao.Baixar, L.F("Tem save mais novo na nuvem (de {0}).", atual.NomeAparelho));
            return (Situacao.Conflito, L.F("O save mudou AQUI e também na nuvem (em {0}). Escolha qual fica.", atual.NomeAparelho));
        }

        // =============================== CADASTRO ===============================
        string ConferirPasta(string pasta, string idIgnorar)
        {
            var p = Pastas.Proibida(pasta);
            if (p != null) return p;
            if (!Directory.Exists(pasta)) return L.T("A pasta não existe.");
            var cheia = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pasta));
            foreach (var j in Ambiente.Estado.Jogos)
            {
                if (j.Id == idIgnorar) continue;
                var outra = Path.TrimEndingDirectorySeparator(Path.GetFullPath(j.Pasta));
                if (cheia.Equals(outra, StringComparison.OrdinalIgnoreCase) ||
                    cheia.StartsWith(outra + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    outra.StartsWith(cheia + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return L.F("Essa pasta (ou uma dentro dela) já é de outro jogo deste aparelho: {0}", j.Pasta);
            }
            return null;
        }

        /// <summary>Um cadastro por vez: dois cliques seguidos não criam o mesmo jogo duas vezes (conferir + gravar juntos).</summary>
        readonly SemaphoreSlim _cadastro = new(1, 1);

        /// <summary>Cria um jogo novo na nuvem com a pasta deste aparelho. Devolve (id, null) ou (null, erro). Não envia: chame SincronizarAsync.</summary>
        public async Task<(string id, string erro)> CriarJogoAsync(string nome, string pasta, IEnumerable<string> processos = null)
        {
            nome = (nome ?? "").Trim();
            if (nome.Length == 0) return (null, L.T("Dê um nome ao jogo."));
            await _cadastro.WaitAsync();
            try
            {
                var e = ConferirPasta(pasta, null);
                if (e != null) return (null, e);
                var id = Guid.NewGuid().ToString("N").Substring(0, 12);
                var j = new JogoNuvem { Id = id, Nome = nome, Automatico = true, CriadoUtc = DateTime.UtcNow };
                await Provedor.GravarAsync(CJogo(id), Json.Bytes(j), "");
                await LigarLocalAsync(id, pasta, processos);
                Reg.Info(L.F("Jogo criado: \"{0}\" com a pasta {1}", nome, pasta));
                return (id, null);
            }
            finally { _cadastro.Release(); }
        }

        /// <summary>Liga um jogo que já está na nuvem a uma pasta deste aparelho. Não mexe em nada: chame SincronizarAsync.</summary>
        public async Task<string> LigarAsync(string id, string pasta, IEnumerable<string> processos = null)
        {
            var (j, _) = await LerJogoAsync(id);
            if (j == null) return L.T("Esse jogo não existe na nuvem.");
            await _cadastro.WaitAsync();
            try
            {
                var e = ConferirPasta(pasta, id);
                if (e != null) return e;
                await LigarLocalAsync(id, pasta, processos);
            }
            finally { _cadastro.Release(); }
            Reg.Info(L.F("\"{0}\" ligado à pasta {1}", j.Nome, pasta));
            return null;
        }

        /// <summary>
        /// Tira o jogo da NUVEM (para todos os aparelhos): a pasta dele vai para a lixeira da nuvem (no Google Drive, recuperável
        /// por 30 dias). Os saves das pastas dos aparelhos NUNCA são apagados. Este aparelho solta o jogo; os outros passam a ver
        /// "sumiu da nuvem" e podem soltar também. null = deu certo.
        /// </summary>
        public async Task<string> ExcluirDaNuvemAsync(string id)
        {
            using var trava = await Task.Run(() => Ambiente.PegarTrava(TimeSpan.FromSeconds(30)));
            if (trava == null) return L.T("Uma sincronização está rodando. Tente de novo daqui a pouco.");
            var (j, _) = await LerJogoAsync(id);
            try { await Provedor.ApagarPastaAsync($"jogos/{id}"); }
            catch (Exception ex) { return L.F("Não consegui tirar da nuvem: {0}", ex.Message); }
            Ambiente.Mudar(s => s.Jogos.RemoveAll(x => x.Id == id));
            Reg.Info(L.F("\"{0}\" excluído da nuvem (foi para a lixeira; os saves dos aparelhos não foram mexidos)", j?.Nome ?? id));
            return null;
        }

        async Task LigarLocalAsync(string id, string pasta, IEnumerable<string> processos)
        {
            var cheia = Path.GetFullPath(pasta);
            Ambiente.Mudar(s =>
            {
                s.Jogos.RemoveAll(x => x.Id == id);
                s.Jogos.Add(new JogoLocal { Id = id, Pasta = cheia, Processos = processos?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList() ?? new() });
            });
            var la = new LocalAparelho { Aparelho = EsteAparelho, NomeAparelho = Ambiente.Estado.NomeAparelho, Pasta = cheia, VistoUtc = DateTime.UtcNow };
            try { await Provedor.GravarAsync($"jogos/{id}/locais/{EsteAparelho}.json", Json.Bytes(la), null); } catch (Exception ex) { Reg.Erro(L.F("Não consegui anotar a pasta na nuvem: {0}", ex.Message)); }
        }

        /// <summary>Solta o jogo DESTE aparelho. Não apaga nada: nem a pasta, nem a nuvem.</summary>
        public async Task DesligarAsync(string id)
        {
            Ambiente.Mudar(s => s.Jogos.RemoveAll(x => x.Id == id));
            try { await Provedor.ApagarAsync($"jogos/{id}/locais/{EsteAparelho}.json"); } catch { }
            Reg.Info(L.F("Jogo {0} desligado deste aparelho (nada foi apagado)", id));
        }

        public void TrocarProcessos(string id, IEnumerable<string> processos) =>
            Ambiente.Mudar(s => { var j = s.Jogos.FirstOrDefault(x => x.Id == id); if (j != null) j.Processos = processos.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList(); });

        /// <summary>Muda nome e/ou automático (vale para todos os aparelhos). null = deu certo.</summary>
        public async Task<string> AlterarAsync(string id, string nome = null, bool? automatico = null)
        {
            for (int tentativa = 0; tentativa < 3; tentativa++)
            {
                var (j, et) = await LerJogoAsync(id);
                if (j == null) return L.T("Esse jogo não existe na nuvem.");
                if (!string.IsNullOrWhiteSpace(nome)) j.Nome = nome.Trim();
                if (automatico != null) j.Automatico = automatico.Value;
                try { await Provedor.GravarAsync(CJogo(id), Json.Bytes(j), et); return null; }
                catch (ConflitoNaNuvemException) { await Task.Delay(300); }
            }
            return L.T("Outro aparelho está mexendo neste jogo agora. Tente de novo.");
        }

        // =============================== SINCRONIZAR ===============================
        /// <summary>Última vez que um jogo NÃO sincronizou (id -> motivo). Some quando ele sincroniza. A tela mostra ✖.</summary>
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _falhas = new();
        public string FalhaDe(string id) => id != null && _falhas.TryGetValue(id, out var m) ? m : null;

        public async Task<Resultado> SincronizarAsync(string id, Escolha escolha = Escolha.Auto, CancellationToken ct = default)
        {
            var r = await SincronizarUmAsync(id, escolha, ct);
            if (r.Ok) _falhas.TryRemove(id, out _); else _falhas[id] = r.Mensagem;
            return r;
        }

        async Task<Resultado> SincronizarUmAsync(string id, Escolha escolha, CancellationToken ct)
        {
            using var trava = await Task.Run(() => Ambiente.PegarTrava(TimeSpan.FromSeconds(30)));
            if (trava == null) return new(false, L.T("Outra sincronização está rodando (aqui ou no GameModeHub). Tente de novo daqui a pouco."));
            var l = Ambiente.Jogo(id);
            if (l == null) return new(false, L.T("Este jogo não está ligado a uma pasta deste aparelho."));
            JogoNuvem n; string et;
            try { (n, et) = await LerJogoAsync(id); }
            catch (Exception ex) { return Falha(null, L.F("Não consegui ler a nuvem: {0}", ex.Message)); }
            if (n == null) return new(false, L.T("Este jogo não existe mais na nuvem. A pasta deste aparelho não foi mexida."));
            try
            {
                var r = await Task.Run(() => Pastas.Olhar(l.Pasta), ct);
                if (r.Erro != null) return Falha(n, r.Erro);
                var (sit, det) = Decidir(l, r, n);
                switch (escolha)
                {
                    case Escolha.FicarComEste:
                        if (r.Vazia) return Falha(n, L.T("A pasta deste aparelho está vazia: não há o que enviar."));
                        return await EnviarAsync(l, n, et, true, ct);
                    case Escolha.FicarComNuvem:
                    case Escolha.GuardarOsDois:
                        if (n.Atual == null) return Falha(n, L.T("A nuvem ainda não tem save deste jogo."));
                        return await BaixarAsync(l, n, n.Atual, escolha == Escolha.GuardarOsDois ? "conflito" : "antes-de-baixar", true, null, ct);
                }
                switch (sit)
                {
                    case Situacao.EmDia:
                        if (n.Atual != null && (l.BaseNumero != n.Atual.Numero || !Pastas.Iguais(l.BaseArquivos, r.Arquivos)))
                            GravarBase(l.Id, n.Atual.Numero, r.Arquivos);
                        return new(true, L.T("Em dia."));
                    case Situacao.Enviar: return await EnviarAsync(l, n, et, false, ct);
                    case Situacao.Baixar: return await BaixarAsync(l, n, n.Atual, "antes-de-baixar", false, null, ct);
                    case Situacao.Conflito: Reg.Erro(L.F("\"{0}\": conflito, esperando você escolher", n.Nome)); return new(false, det);
                    default: return Falha(n, det);
                }
            }
            catch (OperationCanceledException) { return new(false, L.T("Cancelado.")); }
            catch (Exception ex) { return Falha(n, L.F("Erro: {0}", ex.Message)); }
        }

        Resultado Falha(JogoNuvem n, string msg)
        {
            Reg.Erro((n != null ? $"\"{n.Nome}\": " : "") + msg);
            return new(false, msg);
        }

        void GravarBase(string id, int numero, List<ArquivoInfo> arquivos) =>
            Ambiente.Mudar(s =>
            {
                var j = s.Jogos.FirstOrDefault(x => x.Id == id);
                if (j == null) return;
                j.BaseNumero = numero; j.BaseArquivos = arquivos; j.UltimaSyncUtc = DateTime.UtcNow;
            });

        async Task<Resultado> EnviarAsync(JogoLocal l, JogoNuvem n, string et, bool escolhido, CancellationToken ct)
        {
            Directory.CreateDirectory(Ambiente.PastaTemp);
            var zip = Path.Combine(Ambiente.PastaTemp, Guid.NewGuid().ToString("N") + ".zip");
            string nomeZip = null; bool gravou = false;
            try
            {
                var (arquivos, bytes, branco) = await Task.Run(() => CriarZip(l.Pasta, zip), ct);
                if (arquivos.Count == 0) return Falha(n, L.T("A pasta está vazia: não há o que enviar."));
                if (branco && n.Atual != null && !n.Atual.EmBranco && !escolhido)
                    return Falha(n, L.T("RECUSEI enviar: os arquivos deste aparelho estão em branco e a nuvem tem save com conteúdo."));
                int num = (n.Atual?.Numero ?? 0) + 1;
                nomeZip = $"v{num:D6}-{EsteAparelho.Substring(0, 6)}.zip";
                await Provedor.EnviarArquivoAsync($"jogos/{n.Id}/{nomeZip}", zip, ct);

                var removidas = new List<Versao>();
                if (n.Atual != null) n.Anteriores.Insert(0, n.Atual);
                while (n.Anteriores.Count > VersoesGuardadas - 1) { removidas.Add(n.Anteriores[^1]); n.Anteriores.RemoveAt(n.Anteriores.Count - 1); }
                n.Atual = new Versao
                {
                    Numero = num, Aparelho = EsteAparelho, NomeAparelho = Ambiente.Estado.NomeAparelho, QuandoUtc = DateTime.UtcNow,
                    Zip = nomeZip, Bytes = bytes, EmBranco = branco, Arquivos = arquivos,
                };
                try { await Provedor.GravarAsync(CJogo(n.Id), Json.Bytes(n), et, ct); gravou = true; }
                catch (ConflitoNaNuvemException) { return Falha(n, L.T("Outro aparelho enviou este jogo ao mesmo tempo. Nada foi perdido: sincronize de novo para ver quem ficou.")); }

                GravarBase(l.Id, num, arquivos);
                foreach (var v in removidas) { try { await Provedor.ApagarAsync($"jogos/{n.Id}/{v.Zip}"); } catch { } }
                Reg.Info(L.F("\"{0}\": enviado (versão {1}, {2} arquivo(s), {3})", n.Nome, num, arquivos.Count, Pastas.Tamanho(bytes)));
                return new(true, L.F("Enviado para a nuvem (versão {0}).", num));
            }
            finally
            {
                try { File.Delete(zip); } catch { }
                if (!gravou && nomeZip != null) { try { await Provedor.ApagarAsync($"jogos/{n.Id}/{nomeZip}"); } catch { } }
            }
        }

        /// <summary>Monta o zip lendo cada arquivo UMA vez (o hash do manifesto é do que foi para o zip).</summary>
        static (List<ArquivoInfo> arquivos, long bytes, bool branco) CriarZip(string pasta, string zip)
        {
            var lista = new List<ArquivoInfo>(); long bytes = 0; bool algumComDado = false;
            var raiz = Path.GetFullPath(pasta);
            var op = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 16, AttributesToSkip = FileAttributes.ReparsePoint };
            using (var fs = new FileStream(zip, FileMode.Create, FileAccess.ReadWrite))
            using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var arq in Directory.EnumerateFiles(raiz, "*", op))
                {
                    var rel = Path.GetRelativePath(raiz, arq).Replace('\\', '/');
                    if (Pastas.Ignorado(rel)) continue;
                    if (lista.Count >= Pastas.MaxArquivos) throw new IOException(L.T("Arquivos demais na pasta."));
                    var e = z.CreateEntry(rel, CompressionLevel.Optimal);
                    e.LastWriteTime = File.GetLastWriteTime(arq);
                    using var de = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    long tam = de.Length;
                    string sha; bool branco;
                    using (var para = e.Open()) (sha, branco) = Pastas.Hash(de, tam, para);
                    if (!branco) algumComDado = true;
                    bytes += tam;
                    if (bytes > Pastas.MaxBytes) throw new IOException(L.T("A pasta passa de 4 GB."));
                    lista.Add(new ArquivoInfo { Caminho = rel, Tamanho = tam, Sha256 = sha });
                }
            }
            lista.Sort((a, b) => string.CompareOrdinal(a.Caminho.ToLowerInvariant(), b.Caminho.ToLowerInvariant()));
            return (lista, bytes, lista.Count > 0 && !algumComDado);
        }

        /// <summary>
        /// Traz a versão v para a pasta deste aparelho. baseDepois: qual versão fica como "base" (null = a própria v com
        /// os arquivos que ficaram na pasta). Arquivos que só existem aqui ficam (regra 5).
        /// </summary>
        async Task<Resultado> BaixarAsync(JogoLocal l, JogoNuvem n, Versao v, string motivo, bool escolhido, Versao baseDepois, CancellationToken ct)
        {
            var aberto = EmuladorAberto(l);
            if (aberto != null) return Falha(n, L.F("Feche o {0} antes: com ele aberto o save seria sobrescrito quando ele fechar.", aberto));
            var temp = Path.Combine(Ambiente.PastaTemp, Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(temp);
                var zip = Path.Combine(temp, "v.zip");
                var ext = Path.Combine(temp, "x");
                await Provedor.BaixarArquivoAsync($"jogos/{n.Id}/{v.Zip}", zip, ct);
                var erroZip = await Task.Run(() => ExtrairConferindo(zip, ext, v), ct);
                if (erroZip != null) return Falha(n, L.F("RECUSEI baixar: {0} O save deste aparelho não foi mexido.", erroZip));

                var r = await Task.Run(() => Pastas.Olhar(l.Pasta), ct);
                if (r.Erro != null) return Falha(n, r.Erro);
                if (v.EmBranco && r.TemSave && !escolhido)
                    return Falha(n, L.T("RECUSEI baixar: a nuvem só tem arquivos em branco e este aparelho tem save com conteúdo."));

                string copia = null;
                if (r.Arquivos.Count > 0) copia = await Task.Run(() => Backup(l, n.Nome, motivo), ct);

                await Task.Run(() =>
                {
                    foreach (var a in v.Arquivos)
                    {
                        var de = Pastas.Dentro(ext, a.Caminho);
                        var para = Pastas.Dentro(l.Pasta, a.Caminho);
                        Directory.CreateDirectory(Path.GetDirectoryName(para));
                        var tmp = para + ".gms-tmp";
                        File.Copy(de, tmp, true);
                        File.SetLastWriteTimeUtc(tmp, File.GetLastWriteTimeUtc(de));
                        File.Move(tmp, para, true);
                    }
                }, ct);

                var depois = await Task.Run(() => Pastas.Olhar(l.Pasta), ct);
                if (baseDepois != null) GravarBase(l.Id, baseDepois.Numero, baseDepois.Arquivos);
                else GravarBase(l.Id, v.Numero, depois.Arquivos);
                Reg.Info(L.F("\"{0}\": baixada a versão {1} (de {2})", n.Nome, v.Numero, v.NomeAparelho) + (copia != null ? L.F("; cópia do save anterior em {0}", copia) : ""));
                return new(true, L.F("Baixado da nuvem (versão {0}, de {1}).", v.Numero, v.NomeAparelho) + (copia != null ? " " + L.T("O save anterior foi guardado.") : ""));
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
        }

        /// <summary>Extrai o zip conferindo que bate com o manifesto (mesmos arquivos, tamanho e SHA-256). null = tudo certo.</summary>
        static string ExtrairConferindo(string zip, string destino, Versao v)
        {
            var esperado = v.Arquivos.ToDictionary(a => a.Caminho, StringComparer.OrdinalIgnoreCase);
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var z = ZipFile.OpenRead(zip);
                foreach (var e in z.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    if (!esperado.TryGetValue(e.FullName, out var a)) return L.F("a cópia da nuvem tem um arquivo que não está na lista ({0}).", e.FullName);
                    var alvo = Pastas.Dentro(destino, e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                    string sha;
                    using (var de = e.Open())
                    using (var para = new FileStream(alvo, FileMode.Create, FileAccess.Write))
                        (sha, _) = Pastas.Hash(de, e.Length, para);
                    if (sha != a.Sha256 || new FileInfo(alvo).Length != a.Tamanho) return L.F("a cópia da nuvem está estragada ({0}).", e.FullName);
                    File.SetLastWriteTime(alvo, e.LastWriteTime.DateTime);
                    vistos.Add(e.FullName);
                }
            }
            catch (InvalidDataException ex) { return L.F("a cópia da nuvem está estragada ({0}).", ex.Message); }
            var falta = esperado.Keys.FirstOrDefault(k => !vistos.Contains(k));
            return falta != null ? L.F("falta um arquivo na cópia da nuvem ({0}).", falta) : null;
        }

        /// <summary>Volta o jogo para uma versão antiga: baixa ela (com cópia do atual) e envia como versão nova para todos.</summary>
        public async Task<Resultado> RestaurarAsync(string id, int numero, CancellationToken ct = default)
        {
            using var trava = await Task.Run(() => Ambiente.PegarTrava(TimeSpan.FromSeconds(30)));
            if (trava == null) return new(false, L.T("Outra sincronização está rodando. Tente de novo daqui a pouco."));
            var l = Ambiente.Jogo(id);
            if (l == null) return new(false, L.T("Este jogo não está ligado a uma pasta deste aparelho."));
            var (n, et) = await LerJogoAsync(id);
            if (n?.Atual == null) return new(false, L.T("A nuvem não tem save deste jogo."));
            if (n.Atual.Numero == numero) return await BaixarAsync(l, n, n.Atual, "antes-de-voltar", true, null, ct);
            var v = n.Anteriores.FirstOrDefault(x => x.Numero == numero);
            if (v == null) return new(false, L.T("Essa versão não existe mais."));
            var b = await BaixarAsync(l, n, v, "antes-de-voltar", true, n.Atual, ct);
            if (!b.Ok) return b;
            var e = await EnviarAsync(l, n, et, true, ct);
            return e.Ok ? new(true, L.F("Voltou para a versão {0}; ela foi enviada como versão nova para todos os aparelhos.", numero)) : e;
        }

        /// <summary>Roda o automático uma vez: envia/baixa os jogos com "automático" ligado. Conflitos ficam esperando. Devolve quantos mexeu.</summary>
        public async Task<int> CicloAutomaticoAsync(CancellationToken ct = default)
        {
            if (!Ambiente.Estado.AutomaticoLigado) return 0;
            int feitos = 0;
            foreach (var l in Ambiente.Estado.Jogos.ToList())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var (n, _) = await LerJogoAsync(l.Id);
                    if (n == null || !n.Automatico) continue;
                    var e = await Task.Run(() => Avaliar(n, l), ct);
                    if (e.Situacao == Situacao.Baixar && EmuladorAberto(l) != null) continue;   // espera fechar
                    if (e.Situacao is Situacao.Enviar or Situacao.Baixar)
                    {
                        var r = await SincronizarAsync(l.Id, Escolha.Auto, ct);
                        if (r.Ok) feitos++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException) { Reg.Erro(L.F("Automático: {0}", ex.Message)); }
            }
            return feitos;
        }

        // =============================== AJUDANTES ===============================
        public static string EmuladorAberto(JogoLocal l)
        {
            foreach (var p in l.Processos ?? new())
            {
                var nome = p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p;
                try { var ps = Process.GetProcessesByName(nome); bool tem = ps.Length > 0; foreach (var x in ps) x.Dispose(); if (tem) return nome; } catch { }
            }
            return null;
        }

        /// <summary>Copia a pasta inteira para backups\<jogo>\<data>-<motivo>. Mantém as 10 mais novas (as de conflito ficam sempre).</summary>
        string Backup(JogoLocal l, string nome, string motivo)
        {
            var seguro = new string((nome ?? "jogo").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim();
            if (seguro.Length > 40) seguro = seguro[..40];
            var pastaJogo = Path.Combine(Ambiente.PastaBackups, seguro + "-" + l.Id[..6]);
            var destino = Path.Combine(pastaJogo, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "-" + motivo);
            if (Directory.Exists(destino)) destino += "-" + Guid.NewGuid().ToString("N")[..4];
            Pastas.Copiar(l.Pasta, destino);
            var velhas = Directory.GetDirectories(pastaJogo).Where(d => !d.EndsWith("-conflito")).OrderByDescending(d => d, StringComparer.Ordinal).Skip(CopiasDe(l));
            foreach (var d in velhas) { try { Directory.Delete(d, true); } catch { } }
            return destino;
        }

        /// <summary>Quantas cópias guardar deste jogo: a dele, senão a do aparelho (sempre de 1 a 50).</summary>
        public int CopiasDe(JogoLocal l) => Math.Clamp(l?.Copias ?? Ambiente.Estado.CopiasPorJogo, 1, 50);

        /// <summary>Muda quantas cópias guardar só deste jogo (null = volta ao padrão do aparelho).</summary>
        public void TrocarCopias(string id, int? copias) =>
            Ambiente.Mudar(s => { var j = s.Jogos.FirstOrDefault(x => x.Id == id); if (j != null) j.Copias = copias is { } c ? Math.Clamp(c, 1, 50) : null; });

        public string PastaDeBackups(string id) =>
            Directory.Exists(Ambiente.PastaBackups) ? Directory.GetDirectories(Ambiente.PastaBackups).FirstOrDefault(d => d.EndsWith("-" + id[..6])) : null;
    }
}
