// ======================================================================================================
//  ARQUIVO: Views/SegundaTelaDesenhos.cs
//  Desenhos vetoriais da Segunda Tela: GamePad do Wii U, Pro Controller, portatil de duas telas (3DS), TV com as duas telas juntas e o papel de fundo claro. Feitos por nos, sem logotipos e sem imagens de terceiros.
//  Medidas do GamePad: 4 unidades = 1 mm do aparelho real (255 x 134 mm). Quem quiser outra imagem escolhe um PNG na tela Segunda Tela (Aparencia e musica).
// ======================================================================================================
using System;
using System.Windows;
using System.Windows.Media;

namespace GameModeHub.Views
{
    public static class SegundaTelaDesenhos
    {
        static Color C(string h) => (Color)ColorConverter.ConvertFromString(h);
        static Brush B(string h) { var b = new SolidColorBrush(C(h)); b.Freeze(); return b; }
        static Brush V(string de, string ate) { var b = new LinearGradientBrush(C(de), C(ate), 90); b.Freeze(); return b; }
        static Brush V(params (string cor, double pos)[] paradas)
        {
            var g = new GradientStopCollection(); foreach (var p in paradas) g.Add(new GradientStop(C(p.cor), p.pos));
            var b = new LinearGradientBrush(g, 90); b.Freeze(); return b;
        }
        static Brush R(string centro, string borda, double oy = 0.35)
        {
            var b = new RadialGradientBrush(C(centro), C(borda)) { GradientOrigin = new Point(0.5, oy), Center = new Point(0.5, 0.5), RadiusX = 0.62, RadiusY = 0.62 }; b.Freeze(); return b;
        }
        static Pen P(string h, double e) { var p = new Pen(B(h), e) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
        static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }

        static ImageSource Imagem(double w, double h, Action<DrawingContext> f)
        {
            var d = new DrawingGroup();
            using (var c = d.Open())
            {
                c.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // mantém a proporção fixa
                f(c);
            }
            var i = new DrawingImage(d); i.Freeze(); return i;
        }

        static void Texto(DrawingContext c, string t, double x, double y, double tam, Brush cor, FontWeight peso)
        {
            var f = new FormattedText(t, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, peso, FontStretches.Normal), tam, cor, 1.25);
            c.DrawText(f, new Point(x - f.Width / 2, y - f.Height / 2));
        }

        // ---------- peças que os dois controles têm ----------
        static void Analogico(DrawingContext c, double x, double y, double raio)
        {
            c.DrawEllipse(V("#050506", "#3A3C40"), null, new Point(x, y), raio * 1.42, raio * 1.42);       // encaixe
            c.DrawEllipse(B("#0B0B0C"), null, new Point(x, y), raio * 1.30, raio * 1.30);
            c.DrawEllipse(V("#4A4C51", "#1B1C1E"), P("#0A0A0B", 1.5), new Point(x, y), raio, raio);        // topo de borracha
            c.DrawEllipse(V("#1E1F21", "#37393D"), null, new Point(x, y), raio * 0.74, raio * 0.74);       // parte funda
            c.DrawEllipse(null, P("#1FFFFFFF", 1.5), new Point(x, y), raio * 0.95, raio * 0.95);
        }

        static void Direcional(DrawingContext c, double x, double y, double braco, double meia)
        {
            c.DrawEllipse(R("#17181A", "#242628"), null, new Point(x, y), braco * 1.25, braco * 1.25);
            double r = meia * 0.28;
            var cruz = new CombinedGeometry(GeometryCombineMode.Union,
                new RectangleGeometry(new Rect(x - meia, y - braco, meia * 2, braco * 2), r, r),
                new RectangleGeometry(new Rect(x - braco, y - meia, braco * 2, meia * 2), r, r));
            c.PushTransform(new TranslateTransform(0, 2.5)); c.DrawGeometry(B("#000000"), null, cruz); c.Pop();
            c.DrawGeometry(V("#4B4D52", "#26282A"), P("#101011", 1.2), cruz);
            c.DrawEllipse(V("#2A2C2E", "#404246"), null, new Point(x, y), meia * 0.55, meia * 0.55);
            double t = meia * 0.34, d = braco * 0.74;
            var marca = B("#17181A");
            void Seta(double ax, double ay, double ang)
            {
                var g = new StreamGeometry();
                using (var s = g.Open()) { s.BeginFigure(new Point(0, -t), true, true); s.LineTo(new Point(t, t * 0.6), true, false); s.LineTo(new Point(-t, t * 0.6), true, false); }
                c.PushTransform(new TranslateTransform(ax, ay)); c.PushTransform(new RotateTransform(ang)); c.DrawGeometry(marca, null, g); c.Pop(); c.Pop();
            }
            Seta(x, y - d, 0); Seta(x + d, y, 90); Seta(x, y + d, 180); Seta(x - d, y, 270);
        }

