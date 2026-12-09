// ======================================================================================================
//  ARQUIVO: Core/ChaveOficial.cs
//  Chave PUBLICA que confere a assinatura dos addons oficiais e do catalogo da loja (ECDSA P-256 + SHA-256).
//  A chave PRIVADA nunca esta no codigo nem no GitHub (fica so no PC do criador). Se ela se perder, e preciso lancar um app novo com outra chave publica aqui.
//  Usado por: AddonService.VerificarAssinatura / LerLoja / BaixarDaLoja.
// ======================================================================================================
namespace GameModeHub.Core
{
    /// <summary>
    /// NOVO 3.4.15: chave PÚBLICA que confere a assinatura dos addons oficiais e do catálogo da loja
    /// (ECDSA P-256 + SHA-256). A chave PRIVADA fica só no PC do criador e nunca vai para o GitHub:
    /// mesmo que alguém mude arquivos da loja, não consegue fazer um addon passar por ✔ Oficial.
    /// </summary>
    public static class ChaveOficial
    {
        public const string PublicaBase64 = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEaCL5X04rn95Ia4aK6xL1WuQD27B8xCHPURZX/Ij17CjuEksx5PgTZkHYlGtLLI6IUUhMRDB5vsiw+eGI45BfHA==";
    }
}