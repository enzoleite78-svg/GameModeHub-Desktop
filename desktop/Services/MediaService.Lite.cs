// ======================================================================================================
//  ARQUIVO: Services/MediaService.Lite.cs
//  Versao da Lite do MediaService: sem WinRT, so envia as teclas de midia. Compilada apenas com -p:Lite=true.
// ======================================================================================================
using System.Threading.Tasks;

namespace GameModeHub.Services
{
    /// <summary>
    /// Edição Lite: os botões de mídia do celular continuam funcionando (teclas de mídia do teclado),
    /// mas sem o nome e a capa da música — isso exigiria uma biblioteca de uns 24 MB.
    /// </summary>
    public static class MediaService
    {
        public class Info
        {
            public bool Tem { get; set; }
            public string Titulo { get; set; } = "";
            public string Artista { get; set; } = "";
            public string App { get; set; } = "";
            public bool Tocando { get; set; }
            public bool TemCapa { get; set; }
        }

        public static Task<Info> Ler() => Task.FromResult(new Info());
        public static Task<byte[]> Capa() => Task.FromResult<byte[]>(null);
        public static Task<bool> Acao(string acao) => Task.FromResult(InputService.TeclaEspecial(acao));
    }
}