        static void Botao(DrawingContext c, double x, double y, double raio, string letra)
        {
            c.DrawEllipse(B("#08080A"), null, new Point(x, y + 2), raio * 1.12, raio * 1.12);
            c.DrawEllipse(V(("#5A5D62", 0), ("#34363A", 0.45), ("#1E2022", 1)), P("#0C0C0D", 1.2), new Point(x, y), raio, raio);
            c.DrawEllipse(B("#1CFFFFFF"), null, new Point(x, y - raio * 0.42), raio * 0.66, raio * 0.36);
            Texto(c, letra, x, y, raio * 1.12, B("#D9DBDE"), FontWeights.SemiBold);
        }

        static void BotaoMenor(DrawingContext c, double x, double y, double raio, char s)
        {
            c.DrawEllipse(B("#08080A"), null, new Point(x, y + 1.2), raio * 1.12, raio * 1.12);
            c.DrawEllipse(V("#55585D", "#222426"), P("#0C0C0D", 1), new Point(x, y), raio, raio);
            double m = raio * 0.46; var p = P("#D9DBDE", raio * 0.19);
            c.DrawLine(p, new Point(x - m, y), new Point(x + m, y));
            if (s == '+') c.DrawLine(p, new Point(x, y - m), new Point(x, y + m));
        }

        static void BotaoCasa(DrawingContext c, double x, double y, double raio)
        {
            c.DrawEllipse(B("#009AC7"), null, new Point(x, y), raio * 1.2, raio * 1.2);                    // aro azul aceso
            c.DrawEllipse(B("#0A0A0B"), null, new Point(x, y), raio * 1.08, raio * 1.08);
            c.DrawEllipse(V("#55585D", "#222426"), null, new Point(x, y), raio, raio);
            double r = raio * 0.5;
            var casa = new StreamGeometry();
            using (var s = casa.Open())
            {
                s.BeginFigure(new Point(x, y - r), true, true);
                s.LineTo(new Point(x + r * 1.15, y), true, true); s.LineTo(new Point(x + r * 0.72, y), true, true); s.LineTo(new Point(x + r * 0.72, y + r * 0.88), true, true);
                s.LineTo(new Point(x - r * 0.72, y + r * 0.88), true, true); s.LineTo(new Point(x - r * 0.72, y), true, true); s.LineTo(new Point(x - r * 1.15, y), true, true);
            }
            c.DrawGeometry(null, P("#D9DBDE", raio * 0.15), casa);
        }

        static void Brilho(DrawingContext c, Geometry corpo, Geometry forma, double op)
        {
            c.PushClip(corpo); c.PushOpacity(op); c.DrawGeometry(V("#FFFFFFFF", "#00FFFFFF"), null, forma); c.Pop(); c.Pop();
        }

