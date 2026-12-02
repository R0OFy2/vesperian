using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// O mascote de cada agente do Vesperian: um insetinho de máscara branca (arte original do projeto, licença MIT).
// Desenhado num Graphics (GDI+, AntiAlias), num quadro virtual de 100×100 escalado para "lado". A cor do agente aparece
// nas asas e na ponta das antenas; corpo escuro, máscara pálida com dois olhos grandes. Sem relógio próprio: quem desenha
// passa o tempo em segundos (0 = quadro parado). É o mesmo desenho do painel (server/vesperian/web/inseto.js).
// C# 5. Não depende de janela.
namespace Vesperian
{
    public static class InsetoDoAgente
    {
        public static readonly string[] Estados = { "parado", "trabalhando", "pensando", "esperando_vez", "falando", "esperando_voce", "concluido", "erro" };
        public static readonly string[] Paleta = { "#E8604C", "#F08A24", "#E0B000", "#78B82A", "#2FA66A", "#1FA3B0", "#3B82E0", "#5E5BD8", "#A25AD6", "#E0509C" };

        static readonly Color Casco = Color.FromArgb(0x1C, 0x1A, 0x2B), CascoClaro = Color.FromArgb(0x34, 0x30, 0x4C),
            Mascara = Color.FromArgb(0xF4, 0xF1, 0xEA), MascaraSombra = Color.FromArgb(0xC9, 0xC3, 0xB8), Olho = Color.FromArgb(0x0B, 0x0A, 0x12);

        public static Color CorDoAgente(int indice) { return Cor(Paleta[((indice % 10) + 10) % 10]); }

        public static Color Cor(string hex)
        {
            string h = (hex ?? "").TrimStart('#');
            if (h.Length != 6) return Color.FromArgb(0x5E, 0x5B, 0xD8);
            return Color.FromArgb(Convert.ToInt32(h.Substring(0, 2), 16), Convert.ToInt32(h.Substring(2, 2), 16), Convert.ToInt32(h.Substring(4, 2), 16));
        }

        /// Pequenos movimentos por estado: balanço do corpo, bater de asas e piscar.
        public static void Pose(string estado, int indice, double t, out float balanco, out float asa, out bool piscando)
        {
            double fase = t + indice * 0.37;
            balanco = 0f; asa = 0f; piscando = false;
            if (t <= 0) return;
            switch (estado)
            {
                case "trabalhando": balanco = (float)Math.Sin(fase * 6) * 1.5f; asa = (float)Math.Abs(Math.Sin(fase * 18)) * 10f; break;
                case "pensando": balanco = (float)Math.Sin(fase * 2) * 2.5f; break;
                case "falando": balanco = (float)Math.Sin(fase * 9) * 1f; asa = (float)Math.Abs(Math.Sin(fase * 6)) * 4f; break;
                case "concluido": balanco = -(float)Math.Abs(Math.Sin(fase * 5)) * 4f; asa = 8f; break;
                case "erro": balanco = (float)Math.Sin(fase * 20) * 1.2f; break;
                default: balanco = (float)Math.Sin(fase * 1.5) * 0.8f; break;
            }
            piscando = (fase % 4.0) < 0.12;
        }

