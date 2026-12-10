// ======================================================================================================
//  ARQUIVO: Server/RetroArchDav.cs
//  Servidor WebDAV mínimo para a "Sincronização na nuvem" (Cloud Sync) do RetroArch (3.4.30, só na edição Padrão).
//  Fica dentro do ControlServer, na mesma porta, no caminho /retroarch/ (assim não precisa de outra regra no firewall).
//  O ControlServer entrega a conexão para cá logo depois de ler o cabeçalho; o corpo (PUT) é lido aqui, direto para o disco.
//
//  O que o RetroArch usa (network/cloud_sync/webdav.c): OPTIONS (testa o servidor; precisa do cabeçalho "DAV"), GET (404 = não
//  existe), PUT, MKCOL (405 = a pasta já existe), COPY/MOVE para "deleted/<arquivo>-aammdd-hhmmss" (cópia antes de trocar ou
//  apagar) e DELETE. Login: Basic enviado de cara (versões novas) ou Digest MD5 depois de um 401 (versões antigas e as novas
//  quando o Basic falha). PROPFIND também responde (Depth 0/1), para testar pelo PC com outros programas.
//
//  Segurança: só rede local (o ControlServer já derruba o resto), usuário e senha, bloqueio depois de muitas senhas erradas,
//  pedidos de navegador (Origin) recusados, caminhos com ".." recusados, cópia de segurança antes de trocar/apagar e recusa
//  de save em branco por cima de save com conteúdo (regras em Services/RetroArchNuvemService.cs).
// ======================================================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameModeHub.Core;
using GameModeHub.Services;

namespace GameModeHub.Server
{
    internal static class RetroArchDav
    {
        private const string Realm = "GameModeHub RetroArch";
        private const long LimiteArquivo = 512L * 1024 * 1024;
        private static readonly byte[] SegredoNonce = RandomNumberGenerator.GetBytes(32);
        private static SemaphoreSlim Escrita => RetroArchNuvemService.Trava;
        private static readonly char[] Proibidos = Path.GetInvalidFileNameChars().Concat(new[] { ':', '*', '?', '"', '<', '>', '|' }).Distinct().ToArray();

        private static int _falhas; private static DateTime _janelaFalhas = DateTime.UtcNow; private static DateTime _bloqueadoAte = DateTime.MinValue;

        /// <summary>O caminho é do servidor do RetroArch (e ele está ligado)?</summary>
        public static bool Pega(string caminho) =>
            RetroArchNuvemService.Ligado &&
            (caminho.Equals(RetroArchNuvemService.Prefixo, StringComparison.OrdinalIgnoreCase) ||
             caminho.StartsWith(RetroArchNuvemService.Prefixo + "/", StringComparison.OrdinalIgnoreCase));