        // ---------- GamePad ----------
        public static ImageSource GamePad() => Imagem(1060, 580, c =>
        {
            c.PushTransform(new TranslateTransform(20, 22));
            // botões L e R aparecendo atrás, em cima
            c.DrawGeometry(V("#3A3C40", "#141516"), P("#060607", 2), G("M 60,66 C 84,12 130,-10 200,-10 L 300,-8 L 300,30 L 60,90 Z"));
            c.DrawGeometry(V("#3A3C40", "#141516"), P("#060607", 2), G("M 960,66 C 936,12 890,-10 820,-10 L 720,-8 L 720,30 L 960,90 Z"));
            // corpo
            var corpo = G("M 150,0 L 870,0 C 960,0 1006,42 1014,120 C 1020,190 1022,300 1016,380 C 1010,470 966,530 880,534 C 830,536 800,528 750,528 L 270,528 C 220,528 190,536 140,534 C 54,530 10,470 4,380 C -2,300 0,190 6,120 C 14,42 60,0 150,0 Z");
            c.DrawGeometry(V(("#3B3D41", 0), ("#1D1E20", 0.12), ("#141517", 0.75), ("#0B0C0D", 1)), P("#050506", 3), corpo);
            c.DrawGeometry(null, P("#2EFFFFFF", 2), G("M 150,5 L 870,5 C 956,5 1000,44 1009,120"));
            c.DrawGeometry(null, P("#22FFFFFF", 2), G("M 150,5 C 64,5 20,44 11,120"));
            Brilho(c, corpo, G("M 0,0 L 1020,0 L 1020,70 C 700,130 320,130 0,70 Z"), 0.07);

            // câmera e sensores em cima da tela
            c.DrawEllipse(B("#050506"), P("#2C2E31", 2), new Point(510, 30), 11, 11);
            c.DrawEllipse(R("#31506B", "#0A1016"), null, new Point(510, 30), 6, 6);
            c.DrawEllipse(B("#0A0A0B"), P("#26282B", 1), new Point(560, 30), 3.5, 3.5);

            // tela (6,2 polegadas, 16:9) com moldura preta brilhante
            c.DrawRoundedRectangle(V("#0A0A0B", "#020202"), P("#2A2C2F", 2), new Rect(208, 56, 604, 356), 16, 16);
            var tela = new Rect(234, 78, 552, 311);
            c.DrawRectangle(V(("#E9F8FD", 0), ("#BDEAF6", 0.45), ("#57C7E3", 1)), null, tela);
            c.PushClip(new RectangleGeometry(tela));
            c.DrawGeometry(B("#55FFFFFF"), null, G("M 234,300 C 340,250 430,340 560,290 C 660,252 720,270 786,240 L 786,389 L 234,389 Z"));
            c.DrawGeometry(B("#66009AC7"), null, G("M 234,346 C 350,300 450,380 580,336 C 680,304 730,320 786,300 L 786,389 L 234,389 Z"));
            // quadradinhos da tela
            for (int l = 0; l < 2; l++)
                for (int k = 0; k < 5; k++)
                {
                    var q = new Rect(294 + k * 90, 124 + l * 90, 72, 72);
                    c.DrawRoundedRectangle(B("#33006C8C"), null, new Rect(q.X, q.Y + 3, 72, 72), 12, 12);
                    c.DrawRoundedRectangle(V("#FFFFFF", "#EAF6FA"), null, q, 12, 12);
                    bool cheio = (k + l * 2) % 3 == 0;
                    if (cheio) c.DrawRoundedRectangle(V("#4FCDEB", "#009AC7"), null, new Rect(q.X + 16, q.Y + 16, 40, 40), 8, 8);
                    else c.DrawEllipse(B("#C9E9F2"), null, new Point(q.X + 36, q.Y + 36), 14, 14);
                }
            c.DrawGeometry(V("#38FFFFFF", "#08FFFFFF"), null, G("M 234,78 L 560,78 L 380,389 L 234,389 Z"));
            c.Pop();

            // lado esquerdo: analógico em cima, direcional embaixo
            Analogico(c, 112, 142, 37);
            Direcional(c, 112, 278, 46, 16);
            // área de aproximação (NFC)
            c.DrawRoundedRectangle(null, P("#4A4D52", 2.5), new Rect(99, 374, 26, 26), 5, 5);
            c.DrawRoundedRectangle(null, P("#4A4D52", 2), new Rect(106, 381, 12, 12), 2, 2);

            // lado direito: analógico em cima, botões embaixo
            Analogico(c, 908, 142, 37);
            Botao(c, 908, 240, 21, "X"); Botao(c, 948, 279, 21, "A"); Botao(c, 908, 318, 21, "B"); Botao(c, 868, 279, 21, "Y");
            BotaoMenor(c, 862, 382, 13, '+'); BotaoMenor(c, 862, 424, 13, '-');

            // embaixo: HOME, TV e POWER, luz de bateria, microfone e alto-falantes
            BotaoCasa(c, 510, 468, 21);
            c.DrawEllipse(V("#55585D", "#222426"), P("#0C0C0D", 1), new Point(744, 472), 14, 14); Texto(c, "TV", 744, 472, 12.5, B("#D9DBDE"), FontWeights.Bold);
            c.DrawEllipse(V("#55585D", "#222426"), P("#0C0C0D", 1), new Point(806, 472), 14, 14);
            c.DrawGeometry(null, P("#E2574C", 2.4), G("M 802,467 A 6.5,6.5 0 1 0 810,467")); c.DrawLine(P("#E2574C", 2.4), new Point(806, 463), new Point(806, 471));
            c.DrawEllipse(B("#39B4E6"), null, new Point(806, 502), 3.5, 3.5);
            c.DrawEllipse(B("#020202"), null, new Point(590, 470), 3, 3);
            for (int i = 0; i < 5; i++)
            {
                c.DrawRoundedRectangle(B("#020202"), P("#26282B", 1), new Rect(150 + i * 15, 452, 6, 46), 3, 3);
                c.DrawRoundedRectangle(B("#020202"), P("#26282B", 1), new Rect(884 + i * 15, 452, 6, 46), 3, 3);
            }
            c.Pop();
        });