        public static void Desenhar(Graphics g, float x, float y, float lado, int indice, string papel, string estado, double t)
        {
            float balanco, asa; bool piscando;
            Pose(estado, indice, t, out balanco, out asa, out piscando);
            Color cor = CorDoAgente(indice);
            GraphicsState salvo = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(x, y);
                g.ScaleTransform(lado / 100f, lado / 100f);
                g.TranslateTransform(0, balanco);

                // Asas (atrás do corpo), translúcidas na cor do agente.
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, cor)))
                using (Pen p = new Pen(Color.FromArgb(200, cor), 1.5f))
                {
                    GraphicsState s2 = g.Save();
                    g.TranslateTransform(38, 52); g.RotateTransform(-25 - asa);
                    g.FillEllipse(b, -26, -9, 28, 18); g.DrawEllipse(p, -26, -9, 28, 18);
                    g.Restore(s2);
                    s2 = g.Save();
                    g.TranslateTransform(62, 52); g.RotateTransform(25 + asa);
                    g.FillEllipse(b, -2, -9, 28, 18); g.DrawEllipse(p, -2, -9, 28, 18);
                    g.Restore(s2);
                }

                // Perninhas.
                using (Pen perna = new Pen(Casco, 3f))
                {
                    perna.StartCap = LineCap.Round; perna.EndCap = LineCap.Round;
                    g.DrawLine(perna, 42, 84, 38, 94); g.DrawLine(perna, 58, 84, 62, 94);
                }

                // Corpo: uma gota escura como um manto.
                using (GraphicsPath corpo = new GraphicsPath())
                {
                    corpo.AddBezier(50, 40, 70, 40, 74, 70, 66, 84);
                    corpo.AddLine(66, 84, 34, 84);
                    corpo.AddBezier(34, 84, 26, 70, 30, 40, 50, 40);
                    corpo.CloseFigure();
                    using (LinearGradientBrush b = new LinearGradientBrush(new PointF(50, 40), new PointF(50, 86), CascoClaro, Casco))
                        g.FillPath(b, corpo);
                }
                using (Pen faixa = new Pen(Color.FromArgb(180, cor), 2f)) g.DrawArc(faixa, 36, 60, 28, 16, 20, 140);

                // Antenas/chifres curvos, ponta na cor do agente.
                using (Pen antena = new Pen(Mascara, 3.2f))
                {
                    antena.StartCap = LineCap.Round; antena.EndCap = LineCap.Round;
                    g.DrawBezier(antena, 40, 22, 36, 12, 30, 8, 26, 4);
                    g.DrawBezier(antena, 60, 22, 64, 12, 70, 8, 74, 4);
                }
                using (SolidBrush ponta = new SolidBrush(cor)) { g.FillEllipse(ponta, 22, 0, 7, 7); g.FillEllipse(ponta, 71, 0, 7, 7); }

                // Máscara pálida (um escudo arredondado) com sombra suave embaixo.
                using (GraphicsPath m = new GraphicsPath())
                {
                    m.AddBezier(50, 14, 68, 14, 72, 30, 68, 42);
                    m.AddBezier(68, 42, 64, 52, 56, 56, 50, 58);
                    m.AddBezier(50, 58, 44, 56, 36, 52, 32, 42);
                    m.AddBezier(32, 42, 28, 30, 32, 14, 50, 14);
                    m.CloseFigure();
                    using (SolidBrush sombra = new SolidBrush(MascaraSombra)) { g.TranslateTransform(0, 1.5f); g.FillPath(sombra, m); g.TranslateTransform(0, -1.5f); }
                    using (SolidBrush branca = new SolidBrush(Mascara)) g.FillPath(branca, m);
                }

                // Olhos grandes e escuros (piscam de vez em quando), com um brilho.
                using (SolidBrush olho = new SolidBrush(Olho))
                {
                    if (piscando) { g.FillRectangle(olho, 38, 35, 9, 2); g.FillRectangle(olho, 53, 35, 9, 2); }
                    else
                    {
                        g.FillEllipse(olho, 38, 28, 9, 14); g.FillEllipse(olho, 53, 28, 9, 14);
                        using (SolidBrush brilho = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                        { g.FillEllipse(brilho, 40, 30, 3, 4); g.FillEllipse(brilho, 55, 30, 3, 4); }
                    }
                }

                // Sinais de estado: "?" pensando, "!" esperando você, "✓" concluído, "×" erro.
                string sinal = estado == "pensando" ? "?" : estado == "esperando_voce" ? "!" : estado == "concluido" ? "✓" : estado == "erro" ? "×" : null;
                if (sinal != null)
                    using (Font f = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (SolidBrush b = new SolidBrush(estado == "erro" ? Color.FromArgb(0xE5, 0x48, 0x4D) : cor))
                        g.DrawString(sinal, f, b, 76, 18);
            }
            finally { g.Restore(salvo); }
        }
    }
}