        /// <summary>Atende um pedido. Devolve true se a conexão pode continuar aberta (keep-alive).</summary>
        public static async Task<bool> Atender(NetworkStream ns, string metodo, string caminho, Dictionary<string, string> cab, List<byte> pend, byte[] buf, IPAddress remoto, CancellationToken ct)
        {
            var leitor = new Leitor(ns, pend, buf, ct);
            bool temCorpo = TemCorpo(cab);
            bool fecharPedido = cab.TryGetValue("Connection", out var con) && con.Contains("close", StringComparison.OrdinalIgnoreCase);
            // depois de uma resposta de erro, se o corpo não foi lido, a conexão precisa fechar
            async Task<bool> Fim(int status, string texto = null, Dictionary<string, string> extra = null)
            {
                bool manter = !fecharPedido && !temCorpo;
                await Responder(ns, status, extra, texto == null ? null : Encoding.UTF8.GetBytes(texto), "text/plain; charset=utf-8", manter, metodo == "HEAD", ct);
                return manter;
            }

            try
            {
                if (cab.ContainsKey("Origin")) return await Fim(403, "origem bloqueada");

                // ---- login ----
                if (DateTime.UtcNow < _bloqueadoAte) return await Fim(429, "muitas senhas erradas; espere alguns minutos");
                if (!Autorizado(metodo, cab))
                {
                    if (cab.ContainsKey("Authorization")) ContarFalha(remoto);
                    var desafio = new Dictionary<string, string>
                    {
                        ["WWW-Authenticate"] = $"Digest realm=\"{Realm}\", qop=\"auth\", algorithm=MD5, nonce=\"{NovoNonce()}\", opaque=\"gmh\"",
                        ["WWW-Authenticate#2"] = $"Basic realm=\"{Realm}\", charset=\"UTF-8\""
                    };
                    return await Fim(401, "usuário ou senha errados", desafio);
                }
                RetroArchNuvemService.Contato(remoto.ToString());

                // ---- caminho ----
                var raiz = Path.GetFullPath(RetroArchNuvemService.Pasta);
                Directory.CreateDirectory(raiz);
                if (!Mapear(raiz, caminho, out var rel, out var local)) return await Fim(400, "caminho inválido");
                // arquivos da Steam e afins: o RetroArch não troca nem apaga
                if ((metodo is "PUT" or "DELETE" or "MOVE" or "COPY") && RetroArchNuvemService.Ignorado(Path.GetFileName(local)))
                    return await Fim(403, "arquivo protegido");

                switch (metodo)
                {
                    case "OPTIONS":
                        return await Fim(200, null, new Dictionary<string, string>
                        {
                            ["DAV"] = "1",
                            ["Allow"] = "OPTIONS, GET, HEAD, PUT, DELETE, MKCOL, COPY, MOVE, PROPFIND",
                            ["MS-Author-Via"] = "DAV"
                        });

                    case "GET":
                    case "HEAD":
                        if (rel.Equals("manifest.server", StringComparison.OrdinalIgnoreCase))
                        {
                            // 3.4.31: montado na hora pelos arquivos de verdade (ver RetroArchNuvemService.ManifestoAtual)
                            byte[] m;
                            await Escrita.WaitAsync(ct);
                            try { m = RetroArchNuvemService.ManifestoAtual(); } finally { Escrita.Release(); }
                            if (m == null) return await Fim(500, "pasta de saves indisponível");
                            bool manterM = !fecharPedido && !temCorpo;
                            await Responder(ns, 200, null, m, "application/json", manterM, metodo == "HEAD", ct);
                            return manterM;
                        }
                        if (!File.Exists(local)) return await Fim(Directory.Exists(local) ? 405 : 404, "não existe");
                        {
                            bool manter = !fecharPedido && !temCorpo;
                            using var fs = new FileStream(local, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                            await Responder(ns, 200, new Dictionary<string, string> { ["Last-Modified"] = File.GetLastWriteTimeUtc(local).ToString("R") },
                                null, "application/octet-stream", manter, metodo == "HEAD", ct, fs);
                            return manter;
                        }

                    case "PUT":
                        return await Put(ns, leitor, cab, rel, local, fecharPedido, ct);

                    case "MKCOL":
                        if (temCorpo) return await Fim(415, "MKCOL sem corpo");
                        if (rel.Length == 0 || Directory.Exists(local) || File.Exists(local)) return await Fim(405, "já existe");
                        if (!Directory.Exists(Path.GetDirectoryName(local))) return await Fim(409, "a pasta de cima não existe");
                        Directory.CreateDirectory(local);
                        return await Fim(201, "criada");

                    case "DELETE":
                        return await Apagar(rel, local, Fim);

                    case "COPY":
                    case "MOVE":
                        return await CopiarOuMover(metodo == "MOVE", cab, raiz, rel, local, Fim);

                    case "PROPFIND":
                        return await Propfind(ns, leitor, cab, raiz, rel, local, fecharPedido, ct);

                    default:
                        return await Fim(405, "método não suportado");
                }
            }
            catch (Exception ex)
            {
                Log.Error("RetroArch WebDAV " + metodo + " " + caminho, ex);
                RetroArchNuvemService.Registrar("Erro ao atender " + metodo + ": " + ex.Message, true);
                try { await Responder(ns, 500, null, Encoding.UTF8.GetBytes("erro interno"), "text/plain", false, false, ct); } catch { }
                return false;
            }
        }

        // ================= PUT =================
        private static async Task<bool> Put(NetworkStream ns, Leitor leitor, Dictionary<string, string> cab, string rel, string local, bool fecharPedido, CancellationToken ct)
        {
            async Task<bool> Erro(int st, string txt, bool corpoLido)
            {
                bool manter = corpoLido && !fecharPedido;
                await Responder(ns, st, null, Encoding.UTF8.GetBytes(txt), "text/plain; charset=utf-8", manter, false, ct);
                return manter;
            }

            if (rel.Length == 0 || Directory.Exists(local)) return await Erro(405, "não dá para gravar numa pasta", false);
            if (!Directory.Exists(Path.GetDirectoryName(local))) return await Erro(409, "a pasta de cima não existe (use MKCOL)", false);
            if (cab.TryGetValue("Content-Length", out var cl) && long.TryParse(cl, out var tam) && tam > LimiteArquivo)
                return await Erro(413, "arquivo grande demais", false);

            if (cab.TryGetValue("Expect", out var exp) && exp.Contains("100-continue", StringComparison.OrdinalIgnoreCase))
            {
                var c = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                await ns.WriteAsync(c, 0, c.Length, ct);
            }

            Directory.CreateDirectory(RetroArchNuvemService.PastaTemp);
            var temp = Path.Combine(RetroArchNuvemService.PastaTemp, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    if (!await leitor.CopiarCorpo(cab, fs, LimiteArquivo)) { RetroArchNuvemService.Registrar("Envio interrompido: " + rel, true); return false; }

                await Escrita.WaitAsync(ct);
                try
                {
                    bool existia = File.Exists(local);
                    if (existia && RetroArchNuvemService.PrecisaProteger(rel) &&
                        RetroArchNuvemService.EmBranco(temp) && !RetroArchNuvemService.EmBranco(local))
                    {
                        RetroArchNuvemService.Registrar("RECUSEI um save em branco por cima de um save com conteúdo: " + rel + " (o seu save continua aqui)", true);
                        return await Erro(409, "recusado: arquivo em branco por cima de um save com conteudo", true);
                    }
                    if (existia && RetroArchNuvemService.Iguais(temp, local))
                        return await Erro(204, "", true);   // igual: nada muda (204 é sucesso)
                    if (existia) RetroArchNuvemService.Backup(local, rel);
                    File.Move(temp, local, true);
                    temp = null;
                    if (RetroArchNuvemService.PrecisaProteger(rel)) RetroArchNuvemService.Registrar((existia ? "Atualizado: " : "Recebido: ") + rel, false);
                    return await Erro(existia ? 204 : 201, "", true);
                }
                finally { Escrita.Release(); }
            }
            finally { if (temp != null) try { File.Delete(temp); } catch { } }
        }

        // ================= DELETE =================
        private static async Task<bool> Apagar(string rel, string local, Func<int, string, Dictionary<string, string>, Task<bool>> fim)
        {
            if (rel.Length == 0) return await fim(403, "a raiz não pode ser apagada", null);
            if (Directory.Exists(local)) return await fim(403, "pastas não são apagadas por aqui", null);
            if (!File.Exists(local)) return await fim(404, "não existe", null);
            await Escrita.WaitAsync();
            try
            {
                RetroArchNuvemService.Backup(local, rel);
                File.Delete(local);
            }
            finally { Escrita.Release(); }
            if (RetroArchNuvemService.PrecisaProteger(rel)) RetroArchNuvemService.Registrar("Apagado (cópia guardada): " + rel, false);
            return await fim(204, null, null);
        }

        // ================= COPY / MOVE =================
        private static async Task<bool> CopiarOuMover(bool mover, Dictionary<string, string> cab, string raiz, string rel, string local,
            Func<int, string, Dictionary<string, string>, Task<bool>> fim)
        {
            if (!cab.TryGetValue("Destination", out var dest) || string.IsNullOrWhiteSpace(dest)) return await fim(400, "falta Destination", null);
            string caminhoDest = dest;
            if (Uri.TryCreate(dest, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https")) caminhoDest = u.AbsolutePath;
            if (!caminhoDest.StartsWith(RetroArchNuvemService.Prefixo + "/", StringComparison.OrdinalIgnoreCase) || !Mapear(raiz, caminhoDest, out var relDest, out var localDest) || relDest.Length == 0)
                return await fim(400, "destino inválido", null);
            if (RetroArchNuvemService.Ignorado(Path.GetFileName(localDest))) return await fim(403, "arquivo protegido", null);
            if (Directory.Exists(local)) return await fim(403, "pastas não são copiadas por aqui", null);
            if (!File.Exists(local)) return await fim(404, "não existe", null);
            if (!Directory.Exists(Path.GetDirectoryName(localDest))) return await fim(409, "a pasta de destino não existe", null);
            if (Directory.Exists(localDest)) return await fim(403, "o destino é uma pasta", null);
            bool sobrescrever = !(cab.TryGetValue("Overwrite", out var ow) && ow.Trim().Equals("F", StringComparison.OrdinalIgnoreCase));
            bool existia = File.Exists(localDest);
            if (existia && !sobrescrever) return await fim(412, "o destino já existe", null);
            if (string.Equals(local, localDest, StringComparison.OrdinalIgnoreCase)) return await fim(403, "origem e destino iguais", null);

            await Escrita.WaitAsync();
            try
            {
                if (existia) RetroArchNuvemService.Backup(localDest, relDest);
                if (mover) { RetroArchNuvemService.Backup(local, rel); File.Move(local, localDest, true); }
                else File.Copy(local, localDest, true);
            }
            finally { Escrita.Release(); }
            return await fim(existia ? 204 : 201, null, null);
        }

        // ================= PROPFIND =================
        private static async Task<bool> Propfind(NetworkStream ns, Leitor leitor, Dictionary<string, string> cab, string raiz, string rel, string local, bool fecharPedido, CancellationToken ct)
        {
            if (TemCorpo(cab))
                using (var lixo = new MemoryStream())
                    if (!await leitor.CopiarCorpo(cab, lixo, 65536)) return false;
            bool ehPasta = Directory.Exists(local);
            if (!ehPasta && !File.Exists(local))
            {
                await Responder(ns, 404, null, null, "text/plain", !fecharPedido, false, ct);
                return !fecharPedido;
            }
            var depth = cab.TryGetValue("Depth", out var d) ? d.Trim() : "1";
            var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<D:multistatus xmlns:D=\"DAV:\">\n");
            void Item(string caminhoRel, FileSystemInfo fi)
            {
                bool pasta = fi is DirectoryInfo;
                var href = RetroArchNuvemService.Prefixo + "/" + string.Join("/", caminhoRel.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString)) + (pasta && caminhoRel.Length > 0 ? "/" : "");
                sb.Append("<D:response><D:href>").Append(WebUtility.HtmlEncode(href)).Append("</D:href><D:propstat><D:prop>");
                sb.Append("<D:displayname>").Append(WebUtility.HtmlEncode(fi.Name)).Append("</D:displayname>");
                sb.Append("<D:getlastmodified>").Append(fi.LastWriteTimeUtc.ToString("R")).Append("</D:getlastmodified>");
                if (pasta) sb.Append("<D:resourcetype><D:collection/></D:resourcetype>");
                else sb.Append("<D:resourcetype/><D:getcontentlength>").Append(((FileInfo)fi).Length).Append("</D:getcontentlength>");
                sb.Append("</D:prop><D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response>\n");
            }
            if (ehPasta)
            {
                var di = new DirectoryInfo(local);
                Item(rel, di);
                if (depth != "0")
                    foreach (var f in di.EnumerateFileSystemInfos().Take(5000))
                        Item(rel.Length == 0 ? f.Name : rel + "/" + f.Name, f);
            }
            else Item(rel, new FileInfo(local));
            sb.Append("</D:multistatus>");
            await Responder(ns, 207, null, Encoding.UTF8.GetBytes(sb.ToString()), "application/xml; charset=utf-8", !fecharPedido, false, ct);
            return !fecharPedido;
        }

        // ================= CAMINHOS =================
        /// <summary>/retroarch/saves/Jogo%20X.srm → "saves/Jogo X.srm" e o arquivo dentro da raiz. Recusa "..", nomes estranhos e o que sair da raiz.</summary>
        private static bool Mapear(string raiz, string caminho, out string rel, out string local)
        {
            rel = ""; local = raiz;
            var resto = caminho.Length > RetroArchNuvemService.Prefixo.Length ? caminho.Substring(RetroArchNuvemService.Prefixo.Length) : "";
            int q = resto.IndexOfAny(new[] { '?', '#' }); if (q >= 0) resto = resto.Substring(0, q);
            var partes = new List<string>();
            foreach (var bruto in resto.Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                string p;
                try { p = Uri.UnescapeDataString(bruto); } catch { return false; }
                if (p == "." || p == ".." || p.Length > 200 || p.IndexOfAny(Proibidos) >= 0 || p.Contains('/') || p.Contains('\\')) return false;
                if (p.EndsWith('.') || p.EndsWith(' ') || p.StartsWith(' ')) return false;   // o Windows cortaria e dois nomes virariam um
                partes.Add(p);
            }
            if (partes.Count > 16) return false;
            rel = string.Join("/", partes);
            if (partes.Count == 0) return true;
            // 3.4.31: "saves/..." e "states/..." podem morar nas pastas do RetroArch deste PC
            var topo = RetroArchNuvemService.Topos.FirstOrDefault(t => t.Equals(partes[0], StringComparison.OrdinalIgnoreCase));
            var baseReal = topo != null ? RetroArchNuvemService.PastaDe(topo) : raiz;
            var sub = topo != null ? partes.Skip(1).ToArray() : partes.ToArray();
            local = sub.Length == 0 ? baseReal : Path.GetFullPath(Path.Combine(baseReal, Path.Combine(sub)));
            if (sub.Length == 0) return true;
            return local.StartsWith(baseReal.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // ================= LOGIN =================
        private static bool Autorizado(string metodo, Dictionary<string, string> cab)
        {
            if (!cab.TryGetValue("Authorization", out var a) || string.IsNullOrWhiteSpace(a)) return false;
            var senha = RetroArchNuvemService.Senha;
            if (a.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                string dec;
                try { dec = Encoding.UTF8.GetString(Convert.FromBase64String(a.Substring(6).Trim())); } catch { return false; }
                int i = dec.IndexOf(':'); if (i < 0) return false;
                return Igual(dec.Substring(0, i), RetroArchNuvemService.Usuario) & Igual(dec.Substring(i + 1), senha);
            }
            if (a.StartsWith("Digest ", StringComparison.OrdinalIgnoreCase))
            {
                var p = ParamsDigest(a.Substring(7));
                string V(string k) => p.TryGetValue(k, out var v) ? v : "";
                if (!Igual(V("username"), RetroArchNuvemService.Usuario) || V("realm") != Realm || !NonceValido(V("nonce"))) return false;
                var ha1 = Md5($"{RetroArchNuvemService.Usuario}:{Realm}:{senha}");
                if (V("algorithm").Equals("MD5-sess", StringComparison.OrdinalIgnoreCase)) ha1 = Md5($"{ha1}:{V("nonce")}:{V("cnonce")}");
                var ha2 = Md5($"{metodo}:{V("uri")}");
                var qop = V("qop");
                var esperado = qop.Length > 0 ? Md5($"{ha1}:{V("nonce")}:{V("nc")}:{V("cnonce")}:{qop}:{ha2}") : Md5($"{ha1}:{V("nonce")}:{ha2}");
                return Igual(esperado, V("response").ToLowerInvariant());
            }
            return false;
        }

        private static void ContarFalha(IPAddress remoto)
        {
            lock (SegredoNonce)
            {
                if (DateTime.UtcNow - _janelaFalhas > TimeSpan.FromMinutes(10)) { _falhas = 0; _janelaFalhas = DateTime.UtcNow; }
                if (++_falhas >= 20)
                {
                    _bloqueadoAte = DateTime.UtcNow.AddMinutes(5); _falhas = 0;
                    RetroArchNuvemService.Registrar("Muitas senhas erradas (" + remoto + "): servidor bloqueado por 5 minutos", true);
                }
                else if (_falhas == 1) RetroArchNuvemService.Registrar("Senha errada vinda de " + remoto + " (confira usuário e senha no RetroArch)", true);
            }
        }

        private static Dictionary<string, string> ParamsDigest(string s)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            while (i < s.Length)
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == ',')) i++;
                int eq = s.IndexOf('=', i); if (eq < 0) break;
                var k = s.Substring(i, eq - i).Trim(); i = eq + 1;
                string v;
                if (i < s.Length && s[i] == '"') { int fim = s.IndexOf('"', i + 1); if (fim < 0) fim = s.Length; v = s.Substring(i + 1, fim - i - 1); i = fim + 1; }
                else { int fim = s.IndexOf(',', i); if (fim < 0) fim = s.Length; v = s.Substring(i, fim - i).Trim(); i = fim; }
                d[k] = v;
            }
            return d;
        }