        // ---------- Pro Controller ----------
        public static ImageSource ProController() => Imagem(1060, 720, c =>
        {
            c.PushTransform(new TranslateTransform(30, 20));
            // gatilhos ZL/ZR e botões L/R
            c.DrawGeometry(V("#2B2D30", "#0B0C0D"), P("#050506", 2), G("M 168,44 C 190,4 250,-8 330,0 L 350,60 L 150,90 Z"));
            c.DrawGeometry(V("#2B2D30", "#0B0C0D"), P("#050506", 2), G("M 832,44 C 810,4 750,-8 670,0 L 650,60 L 850,90 Z"));
            c.DrawGeometry(V("#4A4C51", "#1B1C1E"), P("#050506", 2), G("M 140,92 C 160,44 220,22 300,22 L 392,26 L 400,64 L 140,130 Z"));
            c.DrawGeometry(V("#4A4C51", "#1B1C1E"), P("#050506", 2), G("M 860,92 C 840,44 780,22 700,22 L 608,26 L 600,64 L 860,130 Z"));
            // corpo
            var corpo = G("M 300,40 C 360,32 430,46 500,46 C 570,46 640,32 700,40 C 800,46 872,78 906,150 C 952,250 992,420 996,530 C 998,610 966,664 914,664 C 862,664 828,620 792,560 C 762,510 728,470 660,462 C 610,456 560,456 500,456 C 440,456 390,456 340,462 C 272,470 238,510 208,560 C 172,620 138,664 86,664 C 34,664 2,610 4,530 C 8,420 48,250 94,150 C 128,78 200,46 300,40 Z");
            c.DrawGeometry(V(("#45474C", 0), ("#232427", 0.16), ("#151618", 0.6), ("#0A0B0C", 1)), P("#050506", 3), corpo);
            Brilho(c, corpo, G("M 0,0 L 1000,0 L 1000,150 C 760,230 240,230 0,150 Z"), 0.08);
            c.DrawGeometry(null, P("#33FFFFFF", 2.5), G("M 100,160 C 134,86 206,52 300,46 C 360,38 430,52 500,52 C 570,52 640,38 700,46 C 794,52 866,86 900,160"));

            // analógicos: os dois em cima
            Analogico(c, 236, 190, 52); Analogico(c, 764, 190, 52);
            // direcional e botões: embaixo, mais para dentro
            Direcional(c, 318, 344, 56, 19);
            Botao(c, 682, 292, 27, "X"); Botao(c, 734, 343, 27, "A"); Botao(c, 682, 394, 27, "B"); Botao(c, 630, 343, 27, "Y");

            // centro: −, HOME, +, POWER e as 4 luzes de jogador
            BotaoMenor(c, 436, 236, 15, '-'); BotaoCasa(c, 500, 236, 23); BotaoMenor(c, 564, 236, 15, '+');
            c.DrawEllipse(V("#55585D", "#222426"), P("#0C0C0D", 1), new Point(500, 130), 15, 15);
            c.DrawGeometry(null, P("#E2574C", 2.6), G("M 495.5,125 A 7,7 0 1 0 504.5,125")); c.DrawLine(P("#E2574C", 2.6), new Point(500, 121), new Point(500, 129));
            for (int i = 0; i < 4; i++)
            {
                c.DrawRoundedRectangle(i == 0 ? B("#4FD3F2") : B("#2E3134"), null, new Rect(449 + i * 28, 370, 17, 8), 2, 2);
                if (i == 0) c.DrawRoundedRectangle(B("#334FD3F2"), null, new Rect(443, 364, 29, 20), 6, 6);
            }
            c.DrawEllipse(B("#39B4E6"), null, new Point(500, 168), 3, 3);
            c.Pop();
        });

