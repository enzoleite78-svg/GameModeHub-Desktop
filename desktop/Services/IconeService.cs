// ======================================================================================================
//  ARQUIVO: Services/IconeService.cs
//  Desenha o icone .ico do atalho "Voltar ao Modo Jogo" (salvo em DataDir\modo-jogo.ico) com System.Drawing.
// ======================================================================================================
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using GameModeHub.Core;

namespace GameModeHub.Services
{
    /// <summary>
    /// NOVO 4.7: desenha o ícone do atalho "Voltar ao Modo Jogo" (arte própria do GameModeHub:
    /// controle de videogame dentro de um círculo azul, no estilo dos botões de "modo jogo" dos portáteis).
    /// Gera um .ico com vários tamanhos, sem precisar de arquivo de imagem junto do app.
    /// </summary>
    public static class IconeService
    {
        static readonly int[] Tamanhos = { 16, 24, 32, 48, 64, 128, 256 };

        public static string GarantirIconeModoJogo()
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                var caminho = Path.Combine(Paths.DataDir, "modo-jogo.ico");
                // sempre regrava (é pequeno e garante o desenho da versão atual do app)
                var pngs = new byte[Tamanhos.Length][];
                for (int i = 0; i < Tamanhos.Length; i++)
                {
                    using var bmp = Desenhar(Tamanhos[i]);
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    pngs[i] = ms.ToArray();
                }
                using var fs = new FileStream(caminho, FileMode.Create, FileAccess.Write);
                using var w = new BinaryWriter(fs);
                w.Write((short)0); w.Write((short)1); w.Write((short)Tamanhos.Length);
                int deslocamento = 6 + 16 * Tamanhos.Length;
                for (int i = 0; i < Tamanhos.Length; i++)
                {
                    int t = Tamanhos[i];
                    w.Write((byte)(t >= 256 ? 0 : t)); w.Write((byte)(t >= 256 ? 0 : t));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(deslocamento);
                    deslocamento += pngs[i].Length;
                }
                for (int i = 0; i < Tamanhos.Length; i++) w.Write(pngs[i]);
                return caminho;
            }
            catch (Exception ex) { Log.Error("Ícone do modo jogo", ex); return null; }
        }

        static Bitmap Desenhar(int t)
        {
            var bmp = new Bitmap(t, t, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float m = t * 0.04f, d = t - 2 * m;

            // círculo azul com degradê
            using (var fundo = new LinearGradientBrush(new RectangleF(m, m, d, d), Color.FromArgb(255, 38, 168, 255), Color.FromArgb(255, 12, 52, 122), 90f))
                g.FillEllipse(fundo, m, m, d, d);
            // aro claro
            using (var aro = new Pen(Color.FromArgb(235, 255, 255, 255), Math.Max(1f, t * 0.045f)))
                g.DrawEllipse(aro, m + t * 0.05f, m + t * 0.05f, d - t * 0.10f, d - t * 0.10f);

            // controle de videogame (branco)
            float cw = t * 0.56f, ch = t * 0.26f, cx = (t - cw) / 2f, cy = t * 0.27f;
            using var branco = new SolidBrush(Color.White);
            using var azul = new SolidBrush(Color.FromArgb(255, 14, 70, 150));
            using (var corpo = new GraphicsPath())
            {
                float r = ch / 2f;
                corpo.AddArc(cx, cy, 2 * r, ch, 90, 180);
                corpo.AddArc(cx + cw - 2 * r, cy, 2 * r, ch, 270, 180);
                corpo.CloseFigure();
                g.FillPath(branco, corpo);
            }
            // empunhaduras
            g.FillEllipse(branco, cx + cw * 0.04f, cy + ch * 0.35f, ch * 0.85f, ch * 0.95f);
            g.FillEllipse(branco, cx + cw - ch * 0.89f, cy + ch * 0.35f, ch * 0.85f, ch * 0.95f);
            // direcional (cruz) à esquerda
            float cxl = cx + cw * 0.24f, cyl = cy + ch * 0.50f, br = ch * 0.17f, cp = ch * 0.07f;
            g.FillRectangle(azul, cxl - br, cyl - cp, br * 2, cp * 2);
            g.FillRectangle(azul, cxl - cp, cyl - br, cp * 2, br * 2);
            // botões à direita
            float bx = cx + cw * 0.74f, by = cy + ch * 0.50f, bd = ch * 0.17f, bs = ch * 0.20f;
            foreach (var (dx, dy) in new[] { (0f, -bs), (0f, bs), (-bs, 0f), (bs, 0f) })
                g.FillEllipse(azul, bx + dx - bd / 2, by + dy - bd / 2, bd, bd);

            // setinha de "voltar" embaixo do controle
            using var seta = new Pen(Color.White, Math.Max(1.2f, t * 0.05f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float ay = t * 0.76f, ax1 = t * 0.34f, ax2 = t * 0.66f;
            g.DrawLine(seta, ax2, ay, ax1, ay);
            g.DrawLine(seta, ax1 + t * 0.07f, ay - t * 0.06f, ax1, ay);
            g.DrawLine(seta, ax1 + t * 0.07f, ay + t * 0.06f, ax1, ay);
            return bmp;
        }
    }
}
