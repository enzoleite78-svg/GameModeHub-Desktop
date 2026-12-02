using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

// Ferramenta do dono do GameModeHub para publicar addons OFICIAIS assinados.
//   gerar-chave <pasta>                 cria addons-private.pem (SECRETA, nunca vai ao GitHub) e mostra a chave pública
//   empacotar <pastaFonte> <saida>      zipa a pasta fonte num .gmhaddon (manifest.json na raiz)
//   assinar <arquivo> <pem>             cria <arquivo>.sig (ECDSA P-256 + SHA-256, em base64)
//   verificar <arquivo> <chavePublicaBase64>   confere <arquivo>.sig
//   sha256 <arquivo>                    mostra o SHA-256
if (args.Length == 0) { Console.WriteLine("uso: gerar-chave | empacotar | assinar | verificar | sha256"); return 2; }
try
{
    switch (args[0])
    {
        case "gerar-chave":
        {
            var pasta = args[1]; Directory.CreateDirectory(pasta);
            var pem = Path.Combine(pasta, "addons-private.pem");
            if (File.Exists(pem)) { Console.Error.WriteLine("já existe uma chave em " + pem + " — não vou sobrescrever."); return 3; }
            using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            File.WriteAllText(pem, k.ExportPkcs8PrivateKeyPem());
            Console.WriteLine(Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()));
            return 0;
        }
        case "empacotar":
        {
            var fonte = Path.GetFullPath(args[1]); var saida = args[2];
            if (File.Exists(saida)) File.Delete(saida);
            using var z = ZipFile.Open(saida, ZipArchiveMode.Create);
            foreach (var f in Directory.GetFiles(fonte, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
            {
                var rel = Path.GetRelativePath(fonte, f).Replace('\\', '/');
                if (rel.Split('/').Any(p => p.StartsWith("."))) continue;
                var e = z.CreateEntry(rel, CompressionLevel.Optimal);
                e.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);   // zip reproduzível
                using var es = e.Open(); using var fs = File.OpenRead(f); fs.CopyTo(es);
            }
            return 0;
        }
        case "assinar":
        {
            using var k = ECDsa.Create(); k.ImportFromPem(File.ReadAllText(args[2]));
            var sig = k.SignData(File.ReadAllBytes(args[1]), HashAlgorithmName.SHA256);
            File.WriteAllText(args[1] + ".sig", Convert.ToBase64String(sig), new UTF8Encoding(false));
            return 0;
        }
        case "verificar":
        {
            using var k = ECDsa.Create(); k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(args[2]), out _);
            var ok = k.VerifyData(File.ReadAllBytes(args[1]), Convert.FromBase64String(File.ReadAllText(args[1] + ".sig").Trim()), HashAlgorithmName.SHA256);
            Console.WriteLine(ok ? "VÁLIDA" : "INVÁLIDA");
            return ok ? 0 : 1;
        }
        case "sha256":
            Console.WriteLine(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1]))).ToLowerInvariant());
            return 0;
        default: Console.Error.WriteLine("comando desconhecido"); return 2;
    }
}
catch (Exception ex) { Console.Error.WriteLine("erro: " + ex.Message); return 1; }