        // ---------- 3.4.38: controle com botões extras ----------
        /// <summary>Onde fica cada botão extra no desenho: cima-esquerda, cima-direita, trás-esquerda, trás-direita.</summary>
        public static readonly Point[] PontosExtras = { new(467, 42), new(593, 42), new(196, 452), new(864, 452) };

        /// <summary>Controle no formato Xbox com os quatro extras coloridos; os de trás aparecem através do corpo (contorno pontilhado). foco = o escolhido; -1 = todos iguais.</summary>
        public static ImageSource ControleExtras(int foco, Color clara, Color forte) => Imagem(1060, 720, c =>
        {
            c.PushTransform(new TranslateTransform(30, 20));
            Brush S(Color k) { var b = new SolidColorBrush(k); b.Freeze(); return b; }
            void Extra(int i, Geometry g, bool atras)
            {
                bool f = foco < 0 || i == foco;
                if (f) c.DrawGeometry(null, new Pen(S(Color.FromArgb(90, clara.R, clara.G, clara.B)), 18) { LineJoin = PenLineJoin.Round }, g);
                var contorno = new Pen(f ? Brushes.White : S(clara), atras ? 4 : 3) { LineJoin = PenLineJoin.Round };
                if (atras && !f) contorno.DashStyle = new DashStyle(new double[] { 2, 1.6 }, 0);
                c.DrawGeometry(f ? S(forte) : S(Color.FromArgb(atras ? (byte)70 : (byte)200, clara.R, clara.G, clara.B)), contorno, g);
            }
            // gatilhos e botões de ombro
            c.DrawGeometry(V("#2B2D30", "#0B0C0D"), P("#050506", 2), G("M 168,44 C 190,4 250,-8 330,0 L 350,60 L 150,90 Z"));
            c.DrawGeometry(V("#2B2D30", "#0B0C0D"), P("#050506", 2), G("M 832,44 C 810,4 750,-8 670,0 L 650,60 L 850,90 Z"));
            c.DrawGeometry(V("#4A4C51", "#1B1C1E"), P("#050506", 2), G("M 140,92 C 160,44 220,22 300,22 L 384,25 L 390,64 L 140,130 Z"));
            c.DrawGeometry(V("#4A4C51", "#1B1C1E"), P("#050506", 2), G("M 860,92 C 840,44 780,22 700,22 L 616,25 L 610,64 L 860,130 Z"));
            // os dois pequenos, entre os ombros e o meio
            Extra(0, G("M 400,-2 L 458,0 C 468,0 474,7 474,16 L 474,62 L 400,60 Z"), false);
            Extra(1, G("M 600,-2 L 542,0 C 532,0 526,7 526,16 L 526,62 L 600,60 Z"), false);
            var corpo = G("M 300,40 C 360,32 430,46 500,46 C 570,46 640,32 700,40 C 800,46 872,78 906,150 C 952,250 992,420 996,530 C 998,610 966,664 914,664 C 862,664 828,620 792,560 C 762,510 728,470 660,462 C 610,456 560,456 500,456 C 440,456 390,456 340,462 C 272,470 238,510 208,560 C 172,620 138,664 86,664 C 34,664 2,610 4,530 C 8,420 48,250 94,150 C 128,78 200,46 300,40 Z");
            c.DrawGeometry(V(("#45474C", 0), ("#232427", 0.16), ("#151618", 0.6), ("#0A0B0C", 1)), P("#050506", 3), corpo);
            Brilho(c, corpo, G("M 0,0 L 1000,0 L 1000,150 C 760,230 240,230 0,150 Z"), 0.08);
            c.DrawGeometry(null, P("#33FFFFFF", 2.5), G("M 100,160 C 134,86 206,52 300,46 C 360,38 430,52 500,52 C 570,52 640,38 700,46 C 794,52 866,86 900,160"));
            // analógico esquerdo em cima, direcional embaixo; botões em cima, analógico direito embaixo
            Analogico(c, 236, 190, 52); Analogico(c, 654, 344, 52);
            Direcional(c, 346, 344, 56, 19);
            Botao(c, 764, 139, 27, "Y"); Botao(c, 816, 190, 27, "B"); Botao(c, 764, 241, 27, "A"); Botao(c, 712, 190, 27, "X");
            BotaoMenor(c, 440, 190, 15, '-'); BotaoMenor(c, 560, 190, 15, '+');
            c.DrawEllipse(V("#55585D", "#222426"), P("#0C0C0D", 1), new Point(500, 130), 24, 24); c.DrawEllipse(null, P("#D9DBDE", 3), new Point(500, 130), 11, 11);
            // os de trás
            Extra(2, G("M 150,372 C 168,360 192,366 198,386 L 210,470 C 212,492 196,506 176,504 C 150,502 132,486 134,462 Z"), true);
            Extra(3, G("M 850,372 C 832,360 808,366 802,386 L 790,470 C 788,492 804,506 824,504 C 850,502 868,486 866,462 Z"), true);
            c.Pop();
        });