        private static string NovoNonce()
        {
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString("x");
            return ts + Assinar(ts);
        }

        private static bool NonceValido(string n)
        {
            if (n.Length <= 16) return false;
            var ts = n.Substring(0, n.Length - 16);
            if (!Igual(Assinar(ts), n.Substring(n.Length - 16))) return false;
            try { return DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Convert.ToInt64(ts, 16) < 24 * 3600; } catch { return false; }
        }

        private static string Assinar(string s) => Convert.ToHexString(HMACSHA256.HashData(SegredoNonce, Encoding.ASCII.GetBytes(s))).Substring(0, 16).ToLowerInvariant();
        private static string Md5(string s) => Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
        private static bool Igual(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a ?? ""), Encoding.UTF8.GetBytes(b ?? ""));

        // ================= HTTP =================
        private static bool TemCorpo(Dictionary<string, string> cab) =>
            (cab.TryGetValue("Content-Length", out var cl) && long.TryParse(cl, out var n) && n > 0) ||
            (cab.TryGetValue("Transfer-Encoding", out var te) && te.Contains("chunked", StringComparison.OrdinalIgnoreCase));

        private static string Texto(int s) => s switch
        {
            200 => "OK", 201 => "Created", 204 => "No Content", 207 => "Multi-Status", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden",
            404 => "Not Found", 405 => "Method Not Allowed", 409 => "Conflict", 412 => "Precondition Failed", 413 => "Payload Too Large",
            415 => "Unsupported Media Type", 429 => "Too Many Requests", 500 => "Internal Server Error", _ => "Error"
        };

        private static async Task Responder(NetworkStream ns, int status, Dictionary<string, string> extra, byte[] corpo, string tipo, bool manter, bool semCorpo, CancellationToken ct, Stream arquivo = null)
        {
            if (status == 204) { corpo = null; arquivo = null; }
            long tam = arquivo?.Length ?? corpo?.Length ?? 0;
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(Texto(status)).Append("\r\n");
            if (status != 204) sb.Append("Content-Type: ").Append(tipo).Append("\r\nContent-Length: ").Append(tam).Append("\r\n");
            sb.Append("Connection: ").Append(manter ? "keep-alive" : "close").Append("\r\nCache-Control: no-store\r\n");
            if (extra != null) foreach (var kv in extra) { var k = kv.Key; int h = k.IndexOf('#'); if (h > 0) k = k.Substring(0, h); sb.Append(k).Append(": ").Append(kv.Value).Append("\r\n"); }
            sb.Append("\r\n");
            var cb = Encoding.UTF8.GetBytes(sb.ToString());
            await ns.WriteAsync(cb, 0, cb.Length, ct);
            if (semCorpo) return;
            if (arquivo != null) await arquivo.CopyToAsync(ns, 65536, ct);
            else if (corpo != null && corpo.Length > 0) await ns.WriteAsync(corpo, 0, corpo.Length, ct);
        }

        /// <summary>Lê o corpo do pedido usando primeiro o que já chegou junto com o cabeçalho (pend) e depois a rede.</summary>
        private sealed class Leitor
        {
            private readonly NetworkStream _ns; private readonly List<byte> _pend; private readonly byte[] _buf; private readonly CancellationToken _ct;
            public Leitor(NetworkStream ns, List<byte> pend, byte[] buf, CancellationToken ct) { _ns = ns; _pend = pend; _buf = buf; _ct = ct; }

            private async Task<bool> Encher()
            {
                using var to = CancellationTokenSource.CreateLinkedTokenSource(_ct); to.CancelAfter(TimeSpan.FromSeconds(60));
                int n; try { n = await _ns.ReadAsync(_buf, 0, _buf.Length, to.Token); } catch { return false; }
                if (n <= 0) return false;
                for (int i = 0; i < n; i++) _pend.Add(_buf[i]);
                return true;
            }

            private async Task<bool> Copiar(Stream destino, long qtd)
            {
                while (qtd > 0)
                {
                    if (_pend.Count == 0 && !await Encher()) return false;
                    int n = (int)Math.Min(qtd, _pend.Count);
                    var pedaco = _pend.GetRange(0, n).ToArray(); _pend.RemoveRange(0, n);
                    await destino.WriteAsync(pedaco, 0, n, _ct);
                    qtd -= n;
                }
                return true;
            }

            private async Task<string> Linha()
            {
                while (true)
                {
                    for (int i = 0; i + 1 < _pend.Count; i++)
                        if (_pend[i] == 13 && _pend[i + 1] == 10)
                        {
                            var s = Encoding.ASCII.GetString(_pend.GetRange(0, i).ToArray()); _pend.RemoveRange(0, i + 2); return s;
                        }
                    if (_pend.Count > 4096 || !await Encher()) return null;
                }
            }

            public async Task<bool> CopiarCorpo(Dictionary<string, string> cab, Stream destino, long limite)
            {
                if (cab.TryGetValue("Transfer-Encoding", out var te) && te.Contains("chunked", StringComparison.OrdinalIgnoreCase))
                {
                    long total = 0;
                    while (true)
                    {
                        var l = await Linha(); if (l == null) return false;
                        int sc = l.IndexOf(';'); if (sc >= 0) l = l.Substring(0, sc);
                        long tam; try { tam = Convert.ToInt64(l.Trim(), 16); } catch { return false; }
                        if (tam == 0) { while (true) { var t = await Linha(); if (t == null) return false; if (t.Length == 0) return true; } }
                        total += tam; if (total > limite) return false;
                        if (!await Copiar(destino, tam)) return false;
                        if (await Linha() != "") return false;
                    }
                }
                if (cab.TryGetValue("Content-Length", out var cl) && long.TryParse(cl, out var len))
                {
                    if (len < 0 || len > limite) return false;
                    return await Copiar(destino, len);
                }
                return true;   // sem corpo: arquivo vazio
            }
        }
    }
}