        // ---------- fundo padrão: claro, com luz azul e bolhas ----------
        // ---------- 3.4.34: portátil de duas telas (3DS) e TV ----------
        /// <summary>Paisagem simples, só para as telas não ficarem vazias.</summary>
        static void Cena(DrawingContext c, Rect r, double canto)
        {
            c.PushClip(new RectangleGeometry(r, canto, canto));
            c.DrawRectangle(V("#5EC9F5", "#D8F3FD"), null, r);
            c.DrawEllipse(B("#FFF3B0"), null, new Point(r.X + r.Width * 0.80, r.Y + r.Height * 0.24), r.Height * 0.11, r.Height * 0.11);
            c.DrawEllipse(B("#8FD3A0"), null, new Point(r.X + r.Width * 0.24, r.Bottom + r.Height * 0.18), r.Width * 0.42, r.Height * 0.62);
            c.DrawEllipse(B("#4FB477"), null, new Point(r.X + r.Width * 0.74, r.Bottom + r.Height * 0.30), r.Width * 0.50, r.Height * 0.66);
            c.DrawEllipse(B("#CCFFFFFF"), null, new Point(r.X + r.Width * 0.30, r.Y + r.Height * 0.26), r.Width * 0.09, r.Height * 0.07);
            c.DrawEllipse(B("#CCFFFFFF"), null, new Point(r.X + r.Width * 0.37, r.Y + r.Height * 0.22), r.Width * 0.07, r.Height * 0.08);
            c.Pop();
        }

        /// <summary>Tela de toque: um mapa quadriculado com um ponto.</summary>
        static void Mapa(DrawingContext c, Rect r, double canto)
        {
            c.PushClip(new RectangleGeometry(r, canto, canto));
            c.DrawRectangle(V("#F4E9C8", "#E6D6A4"), null, r);
            var l = P("#40927B45", 2);
            for (int i = 1; i < 6; i++) c.DrawLine(l, new Point(r.X + r.Width * i / 6, r.Y), new Point(r.X + r.Width * i / 6, r.Bottom));
            for (int i = 1; i < 4; i++) c.DrawLine(l, new Point(r.X, r.Y + r.Height * i / 4), new Point(r.Right, r.Y + r.Height * i / 4));
            var rota = new StreamGeometry();
            using (var s = rota.Open())
            {
                s.BeginFigure(new Point(r.X + r.Width * 0.12, r.Y + r.Height * 0.80), false, false);
                s.BezierTo(new Point(r.X + r.Width * 0.34, r.Y + r.Height * 0.20), new Point(r.X + r.Width * 0.46, r.Y + r.Height * 0.95), new Point(r.X + r.Width * 0.70, r.Y + r.Height * 0.40), true, false);
            }
            c.DrawGeometry(null, P("#C9803A", 6), rota);
            c.DrawEllipse(B("#E5484D"), P("#FFFFFF", 3), new Point(r.X + r.Width * 0.70, r.Y + r.Height * 0.40), r.Height * 0.075, r.Height * 0.075);
            c.Pop();
        }

        /// <summary>Portátil aberto com duas telas: a de cima larga, a de baixo de toque.</summary>
        public static ImageSource Portatil3ds() => Imagem(1000, 1000, c =>
        {
            // sombra no chão
            c.DrawEllipse(R("#38000000", "#00000000", 0.5), null, new Point(500, 962), 430, 34);
            // parte de cima
            c.DrawRoundedRectangle(V(("#EE4A4C", 0), ("#CF1A21", 0.5), ("#9C1017", 1)), P("#780A10", 3), new Rect(90, 40, 820, 440), 46, 46);
            c.DrawRoundedRectangle(null, P("#55FFFFFF", 3), new Rect(97, 47, 806, 426), 40, 40);
            c.DrawRoundedRectangle(V("#101214", "#22262A"), null, new Rect(120, 70, 760, 384), 26, 26);
            Cena(c, new Rect(200, 94, 600, 336), 6);
            foreach (var x in new[] { 160.0, 840.0 }) for (int i = 0; i < 4; i++) c.DrawEllipse(B("#3A4047"), null, new Point(x, 230 + i * 22), 6, 6);   // alto-falantes
            // dobradiça
            c.DrawRoundedRectangle(V("#A8131A", "#6B080D"), null, new Rect(150, 474, 700, 46), 14, 14);
            c.DrawRoundedRectangle(V("#D32A30", "#8C0D13"), null, new Rect(290, 470, 420, 54), 14, 14);
            // parte de baixo
            c.DrawRoundedRectangle(V(("#EE4A4C", 0), ("#CF1A21", 0.45), ("#9C1017", 1)), P("#780A10", 3), new Rect(90, 512, 820, 440), 46, 46);
            c.DrawRoundedRectangle(null, P("#55FFFFFF", 3), new Rect(97, 519, 806, 426), 40, 40);
            c.DrawRoundedRectangle(V("#101214", "#22262A"), null, new Rect(276, 544, 448, 338), 20, 20);
            Mapa(c, new Rect(296, 562, 408, 302), 4);
            Analogico(c, 184, 628, 40);
            Direcional(c, 184, 792, 56, 20);
            Botao(c, 816, 602, 27, "X"); Botao(c, 762, 656, 27, "Y"); Botao(c, 870, 656, 27, "A"); Botao(c, 816, 710, 27, "B");
            c.DrawRoundedRectangle(V("#4B4D52", "#26282A"), P("#101011", 1.2), new Rect(786, 778, 60, 20), 10, 10);
            c.DrawRoundedRectangle(V("#4B4D52", "#26282A"), P("#101011", 1.2), new Rect(786, 816, 60, 20), 10, 10);
            c.DrawRoundedRectangle(V("#A8131A", "#860C12"), null, new Rect(452, 900, 96, 20), 10, 10);
        });

        /// <summary>Uma TV com as duas telas do portátil lado a lado.</summary>
        public static ImageSource TvDuasTelas() => Imagem(1200, 860, c =>
        {
            c.DrawEllipse(R("#38000000", "#00000000", 0.5), null, new Point(600, 826), 420, 28);
            c.DrawRoundedRectangle(V("#3B4046", "#1B1E21"), null, new Rect(330, 776, 540, 34), 14, 14);
            c.DrawRectangle(V("#1B1E21", "#33383D"), null, new Rect(540, 700, 120, 84));
            c.DrawRoundedRectangle(V("#34393E", "#131517"), P("#0A0B0C", 2), new Rect(30, 40, 1140, 674), 30, 30);
            c.DrawRoundedRectangle(null, P("#33FFFFFF", 3), new Rect(37, 47, 1126, 660), 25, 25);
            c.DrawRectangle(B("#07090A"), null, new Rect(58, 68, 1084, 610));
            Cena(c, new Rect(78, 178, 690, 390), 4);
            Mapa(c, new Rect(788, 310, 334, 258), 4);
            c.DrawEllipse(B("#FF5A55"), null, new Point(600, 696), 5, 5);
        });

        /// <summary>Menu HOME: voltar ao jogo (triângulo de tocar).</summary>
        public static ImageSource Continuar(bool vermelho) => Simbolo(vermelho ? V("#EE4A4C", "#B4141B") : V("#35C3E8", "#0089B3"), vermelho ? "#8C0D13" : "#00708F",
            c => c.DrawGeometry(B("#FFFFFF"), P("#FFFFFF", 26), G("M 256,210 L 256,390 L 404,300 Z")));

        /// <summary>Menu HOME: fechar o jogo (símbolo de desligar).</summary>
        public static ImageSource Fechar() => Simbolo(V("#6B7A84", "#38444C"), "#2A343B", c =>
        {
            c.DrawGeometry(null, P("#FFFFFF", 34), G("M 222,222 A 110,110 0 1 0 378,222"));
            c.DrawLine(P("#FFFFFF", 34), new Point(300, 176), new Point(300, 290));
        });

        static ImageSource Simbolo(Brush cor, string borda, Action<DrawingContext> dentro) => Imagem(600, 600, c =>
        {
            c.DrawEllipse(R("#38000000", "#00000000", 0.5), null, new Point(300, 566), 190, 20);
            c.DrawEllipse(cor, P(borda, 4), new Point(300, 300), 232, 232);
            c.DrawEllipse(null, P("#55FFFFFF", 4), new Point(300, 300), 222, 222);
            dentro(c);
        });

        /// <summary>Papel de fundo claro com ondas e bolhas: azul (Wii U) ou vermelho (3DS).</summary>
        public static ImageSource Fundo(bool vermelho = false) => Imagem(1920, 1080, c =>
        {
            c.DrawRectangle(vermelho ? V(("#FFFFFF", 0), ("#FEF3F2", 0.4), ("#F7BDBB", 0.78), ("#E8706F", 1)) : V(("#FFFFFF", 0), ("#F1FAFD", 0.45), ("#CFEFF8", 0.8), ("#9FDFF0", 1)), null, new Rect(0, 0, 1920, 1080));
            c.PushClip(new RectangleGeometry(new Rect(0, 0, 1920, 1080)));
            c.DrawGeometry(B(vermelho ? "#66D3141B" : "#3000A8D0"), null, G("M 0,900 C 400,780 760,1000 1180,880 C 1480,794 1700,830 1920,770 L 1920,1080 L 0,1080 Z"));
            c.DrawGeometry(B("#2AFFFFFF"), null, G("M 0,830 C 380,930 780,760 1200,850 C 1500,914 1720,860 1920,900 L 1920,1080 L 0,1080 Z"));
            var sorteio = new Random(7);
            for (int i = 0; i < 34; i++)
            {
                double r = 14 + sorteio.NextDouble() * 74, x = sorteio.NextDouble() * 1920, y = 120 + sorteio.NextDouble() * 960;
                c.PushOpacity(0.12 + sorteio.NextDouble() * 0.22);
                c.DrawEllipse(R("#FFFFFF", vermelho ? "#F3A5A3" : "#B5E6F3", 0.2), null, new Point(x, y), r, r);
                c.Pop();
            }
            c.Pop();
        });
    }
}
