// VesperianAgent.exe — o agente do Windows do Vesperian (https://github.com/<you>/vesperian), licença MIT.
//
// Roda dentro de uma sessão do Windows (de preferência uma VM só para ele). Fala com o servidor do Vesperian só por
// saída (HTTP: entrar → proximo → resultado), com o cabeçalho "Authorization: Agente <passe>". Executa UMA ação por vez
// e sempre devolve o estado da tela (janela da frente, impressão digital dHash, textos curtos lidos por Win32 e o
// tamanho da tela). O protocolo completo está em docs/PROTOCOLO.md.
//
// Travas, todas conferidas AQUI (o servidor também confere as dele):
//   1. Ícone na bandeja e faixa opcional ("Vesperian trabalhando neste computador — Parar"). Parar = não aceita mais
//      comandos até a pessoa clicar "Continuar"; o servidor recebe ok=false, erro="parado_na_tela".
//   2. Campo de senha (Edit com ES_PASSWORD ou caractere de senha): nunca é lido, e digitar/tecla com o foco nele são
//      recusados (erro="campo_de_senha"). Senha, certificado e captcha são sempre da pessoa ("Assumir").
//   3. Janela de terminal, PowerShell, Registro, Executar, Gerenciador de Tarefas ou console MMC (na frente ou no ponto
//      do clique): recusada (erro="janela_proibida"). Tecla win, Ctrl+Shift+Esc, Ctrl+Esc e Ctrl+Alt+Delete recusadas.
//   4. abrir_programa: um atalho de %LOCALAPPDATA%\Vesperian\atalhos\<nome>.lnk ou um programa INSTALADO achado pelo
//      nome no Menu Iniciar/Área de Trabalho (só alvo .exe, nunca terminal/registro/instalador/banco).
//   5. Só a própria sessão é fotografada, só o monitor principal.
//   6. Sessão sem tela (RDP desconectado/minimizado → foto preta): erro="sessao_sem_tela", sem agir.
//   7. Log local (%LOCALAPPDATA%\Vesperian\agente.log) só com tipo, id e resultado: nunca o texto digitado, o passe
//      ou a foto.
//   8. Passe e servidor guardados com DPAPI (CurrentUser) em %LOCALAPPDATA%\Vesperian\config.
//
// Coordenadas: tudo o que o servidor vê e manda está na ESCALA DA FOTO: escala = min(1, ladoMaximo / maior lado da tela
// real), ladoMaximo padrão 1568. O processo é DPI-aware por monitor.
//
// C# 5 (csc do .NET Framework 4, que já vem no Windows): sem $"", sem ?., sem nameof, sem async/await.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Vesperian Agent")]
[assembly: AssemblyProduct("Vesperian")]
[assembly: AssemblyCompany("Vesperian contributors")]
[assembly: AssemblyCopyright("MIT License - Vesperian contributors")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]

namespace Vesperian
{
    // ═════════════════════════════════════════════════════════════════════════
    //  Parte pura (sem Win32)
    // ═════════════════════════════════════════════════════════════════════════

    /// Escala da foto ↔ tela real (monitor principal, pixels físicos). Todo método tem a versão com "ladoMaximo" (o
    /// teto do lado maior daquele comando, 640..2576); sem ele vale 1568, como na versão 1.0.
    static class Escala
    {
        public const int LADO_MAXIMO_DA_FOTO = 1568;
        public const int LADO_MINIMO = 640;
        public const int LADO_MAXIMO = 2576;

        public static bool LadoValido(double lado)
        {
            return !double.IsNaN(lado) && lado >= LADO_MINIMO && lado <= LADO_MAXIMO;
        }

        public static double Fator(int larguraReal, int alturaReal)
        {
            return Fator(larguraReal, alturaReal, LADO_MAXIMO_DA_FOTO);
        }

        public static double Fator(int larguraReal, int alturaReal, int lado)
        {
            int maior = Math.Max(1, Math.Max(larguraReal, alturaReal));
            return maior <= lado ? 1.0 : (double)lado / maior;
        }

        /// Tamanho da foto (o espaço de coordenadas do servidor).
        public static Size DaFoto(int larguraReal, int alturaReal)
        {
            return DaFoto(larguraReal, alturaReal, LADO_MAXIMO_DA_FOTO);
        }

        public static Size DaFoto(int larguraReal, int alturaReal, int lado)
        {
            double f = Fator(larguraReal, alturaReal, lado);
            return new Size(Math.Max(1, (int)Math.Round(larguraReal * f)), Math.Max(1, (int)Math.Round(alturaReal * f)));
        }

        /// Ponto da foto → pixel real (limitado à tela).
        public static Point ParaReal(double xFoto, double yFoto, int larguraReal, int alturaReal)
        {
            return ParaReal(xFoto, yFoto, larguraReal, alturaReal, LADO_MAXIMO_DA_FOTO);
        }

        public static Point ParaReal(double xFoto, double yFoto, int larguraReal, int alturaReal, int lado)
        {
            double f = Fator(larguraReal, alturaReal, lado);
            int x = (int)Math.Round(xFoto / f);
            int y = (int)Math.Round(yFoto / f);
            return new Point(Math.Max(0, Math.Min(larguraReal - 1, x)), Math.Max(0, Math.Min(alturaReal - 1, y)));
        }

        /// Retângulo da foto → retângulo real (limitado à tela; vazio se não sobrar nada).
        public static Rectangle RegiaoReal(double x, double y, double l, double a, int larguraReal, int alturaReal)
        {
            return RegiaoReal(x, y, l, a, larguraReal, alturaReal, LADO_MAXIMO_DA_FOTO);
        }

        public static Rectangle RegiaoReal(double x, double y, double l, double a, int larguraReal, int alturaReal, int lado)
        {
            double f = Fator(larguraReal, alturaReal, lado);
            int x0 = (int)Math.Floor(x / f), y0 = (int)Math.Floor(y / f);
            int x1 = (int)Math.Ceiling((x + l) / f), y1 = (int)Math.Ceiling((y + a) / f);
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0);
            x1 = Math.Min(larguraReal, x1); y1 = Math.Min(alturaReal, y1);
            if (x1 <= x0 || y1 <= y0) return Rectangle.Empty;
            return new Rectangle(x0, y0, x1 - x0, y1 - y0);
        }

        /// Retângulo real → retângulo na escala do comando (o caminho de volta de RegiaoReal; vazio se não sobrar nada).
        public static Rectangle ParaEscala(Rectangle real, int larguraReal, int alturaReal, int lado)
        {
            Rectangle r = Rectangle.Intersect(real, new Rectangle(0, 0, larguraReal, alturaReal));
            if (r.Width <= 0 || r.Height <= 0) return Rectangle.Empty;
            double f = Fator(larguraReal, alturaReal, lado);
            int x0 = (int)Math.Floor(r.Left * f), y0 = (int)Math.Floor(r.Top * f);
            int x1 = (int)Math.Ceiling(r.Right * f), y1 = (int)Math.Ceiling(r.Bottom * f);
            Size foto = DaFoto(larguraReal, alturaReal, lado);
            x1 = Math.Min(x1, foto.Width);
            y1 = Math.Min(y1, foto.Height);
            if (x1 <= x0) x1 = Math.Min(foto.Width, x0 + 1);
            if (y1 <= y0) y1 = Math.Min(foto.Height, y0 + 1);
            if (x0 >= foto.Width) x0 = foto.Width - 1;
            if (y0 >= foto.Height) y0 = foto.Height - 1;
            return new Rectangle(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
        }

        /// Pixel real → coordenada absoluta do SendInput (0..65535 sobre o monitor principal).
        public static int Absoluto(int real, int tamanhoReal)
        {
            if (tamanhoReal <= 1) return 0;
            long v = ((long)real * 65535 + (tamanhoReal - 1) / 2) / (tamanhoReal - 1);
            return (int)Math.Max(0, Math.Min(65535, v));
        }
    }

    /// Impressão digital da tela: dHash de 64 bits (9×8 em tons de cinza, compara cada pixel com o vizinho da direita).
    static class Impressao
    {
        /// Média de cinza (0–255) por célula de uma área de uma imagem BGR de 24 bits. Pixels dentro de "apagar"
        /// contam como preto (a faixa do Vesperian não entra na impressão).
        public static int[] MediaPorCelula(byte[] bgr, int stride, int largura, int altura, Rectangle area,
            Rectangle apagar, int colunas, int linhas)
        {
            int[] soma = new int[colunas * linhas];
            int[] conta = new int[colunas * linhas];
            Rectangle a = Rectangle.Intersect(area, new Rectangle(0, 0, largura, altura));
            if (a.Width <= 0 || a.Height <= 0) return new int[colunas * linhas];
            // Amostra no máximo ~ 400 pontos por linha/coluna de célula: rápido numa tela 4K e determinístico.
            int passoX = Math.Max(1, a.Width / (colunas * 40));
            int passoY = Math.Max(1, a.Height / (linhas * 40));
            for (int y = a.Top; y < a.Bottom; y += passoY)
            {
                int cy = (int)((long)(y - a.Top) * linhas / a.Height);
                int linhaBase = y * stride;
                for (int x = a.Left; x < a.Right; x += passoX)
                {
                    int cx = (int)((long)(x - a.Left) * colunas / a.Width);
                    int cinza = 0;
                    if (!apagar.Contains(x, y))
                    {
                        int i = linhaBase + x * 3;
                        cinza = (bgr[i + 2] * 299 + bgr[i + 1] * 587 + bgr[i] * 114) / 1000;
                    }
                    int c = cy * colunas + cx;
                    soma[c] += cinza;
                    conta[c]++;
                }
            }
            int[] media = new int[colunas * linhas];
            for (int i = 0; i < media.Length; i++) media[i] = conta[i] == 0 ? 0 : soma[i] / conta[i];
            return media;
        }

        /// dHash: grade 9×8; bit = 1 quando a célula é mais clara que a da direita. Linha a linha, bit mais alto
        /// primeiro; 16 dígitos hexadecimais minúsculos.
        public static string DHash(int[] grade9x8)
        {
            ulong h = 0;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    h <<= 1;
                    if (grade9x8[y * 9 + x] > grade9x8[y * 9 + x + 1]) h |= 1UL;
                }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }

        public static string DaArea(byte[] bgr, int stride, int largura, int altura, Rectangle area, Rectangle apagar)
        {
            return DHash(MediaPorCelula(bgr, stride, largura, altura, area, apagar, 9, 8));
        }

        /// Distância de Hamming entre duas impressões (-1 se alguma for inválida).
        public static int Distancia(string a, string b)
        {
            ulong x, y;
            if (a == null || b == null || a.Length != 16 || b.Length != 16) return -1;
            if (!ulong.TryParse(a, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out x)) return -1;
            if (!ulong.TryParse(b, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out y)) return -1;
            ulong d = x ^ y;
            int n = 0;
            while (d != 0) { n++; d &= d - 1; }
            return n;
        }

        /// Tela toda preta (fora da faixa)? Sessão desconectada/minimizada no RDP devolve uma foto preta.
        public static bool TodaPreta(byte[] bgr, int stride, int largura, int altura, Rectangle apagar)
        {
            int[] g = MediaPorCelula(bgr, stride, largura, altura, new Rectangle(0, 0, largura, altura), apagar, 32, 18);
            foreach (int v in g) if (v > 6) return false;
            return true;
        }
    }

    /// Teclas e combinações aceitas ("ctrl+s", "alt+f4", "f5", "enter").
    static class Teclas
    {
        public const ushort VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;

        /// null = válida; senão o código do erro ("tecla_proibida" ou "tecla_desconhecida").
        public static string Interpretar(string combinacao, out List<ushort> modificadores, out ushort vk, out bool estendida)
        {
            modificadores = new List<ushort>();
            vk = 0;
            estendida = false;
            if (string.IsNullOrEmpty(combinacao) || combinacao.Length > 40) return "tecla_desconhecida";
            string c = combinacao.Trim().ToLowerInvariant().Replace(" ", "");
            string[] partes = c.Split('+');
            foreach (string p in partes)
                if (p == "win" || p == "windows" || p == "lwin" || p == "rwin" || p == "super" || p == "meta") return "tecla_proibida";
            bool ctrl = false, alt = false, shift = false;
            for (int i = 0; i < partes.Length - 1; i++)
            {
                string p = partes[i];
                if (p == "ctrl" || p == "control") { if (!ctrl) modificadores.Add(VK_CONTROL); ctrl = true; }
                else if (p == "alt") { if (!alt) modificadores.Add(VK_MENU); alt = true; }
                else if (p == "shift") { if (!shift) modificadores.Add(VK_SHIFT); shift = true; }
                else return "tecla_desconhecida";
            }
            string tecla = partes[partes.Length - 1];
            vk = Vk(tecla, out estendida);
            if (vk == 0) return "tecla_desconhecida";
            // Combinações que abrem o Gerenciador de Tarefas, o menu Iniciar ou a tela de segurança.
            if (ctrl && shift && vk == 0x1B) return "tecla_proibida";            // ctrl+shift+esc
            if (ctrl && !alt && !shift && vk == 0x1B) return "tecla_proibida";   // ctrl+esc
            if (ctrl && alt && vk == 0x2E) return "tecla_proibida";              // ctrl+alt+delete
            return null;
        }

        public static ushort Vk(string tecla, out bool estendida)
        {
            estendida = false;
            switch (tecla)
            {
                case "enter": return 0x0D;
                case "tab": return 0x09;
                case "esc": case "escape": return 0x1B;
                case "backspace": return 0x08;
                case "space": case "espaco": return 0x20;
                case "delete": case "del": estendida = true; return 0x2E;
                case "insert": estendida = true; return 0x2D;
                case "up": estendida = true; return 0x26;
                case "down": estendida = true; return 0x28;
                case "left": estendida = true; return 0x25;
                case "right": estendida = true; return 0x27;
                case "home": estendida = true; return 0x24;
                case "end": estendida = true; return 0x23;
                case "pageup": estendida = true; return 0x21;
                case "pagedown": estendida = true; return 0x22;
                case "minus": case "menos": return 0xBD; // zoom do navegador (Ctrl+minus)
                case "plus": case "mais": return 0xBB; // zoom do navegador (Ctrl+plus)
            }
            if (tecla.Length >= 2 && tecla.Length <= 3 && tecla[0] == 'f')
            {
                int n;
                if (int.TryParse(tecla.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 12)
                    return (ushort)(0x70 + n - 1);
                return 0;
            }
            if (tecla.Length == 1)
            {
                char ch = tecla[0];
                if (ch >= 'a' && ch <= 'z') return (ushort)char.ToUpperInvariant(ch);
                if (ch >= '0' && ch <= '9') return (ushort)ch;
            }
            return 0;
        }
    }

    /// A trajetória do mouse: em vez de pular de um ponto a outro, o ponteiro vai até
    /// o alvo numa curva leve, rápida (150 a 400 ms conforme a distância) e com começo e fim suaves.
    /// Só mostra o que a automação faz: nunca esconde. Desligável (VESPERIAN_MOUSE_VISIVEL=0).
    static class TrajetoriaDoMouse
    {
        public const int MIN_MS = 150;
        public const int MAX_MS = 400;
        public const int MAX_PONTOS = 40;
        public const int DISTANCIA_MINIMA = 8;
        public const double DISTANCIA_DO_TETO = 1500.0;

        /// 0 = perto demais para animar (o ponteiro só vai).
        public static int DuracaoMs(double distancia)
        {
            if (double.IsNaN(distancia) || distancia < DISTANCIA_MINIMA) return 0;
            double f = Math.Min(1.0, distancia / DISTANCIA_DO_TETO);
            return (int)Math.Round(MIN_MS + (MAX_MS - MIN_MS) * f);
        }

        /// Os pontos depois de "de" até "para" (o último é exatamente "para"). Curva de Bézier com um desvio lateral pequeno
        /// (no máximo 8% da distância e 40 px), tempo com começo e fim suaves.
        public static List<Point> Pontos(Point de, Point para)
        {
            List<Point> l = new List<Point>();
            double dx = para.X - de.X, dy = para.Y - de.Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d < DISTANCIA_MINIMA) { l.Add(para); return l; }
            int n = Math.Max(5, Math.Min(MAX_PONTOS, DuracaoMs(d) / 10));
            double desvio = Math.Min(d * 0.08, 40.0) * ((((de.X + de.Y + para.X + para.Y) & 1) == 0) ? 1.0 : -1.0);
            double cx = (de.X + para.X) / 2.0 + (-dy / d) * desvio;
            double cy = (de.Y + para.Y) / 2.0 + (dx / d) * desvio;
            for (int i = 1; i <= n; i++)
            {
                double t = (double)i / n;
                double e = t * t * (3.0 - 2.0 * t);
                double u = 1.0 - e;
                int x = (int)Math.Round(u * u * de.X + 2 * u * e * cx + e * e * para.X);
                int y = (int)Math.Round(u * u * de.Y + 2 * u * e * cy + e * e * para.Y);
                l.Add(new Point(x, y));
            }
            l[l.Count - 1] = para;
            return l;
        }

        /// A pausa entre dois pontos para a viagem durar "DuracaoMs".
        public static int PausaMs(double distancia, int pontos)
        {
            int ms = DuracaoMs(distancia);
            return pontos <= 0 ? 0 : Math.Max(1, ms / pontos);
        }
    }

    /// Onde o cursor atual é desenhado na foto (só na imagem que vai ao servidor e ao painel; nunca na captura usada para a
    /// impressão digital, para o cursor andando não parecer "a tela mudou").
    static class CursorNaFoto
    {
        /// O retângulo do ícone (canto = posição − ponto quente), cortado pela tela; vazio se ficou todo de fora.
        public static Rectangle Area(Point cursor, Point pontoQuente, Size icone, Size tela)
        {
            Rectangle r = new Rectangle(cursor.X - pontoQuente.X, cursor.Y - pontoQuente.Y, icone.Width, icone.Height);
            r.Intersect(new Rectangle(0, 0, tela.Width, tela.Height));
            return r.Width <= 0 || r.Height <= 0 ? Rectangle.Empty : r;
        }

        /// A setinha de reserva (quando o Windows não entrega o ícone), com a ponta em "ponta".
        public static Point[] SetaPadrao(Point ponta)
        {
            return new Point[]
            {
                new Point(ponta.X, ponta.Y), new Point(ponta.X, ponta.Y + 17), new Point(ponta.X + 4, ponta.Y + 13),
                new Point(ponta.X + 7, ponta.Y + 20), new Point(ponta.X + 10, ponta.Y + 19), new Point(ponta.X + 7, ponta.Y + 12),
                new Point(ponta.X + 12, ponta.Y + 12)
            };
        }
    }

    /// O realce do clique: um anel colorido que cresce e some, numa janela em camada transparente que não recebe clique.
    /// Aqui só a parte pura (estilos, animação, validação da cor e do nome); a janela está em JanelaDoRealce.
    static class RealceDoClique
    {
        public const int WS_EX_LAYERED = 0x00080000, WS_EX_TRANSPARENT = 0x00000020, WS_EX_TOPMOST = 0x00000008,
            WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000;
        /// LAYERED | TRANSPARENT | TOPMOST | TOOLWINDOW | NOACTIVATE: a janela deixa o clique passar e nunca rouba o foco.
        public const int ESTILO_EX = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        public const int QUADROS = 12;
        public const int INTERVALO_MS = 25;
        public const int RAIO_MIN = 8;
        public const int RAIO_MAX = 32;
        public const int LARGURA = 180;
        public const int ALTURA = 110;
        /// O violeta da marca, quando o agente não manda cor (um agente só).
        public static readonly Color COR_PADRAO = Color.FromArgb(0x8B, 0x6C, 0xFF);

        public static int Raio(int quadro)
        {
            int q = Math.Max(0, Math.Min(QUADROS, quadro));
            return RAIO_MIN + (RAIO_MAX - RAIO_MIN) * q / QUADROS;
        }

        /// 0..255: forte no começo, some no fim.
        public static int Alfa(int quadro)
        {
            int q = Math.Max(0, Math.Min(QUADROS, quadro));
            return 230 - 230 * q / QUADROS;
        }

        /// "#RRGGBB" exato; qualquer outra coisa volta ao padrão (a cor vem do servidor: nunca confiar no formato).
        public static Color CorValida(string hex, Color padrao)
        {
            if (hex == null || hex.Length != 7 || hex[0] != '#') return padrao;
            int v = 0;
            for (int i = 1; i < 7; i++)
            {
                int d = "0123456789abcdef".IndexOf(char.ToLowerInvariant(hex[i]));
                if (d < 0) return padrao;
                v = v * 16 + d;
            }
            return Color.FromArgb((v >> 16) & 255, (v >> 8) & 255, v & 255);
        }

        /// O nome ao lado do ponteiro: letras, números e espaço, até 12 caracteres.
        public static string NomeCurto(string nome)
        {
            if (string.IsNullOrEmpty(nome)) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (char ch in nome)
            {
                if (char.IsLetterOrDigit(ch) || ch == ' ') sb.Append(ch);
                if (sb.Length >= 12) break;
            }
            return sb.ToString().Trim();
        }
    }

    /// Um comando do servidor (contrato §5).
    class Comando
    {
        public static readonly string[] TIPOS = new string[]
        {
            "foto", "clicar", "digitar", "tecla", "rolar", "esperar", "esperar_janela", "abrir_programa", "conferir", "parar",
            "arrastar", "mover", "botao_do_mouse", "cursor", "alvo", "ler_janela", "area_de_transferencia", "colar",
            "arquivos", "esperar_estavel", "janelas", "ativar_janela",
            "abrir_site", "trocar_janela",
            "elementos", "clicar_elemento",
            "apontar",
        };

        public string Id;
        public string Tipo;
        public Dictionary<string, object> Args;

        /// null = comando inválido (sem id ou sem tipo). Tipo fora da lista vira Comando com Tipo desconhecido (o
        /// resultado leva erro="comando_desconhecido").
        public static Comando Ler(Dictionary<string, object> o)
        {
            if (o == null) return null;
            string id = RegrasDoNavegador.Texto(o, "id");
            string tipo = RegrasDoNavegador.Texto(o, "tipo");
            if (string.IsNullOrEmpty(id) || id.Length > 100 || string.IsNullOrEmpty(tipo)) return null;
            Comando c = new Comando();
            c.Id = id;
            c.Tipo = tipo;
            object a;
            c.Args = o.TryGetValue("args", out a) ? (a as Dictionary<string, object>) : null;
            if (c.Args == null) c.Args = new Dictionary<string, object>();
            return c;
        }

        public bool Conhecido { get { return Array.IndexOf(TIPOS, Tipo) >= 0; } }
    }

    class InfoJanela
    {
        public IntPtr Handle;
        public string Titulo = "";
        public string Classe = "";
        public string Processo = "";
        public bool DesteProcesso;
    }

    /// Programas instalados achados pelo nome. Código puro: o que é e o que nunca é aberto.
    static class ProgramasInstalados
    {
        public const int OPCOES_MAXIMAS = 5;
        public const int SUGESTOES_MAXIMAS = 40;

        /// Nomes (frases inteiras de palavras) que nunca abrem: terminais, registro, execução, contas e segurança do
        /// Windows, instaladores, o próprio Vesperian e bancos.
        static readonly string[] NomesSensiveis = new string[]
        {
            "cmd", "powershell", "windows powershell", "pwsh", "prompt de comando", "command prompt", "terminal",
            "windows terminal", "wsl", "bash", "conhost", "mintty", "regedit", "editor do registro", "registry editor",
            "gerenciador de tarefas", "task manager", "executar", "run", "mmc", "console de gerenciamento",
            "painel de controle", "control panel", "contas de usuario", "user accounts", "seguranca do windows",
            "windows security", "central de seguranca", "controle de conta de usuario", "servicos", "services",
            "visualizador de eventos", "event viewer", "agendador de tarefas", "task scheduler", "gerenciamento do computador",
            "computer management", "gerenciador de dispositivos", "device manager", "gerenciamento de disco",
            "instalador", "installer", "setup", "desinstalar", "uninstall", "msiexec",
            "vesperian",
            "banco", "bank", "banking", "internet banking", "itau", "bradesco", "santander", "nubank", "sicoob", "sicredi",
            "pagseguro", "pagbank", "picpay", "mercado pago", "mercadopago", "paypal", "safra", "banrisul", "caixa economica",
            "banco do brasil", "bankline", "conectividade social",
            "python", "idle", "pythonw", "node", "nodejs", "java", "ssh", "telnet", "putty", "mstsc", "psexec",
            "area de trabalho remota", "remote desktop connection", "ruby", "perl", "php"
        };

        /// Nome do .exe de destino (sem extensão, minúsculo) que nunca abre.
        static readonly string[] AlvosSensiveis = new string[]
        {
            "msiexec", "control", "rundll32", "runas", "schtasks", "reg", "net", "net1", "sc", "taskkill", "takeown",
            "icacls", "cacls", "bcdedit", "diskpart", "format", "vssadmin", "wmic", "certutil", "bitsadmin", "regsvr32",
            "installutil", "msconfig", "gpedit", "secpol", "lusrmgr", "compmgmt", "eventvwr", "services", "taskschd",
            "devmgmt", "diskmgmt",
            // interpretadores e clientes remotos: abrir um deles equivale a abrir um terminal.
            // java/javaw ficaram DE FORA: muitos sistemas de empresa são aplicações
            // Java e seus atalhos apontam para javaw.exe/java.exe. Nenhum dos dois é um console interativo (o REPL é o
            // jshell, que segue bloqueado), então abrir um atalho desses é abrir o programa, não um terminal.
            "python", "pythonw", "py", "pyw", "idle", "node", "nodejs", "deno", "bun", "jshell", "ruby", "perl",
            "php", "lua", "rscript", "ssh", "sftp", "scp", "telnet", "ftp", "putty", "plink", "mstsc", "psexec", "psexec64",
            "curl", "wget", "explorer", "winrs", "wscript", "cscript", "mshta", "powershell_ise", "bash", "wsl"
        };

        static readonly string[] TrechosDeAlvoSensivel = new string[]
        {
            "setup", "install", "unins", "vesperian", "python", "pypy", "jython"
        };

        static string Frase(string texto)
        {
            StringBuilder sb = new StringBuilder(" ");
            bool espaco = true;
            foreach (char ch in RegrasDoNavegador.Normalizar(texto ?? ""))
            {
                if (char.IsLetterOrDigit(ch)) { sb.Append(ch); espaco = false; }
                else if (!espaco) { sb.Append(' '); espaco = true; }
            }
            if (!espaco) sb.Append(' ');
            return sb.ToString();
        }

        /// O NOME (do atalho ou do pedido) é de algo que nunca se abre?
        public static bool NomeSensivel(string nome)
        {
            string f = Frase(nome);
            foreach (string n in NomesSensiveis)
                if (f.IndexOf(" " + n + " ", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// O destino (caminho do .exe) é aceito? Só .exe, fora da lista sensível.
        public static bool AlvoAceito(string alvo)
        {
            if (string.IsNullOrEmpty(alvo)) return false;
            string a = alvo.Trim().Trim('"');
            if (!a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            string baseNome = a;
            int p = Math.Max(a.LastIndexOf('\\'), a.LastIndexOf('/'));
            if (p >= 0) baseNome = a.Substring(p + 1);
            baseNome = baseNome.Substring(0, baseNome.Length - 4).ToLowerInvariant();
            foreach (string x in Travas.ProcessosProibidos) if (baseNome == x) return false;
            foreach (string x in AlvosSensiveis) if (baseNome == x) return false;
            foreach (string x in TrechosDeAlvoSensivel) if (baseNome.IndexOf(x, StringComparison.Ordinal) >= 0) return false;
            return true;
        }

        static List<string> Palavras(string texto)
        {
            List<string> l = new List<string>();
            foreach (string p in Frase(texto).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) l.Add(p);
            return l;
        }

        /// 0 = não bate; 200 = nome igual; senão 20..100 (quanto mais curto o nome, melhor). Cada palavra do pedido tem que
        /// ser o começo de alguma palavra do nome ("chrome" acha "Google Chrome"; "excel" acha "Microsoft Excel").
        public static int Pontuar(string pedido, string nome)
        {
            List<string> pe = Palavras(pedido);
            List<string> no = Palavras(nome);
            if (pe.Count == 0 || no.Count == 0) return 0;
            foreach (string p in pe)
            {
                bool achou = false;
                foreach (string n in no) if (n.StartsWith(p, StringComparison.Ordinal)) { achou = true; break; }
                if (!achou) return 0;
            }
            string juntoPedido = string.Join(" ", pe.ToArray());
            string juntoNome = string.Join(" ", no.ToArray());
            if (juntoPedido == juntoNome) return 200;
            int nota = 100 - Math.Min(80, Math.Abs(juntoNome.Length - juntoPedido.Length));
            return nota < 20 ? 20 : nota;
        }

        /// Os atalhos que batem com o pedido, do melhor para o pior, sem nome repetido, só os de alvo aceito.
        /// "descartouSensivel": algo batia mas era sensível/de alvo recusado.
        public static List<AtalhoInstalado> Candidatos(string pedido, List<AtalhoInstalado> todos,
            Func<string, string> alvoDoAtalho, out bool descartouSensivel)
        {
            bool semAlvo;
            return Candidatos(pedido, todos, alvoDoAtalho, out descartouSensivel, out semAlvo);
        }

        /// "semAlvo": algo batia com o nome mas o atalho não tem alvo legível (ex.: atalho "advertised" do Windows Installer).
        public static List<AtalhoInstalado> Candidatos(string pedido, List<AtalhoInstalado> todos,
            Func<string, string> alvoDoAtalho, out bool descartouSensivel, out bool semAlvo)
        {
            descartouSensivel = false;
            semAlvo = false;
            List<KeyValuePair<int, AtalhoInstalado>> bateu = new List<KeyValuePair<int, AtalhoInstalado>>();
            HashSet<string> vistos = new HashSet<string>();
            foreach (AtalhoInstalado a in todos)
            {
                if (a == null || string.IsNullOrEmpty(a.Nome) || string.IsNullOrEmpty(a.Caminho)) continue;
                int nota = Pontuar(pedido, a.Nome);
                if (nota == 0) continue;
                if (NomeSensivel(a.Nome)) { descartouSensivel = true; continue; }
                string chave = RegrasDoNavegador.Normalizar(a.Nome).Trim();
                if (vistos.Contains(chave)) continue;
                string alvo = null;
                try { alvo = alvoDoAtalho(a.Caminho); } catch (Exception) { }
                if (string.IsNullOrEmpty(alvo)) { semAlvo = true; continue; }
                if (!AlvoAceito(alvo))
                {
                    // alvo que não é .exe (script, pasta, documento) só some; .exe da lista sensível conta como recusado
                    if (!string.IsNullOrEmpty(alvo) && alvo.Trim().Trim('"').EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        descartouSensivel = true;
                    continue;
                }
                vistos.Add(chave);
                bateu.Add(new KeyValuePair<int, AtalhoInstalado>(nota, a));
            }
            bateu.Sort(delegate(KeyValuePair<int, AtalhoInstalado> x, KeyValuePair<int, AtalhoInstalado> y)
            {
                int c = y.Key.CompareTo(x.Key);
                return c != 0 ? c : string.Compare(x.Value.Nome, y.Value.Nome, StringComparison.OrdinalIgnoreCase);
            });
            List<AtalhoInstalado> r = new List<AtalhoInstalado>();
            foreach (KeyValuePair<int, AtalhoInstalado> k in bateu) r.Add(k.Value);
            return r;
        }

        /// Até {limite} nomes de programas instalados (sem repetir, fora os sensíveis), em ordem alfabética. Serve para
        /// SUGERIR quando o nome pedido não bate com nada: a I.A escolhe o nome certo da lista em vez de repetir o chute
        /// (ex.: pediu "planilha" mas o atalho é "Excel"). Só nomes, sem caminho (nada de dado do PC vaza).
        public static List<string> Nomes(List<AtalhoInstalado> todos, int limite)
        {
            List<string> r = new List<string>();
            HashSet<string> vistos = new HashSet<string>();
            foreach (AtalhoInstalado a in todos)
            {
                if (a == null || string.IsNullOrEmpty(a.Nome)) continue;
                if (NomeSensivel(a.Nome)) continue;
                string chave = RegrasDoNavegador.Normalizar(a.Nome).Trim();
                if (chave.Length == 0 || vistos.Contains(chave)) continue;
                vistos.Add(chave);
                r.Add(a.Nome.Trim());
            }
            r.Sort(delegate(string x, string y) { return string.Compare(x, y, StringComparison.OrdinalIgnoreCase); });
            if (r.Count > limite) r = r.GetRange(0, limite);
            return r;
        }

        /// O que abrir sem perguntar: o único candidato ou o de nome IGUAL ao pedido (se for só um). null = dúvida.
        public static AtalhoInstalado Escolha(string pedido, List<AtalhoInstalado> candidatos)
        {
            if (candidatos.Count == 1) return candidatos[0];
            AtalhoInstalado igual = null;
            foreach (AtalhoInstalado a in candidatos)
            {
                if (Pontuar(pedido, a.Nome) == 200)
                {
                    if (igual != null) return null;
                    igual = a;
                }
            }
            return igual;
        }
    }

    /// Travas pela janela (lista fixa, lista fixa).
    static class Travas
    {
        public static readonly string[] ProcessosProibidos = new string[]
        {
            "cmd", "powershell", "pwsh", "powershell_ise", "windowsterminal", "wt", "conhost", "openconsole", "regedit",
            "regedt32", "mmc", "taskmgr", "bash", "wsl", "mintty", "wscript", "cscript", "mshta"
        };

        public static readonly string[] TitulosProibidos = new string[]
        {
            "powershell", "prompt de comando", "command prompt", "windows terminal", "editor do registro", "registry editor",
            "gerenciador de tarefas", "task manager"
        };

        public static readonly string[] ClassesProibidas = new string[] { "consolewindowclass", "cascadia_hosting_window_class", "taskmanagerwindow", "regedit_regedit" };

        /// null = pode agir nessa janela.
        public static string MotivoDaJanela(InfoJanela j)
        {
            if (j == null) return null;
            string processo = (j.Processo ?? "").ToLowerInvariant();
            if (processo.EndsWith(".exe")) processo = processo.Substring(0, processo.Length - 4);
            string titulo = RegrasDoNavegador.Normalizar(j.Titulo ?? "").Trim();
            string classe = (j.Classe ?? "").ToLowerInvariant();
            foreach (string p in ProcessosProibidos) if (processo == p) return "janela_proibida";
            foreach (string c in ClassesProibidas) if (classe == c) return "janela_proibida";
            if (titulo == "executar" || titulo == "run") return "janela_proibida";
            foreach (string t in TitulosProibidos) if (titulo.Contains(t)) return "janela_proibida";
            return null;
        }

        /// Classe de caixa de texto (Edit do Windows, TEdit do Delphi, WindowsForms10.EDIT, RichEdit...).
        public static bool ClasseDeTexto(string classe)
        {
            return !string.IsNullOrEmpty(classe) && classe.ToLowerInvariant().Contains("edit");
        }

        /// Controle cujo texto É o valor digitado (caixa de texto, lista suspensa editável, memo): o "alvo" nunca lê o
        /// texto da janela desses (só o nome da acessibilidade).
        public static bool ClasseComValor(string classe)
        {
            if (string.IsNullOrEmpty(classe)) return false;
            string c = classe.ToLowerInvariant();
            return c.Contains("edit") || c.Contains("combobox") || c.Contains("memo") || c.Contains("scintilla") || c.Contains("richedit");
        }

        /// ES_PASSWORD (0x20) só vale em caixa de texto; EM_GETPASSWORDCHAR ≠ 0 também marca senha (TEdit do Delphi).
        public static bool PareceCampoDeSenha(string classe, int estilo, int caractereDeSenha)
        {
            if (!ClasseDeTexto(classe)) return false;
            return (estilo & 0x20) != 0 || caractereDeSenha != 0;
        }

        /// Nome de atalho aceito: letras, números, espaço, ponto, hífen e sublinhado (sem caminho), até 60.
        public static bool NomeDeAtalhoValido(string nome)
        {
            if (string.IsNullOrEmpty(nome) || nome.Length > 60 || nome.Trim() != nome || nome.StartsWith(".")) return false;
            if (nome.Contains("..")) return false;
            foreach (char c in nome)
                if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_' || c == '.')) return false;
            return true;
        }

        /// Nome de programa pedido (instalado, como "Notepad++" ou "Adobe Acrobat (64-bit)"): texto livre até 80 caracteres,
        /// sem caracteres de controle nem de caminho (barras, dois-pontos) ou de curinga. Só o atalho CADASTRADO usa o
        /// NomeDeAtalhoValido, mais estrito.
        public static bool NomeDeProgramaValido(string nome)
        {
            if (string.IsNullOrEmpty(nome) || nome.Length > 80 || nome.Trim() != nome || nome.Contains("..")) return false;
            foreach (char c in nome)
                if (char.IsControl(c) || c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|') return false;
            return true;
        }

        /// Endereço do servidor aceito: https://..., ou http:// só na própria máquina ou em rede privada (a VM do VirtualBox
        /// enxerga o computador em 10.0.2.2). Devolve sem a barra final.
        public static string ServidorValido(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            url = url.Trim().TrimEnd('/');
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return null;
            if (!string.IsNullOrEmpty(u.Query) || !string.IsNullOrEmpty(u.Fragment) || !string.IsNullOrEmpty(u.UserInfo)) return null;
            if (u.Scheme == "https") return url;
            if (u.Scheme == "http" && (u.Host == "localhost" || u.Host == "[::1]" || EnderecoPrivado(u.Host))) return url;
            return null;
        }

        static bool EnderecoPrivado(string host)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(host, out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            byte[] b = ip.GetAddressBytes();
            return b[0] == 127 || b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
        }

        public static bool PasseValido(string passe)
        {
            if (string.IsNullOrEmpty(passe) || !passe.StartsWith("agt_") || passe.Length < 12 || passe.Length > 200) return false;
            foreach (char c in passe)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return false;
            return true;
        }

        /// Texto curto lido da janela: sem controle, espaços juntados, até 80 caracteres.
        public static string TextoCurto(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            bool espaco = false;
            foreach (char c in s)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) { espaco = sb.Length > 0; continue; }
                if (espaco) { sb.Append(' '); espaco = false; }
                sb.Append(c);
                if (sb.Length >= 80) break;
            }
            return sb.ToString();
        }
    }

    // ── Pasta de entregas ──

    /// Regra do nome de arquivo da pasta de entregas: só o nome (nunca caminho), lista fechada de extensões.
    static class NomeDeArquivo
    {
        public const int TAMANHO_MAXIMO = 200;

        public static readonly string[] EXTENSOES = new string[]
        {
            "pdf", "xlsx", "xls", "csv", "txt", "xml", "json", "docx", "doc", "rtf", "odt", "ods", "png", "jpg", "jpeg", "zip", "ofx"
        };

        static readonly string[] RESERVADOS = new string[]
        {
            "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        /// Só o nome do arquivo: sem \ / : * ? " < > |, sem controle, sem "..", sem espaço no começo, sem ponto/espaço no
        /// fim, sem nome reservado do Windows (com ou sem extensão), até 200 letras.
        public static bool Valido(string nome)
        {
            if (string.IsNullOrEmpty(nome) || nome.Length > TAMANHO_MAXIMO) return false;
            if (nome[0] == ' ') return false;
            char ultimo = nome[nome.Length - 1];
            if (ultimo == '.' || ultimo == ' ') return false;
            if (nome.Contains("..")) return false;
            foreach (char c in nome)
            {
                if (c < 0x20) return false;
                switch (c)
                {
                    case '\\': case '/': case ':': case '*': case '?': case '"': case '<': case '>': case '|': return false;
                }
            }
            int ponto = nome.IndexOf('.');
            string raiz = (ponto >= 0 ? nome.Substring(0, ponto) : nome).TrimEnd(' ').ToUpperInvariant();
            foreach (string r in RESERVADOS) if (raiz == r) return false;
            return true;
        }

        /// Extensão da lista fechada (sem diferenciar maiúsculas). Sem extensão = não.
        public static bool ExtensaoPermitida(string nome)
        {
            if (string.IsNullOrEmpty(nome)) return false;
            int ponto = nome.LastIndexOf('.');
            if (ponto < 0 || ponto == nome.Length - 1) return false;
            string ext = nome.Substring(ponto + 1).ToLowerInvariant();
            return Array.IndexOf(EXTENSOES, ext) >= 0;
        }
    }

    class ArquivoEntregue
    {
        public string Nome;
        public long Bytes;
        public DateTime ModificadoEmUtc;
        public bool PodeLer;
    }

    /// A pasta de entregas: UMA pasta fixa onde o Vesperian salva (pelo próprio sistema) o que deve ser entregue. Só enxerga
    /// os arquivos DIRETAMENTE nela. Nunca abre nem executa; só lê bytes, lista e MOVE para Entregues\AAAA-MM. Nada é
    /// apagado nem escrito. Cada método devolve null (deu certo) ou o código do erro do contrato.
    class PastaDeEntregas
    {
        public const int LISTA_MAXIMA = 200;
        public const int LEITURA_MINIMA = 1024;
        public const int LEITURA_PADRAO = 262144;
        public const int LEITURA_MAXIMA = 524288;
        public const long ARQUIVO_MAXIMO = 20L * 1024 * 1024;
        public const string ARQUIVADOS = "Entregues";

        readonly string _pasta;

        PastaDeEntregas(string pasta) { _pasta = pasta; }

        public string Caminho { get { return _pasta; } }

        /// Caminho absoluto sem barra no fim (menos a raiz de um disco). null = inválido. Aceita aspas em volta ou sobrando
        /// no fim (sobra de "D:\\Entregas\\" numa linha de comando) e recusa: caminho de rede (UNC ou unidade de rede, que pode
        /// travar a abertura), raiz de unidade, Windows, Arquivos de Programas, ProgramData, o perfil inteiro e quem o contém,
        /// a pasta de dados do próprio agente e a do executável (e o que há dentro dessas).
        public static string Normalizar(string caminho)
        {
            if (string.IsNullOrEmpty(caminho)) return null;
            try
            {
                string t = caminho.Trim().Trim('"').Trim();
                if (t.Length == 0 || t.Length > 240 || t.IndexOf('\0') >= 0 || !Path.IsPathRooted(t)) return null;
                if (t.StartsWith("\\\\") || t.StartsWith("//")) return null; // UNC: pode travar a abertura
                string cheio = Path.GetFullPath(t);
                string sem = SemBarraFinal(cheio);
                if (EhPastaPerigosa(sem)) return null;
                return sem;
            }
            catch (Exception) { return null; }
        }

        static string Barra(string p)
        {
            p = p.Replace('/', '\\');
            return p.EndsWith("\\") ? p : p + "\\";
        }

        /// p == baseDir ou está dentro de baseDir.
        static bool EstaEmOuDentro(string p, string baseDir)
        {
            return Barra(p).StartsWith(Barra(baseDir), StringComparison.OrdinalIgnoreCase);
        }

        static string Ambiente(string nome)
        {
            try
            {
                string v = Environment.GetEnvironmentVariable(nome);
                if (string.IsNullOrEmpty(v) || !Path.IsPathRooted(v)) return null;
                return Path.GetFullPath(v);
            }
            catch (Exception) { return null; }
        }

        static bool EhPastaPerigosa(string p)
        {
            try
            {
                string raiz = Path.GetPathRoot(p);
                if (!string.IsNullOrEmpty(raiz) && Barra(p) == Barra(raiz)) return true; // raiz de unidade
                if (raiz != null && raiz.Length >= 2 && raiz[1] == ':')
                {
                    try { if (new DriveInfo(raiz.Substring(0, 1)).DriveType == DriveType.Network) return true; }
                    catch (Exception) { }
                }
                // Dentro destas, nunca (e as próprias).
                string[] fechadas = { Ambiente("SystemRoot"), Ambiente("windir"), Ambiente("ProgramFiles"), Ambiente("ProgramFiles(x86)"),
                                      Ambiente("ProgramW6432"), Ambiente("ProgramData") };
                foreach (string f in fechadas)
                    if (f != null && EstaEmOuDentro(p, f)) return true;
                // O perfil inteiro e quem o contém (C:\Users, C:\): o perfil dentro da pasta p.
                string perfil = Ambiente("USERPROFILE");
                if (perfil != null && EstaEmOuDentro(perfil, p)) return true;
                // A pasta de dados do agente (config, atalhos, log) e a do executável.
                string local = Ambiente("LOCALAPPDATA");
                if (local != null && EstaEmOuDentro(p, Path.Combine(local, "Vesperian"))) return true;
                try
                {
                    string exe = Path.GetDirectoryName(Path.GetFullPath(System.Reflection.Assembly.GetExecutingAssembly().Location));
                    if (!string.IsNullOrEmpty(exe) && EstaEmOuDentro(p, exe)) return true;
                }
                catch (Exception) { }
                return false;
            }
            catch (Exception) { return true; }
        }

        static string SemBarraFinal(string p)
        {
            if (p == null) return null;
            string raiz = null;
            try { raiz = Path.GetPathRoot(p); } catch (Exception) { }
            while (p.Length > 1 && (p.EndsWith("\\") || p.EndsWith("/")) && (raiz == null || p.Length > raiz.Length))
                p = p.Substring(0, p.Length - 1);
            return p;
        }

        static bool EhAtalho(string caminho)
        {
            return (File.GetAttributes(caminho) & FileAttributes.ReparsePoint) != 0;
        }

        /// Cria a pasta se não existir e confere que é uma pasta de verdade (não atalho/junção) e legível. null = não deu.
        public static PastaDeEntregas Preparar(string caminho, out string erro)
        {
            erro = null;
            string cheio = Normalizar(caminho);
            if (cheio == null) { erro = "pasta_indisponivel"; return null; }
            try
            {
                if (File.Exists(cheio)) { erro = "pasta_indisponivel"; return null; }
                if (!Directory.Exists(cheio)) Directory.CreateDirectory(cheio);
                if (!Directory.Exists(cheio) || EhAtalho(cheio)) { erro = "pasta_indisponivel"; return null; }
                Directory.GetFiles(cheio); // legível?
            }
            catch (Exception) { erro = "pasta_indisponivel"; return null; }
            return new PastaDeEntregas(cheio);
        }

        /// A pasta ainda é uma pasta de verdade (não virou atalho/junção, não sumiu).
        string ConferirRaiz()
        {
            try
            {
                if (!Directory.Exists(_pasta) || EhAtalho(_pasta)) return "pasta_indisponivel";
                return null;
            }
            catch (Exception) { return "pasta_indisponivel"; }
        }

        /// Nome + extensão + caminho resolvido DIRETAMENTE dentro da pasta.
        string Resolver(string nome, out string completo)
        {
            completo = null;
            if (!NomeDeArquivo.Valido(nome)) return "argumentos_invalidos";
            if (!NomeDeArquivo.ExtensaoPermitida(nome)) return "tipo_nao_permitido";
            string raiz = ConferirRaiz();
            if (raiz != null) return raiz;
            try
            {
                string c = Path.GetFullPath(Path.Combine(_pasta, nome));
                string dir = SemBarraFinal(Path.GetDirectoryName(c));
                if (dir == null || !string.Equals(dir, _pasta, StringComparison.OrdinalIgnoreCase)) return "argumentos_invalidos";
                completo = c;
                return null;
            }
            catch (Exception) { return "argumentos_invalidos"; }
        }

        /// O arquivo existe, é arquivo (não pasta) e não é atalho/junção.
        static string ConferirArquivo(string completo)
        {
            try
            {
                if (Directory.Exists(completo)) return "arquivo_nao_encontrado";
                if (!File.Exists(completo)) return "arquivo_nao_encontrado";
                if (EhAtalho(completo)) return "tipo_nao_permitido";
                return null;
            }
            catch (Exception) { return "arquivo_nao_encontrado"; }
        }

        /// Do mais novo para o mais antigo, até 200. Só arquivos diretamente na pasta (sem subpastas, atalhos, ocultos
        /// nem de sistema: o Excel deixa "~$x.xlsx" oculto enquanto o arquivo está aberto).
        public string Listar(out List<ArquivoEntregue> lista, out bool truncado)
        {
            lista = new List<ArquivoEntregue>();
            truncado = false;
            string raiz = ConferirRaiz();
            if (raiz != null) return raiz;
            try
            {
                List<ArquivoEntregue> todos = new List<ArquivoEntregue>();
                foreach (FileInfo f in new DirectoryInfo(_pasta).GetFiles())
                {
                    FileAttributes a = f.Attributes;
                    if ((a & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    ArquivoEntregue e = new ArquivoEntregue();
                    e.Nome = f.Name;
                    e.Bytes = f.Length;
                    e.ModificadoEmUtc = f.LastWriteTimeUtc;
                    e.PodeLer = NomeDeArquivo.Valido(f.Name) && NomeDeArquivo.ExtensaoPermitida(f.Name);
                    todos.Add(e);
                }
                todos.Sort(delegate(ArquivoEntregue x, ArquivoEntregue y)
                {
                    int c = y.ModificadoEmUtc.CompareTo(x.ModificadoEmUtc);
                    return c != 0 ? c : string.CompareOrdinal(x.Nome, y.Nome);
                });
                if (todos.Count > LISTA_MAXIMA) { truncado = true; todos.RemoveRange(LISTA_MAXIMA, todos.Count - LISTA_MAXIMA); }
                lista = todos;
                return null;
            }
            catch (Exception) { lista = new List<ArquivoEntregue>(); return "pasta_indisponivel"; }
        }

        /// Um pedaço (até "maximo" bytes a partir de "inicio"). Lê com compartilhamento total: o sistema pode ainda estar
        /// com o arquivo aberto; travado de verdade = arquivo_em_uso. inicio além do fim = pedaço vazio com fim.
        public string Ler(string nome, long inicio, int maximo, out byte[] pedaco, out long total, out bool fim, out DateTime modificadoUtc)
        {
            pedaco = new byte[0];
            total = 0;
            fim = true;
            modificadoUtc = DateTime.MinValue;
            if (inicio < 0 || maximo < LEITURA_MINIMA || maximo > LEITURA_MAXIMA) return "argumentos_invalidos";
            string completo;
            string erro = Resolver(nome, out completo);
            if (erro != null) return erro;
            erro = ConferirArquivo(completo);
            if (erro != null) return erro;
            try
            {
                FileInfo fi = new FileInfo(completo);
                if (fi.Length > ARQUIVO_MAXIMO) return "arquivo_grande";
                modificadoUtc = fi.LastWriteTimeUtc;
                using (FileStream fs = new FileStream(completo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    total = fs.Length;
                    if (total > ARQUIVO_MAXIMO) return "arquivo_grande";
                    if (inicio >= total) { fim = true; return null; }
                    fs.Seek(inicio, SeekOrigin.Begin);
                    int quer = (int)Math.Min((long)maximo, total - inicio);
                    byte[] buf = new byte[quer];
                    int lidos = 0;
                    while (lidos < quer)
                    {
                        int n = fs.Read(buf, lidos, quer - lidos);
                        if (n <= 0) break;
                        lidos += n;
                    }
                    if (lidos < quer) Array.Resize(ref buf, lidos);
                    pedaco = buf;
                    fim = inicio + lidos >= total;
                    return null;
                }
            }
            catch (FileNotFoundException) { return "arquivo_nao_encontrado"; }
            catch (DirectoryNotFoundException) { return "arquivo_nao_encontrado"; }
            catch (IOException) { return "arquivo_em_uso"; }
            catch (UnauthorizedAccessException) { return "arquivo_em_uso"; }
            catch (Exception) { return "arquivo_em_uso"; }
        }

        /// A subpasta da tarefa: só letras sem acento, números e hífen (o id da tarefa), até 40.
        public static bool PastaDaTarefaValida(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length > 40) return false;
            foreach (char c in p)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-')) return false;
            return true;
        }

        public string Arquivar(string nome, DateTime agora, out string arquivadoEm)
        {
            arquivadoEm = null;
            string completo;
            string erro = Resolver(nome, out completo);
            if (erro != null) return erro;
            erro = ConferirArquivo(completo);
            if (erro != null) return erro;
            try
            {
                string entregues = Path.Combine(_pasta, ARQUIVADOS);
                string mes = agora.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                string destinoDir = Path.Combine(entregues, mes);
                foreach (string d in new string[] { entregues, destinoDir })
                {
                    if (File.Exists(d)) return "pasta_indisponivel";
                    if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                    if (!Directory.Exists(d) || EhAtalho(d)) return "pasta_indisponivel";
                }
                string baseNome = Path.GetFileNameWithoutExtension(nome);
                string ext = Path.GetExtension(nome);
                string final = nome;
                string destino = Path.Combine(destinoDir, final);
                for (int n = 2; File.Exists(destino) || Directory.Exists(destino); n++)
                {
                    if (n > 10000) return "pasta_indisponivel";
                    final = baseNome + "-" + n.ToString(CultureInfo.InvariantCulture) + ext;
                    destino = Path.Combine(destinoDir, final);
                }
                File.Move(completo, destino);
                arquivadoEm = ARQUIVADOS + "\\" + mes + "\\" + final;
                return null;
            }
            catch (FileNotFoundException) { return "arquivo_nao_encontrado"; }
            catch (IOException) { return "arquivo_em_uso"; }
            catch (UnauthorizedAccessException) { return "arquivo_em_uso"; }
            catch (Exception) { return "arquivo_em_uso"; }
        }
    }

    /// Uma janela de primeiro nível.
    /// "Usar o que já está aberto" (evita abrir a mesma janela 20 vezes): antes de abrir um programa,
    /// procura uma janela dele já aberta. Vale a janela do MESMO .exe do atalho; quando o .exe não diz nada (hospedeiro de
    /// Java, iniciador, alvo ilegível), a que tem o NOME DO ATALHO inteiro no título ("CTB" em "... - CTB - Sistema"). Navegador, janela
    /// proibida e a do próprio agente nunca. Código puro.
    static class ProgramaJaAberto
    {
        static readonly string[] HOSPEDEIROS = { "java", "javaw", "javaws", "jp2launcher", "cmd", "explorer", "rundll32", "wscript", "cscript" };
        static readonly string[] NAVEGADORES = { "chrome", "msedge", "firefox", "opera", "brave", "iexplore", "vivaldi", "chromium" };

        static string Limpo(string s)
        {
            return " " + System.Text.RegularExpressions.Regex.Replace(TextoSimples.Normalizar(s ?? ""), @"[^a-z0-9]+", " ").Trim() + " ";
        }

        static string SemExe(string p)
        {
            string x = (p ?? "").Trim().ToLowerInvariant();
            return x.EndsWith(".exe") ? x.Substring(0, x.Length - 4) : x;
        }

        /// A janela a reaproveitar (a mais recente na ordem do Windows) ou null (abre uma nova).
        /// <param name="exeDoAlvo">o .exe que o atalho abre (caminho ou nome; null = não se sabe)</param>
        /// <param name="nomeDoAtalho">o nome do atalho ("FPA", "Folha de Pagamento")</param>
        public static JanelaListada Escolher(List<JanelaListada> janelas, string exeDoAlvo, string nomeDoAtalho)
        {
            if (janelas == null) return null;
            string exe = null;
            if (!string.IsNullOrEmpty(exeDoAlvo))
            {
                string a = exeDoAlvo.Trim().Trim('"');
                int barra = Math.Max(a.LastIndexOf('\\'), a.LastIndexOf('/'));
                exe = SemExe(barra >= 0 ? a.Substring(barra + 1) : a);
            }
            if (exe != null && (exe.Length == 0 || Array.IndexOf(HOSPEDEIROS, exe) >= 0 || Array.IndexOf(NAVEGADORES, exe) >= 0)) exe = null;
            string nome = Limpo(nomeDoAtalho);
            bool nomeServe = nome.Trim().Length >= 3;
            foreach (JanelaListada j in janelas)
            {
                if (j == null || j.Info == null || j.Info.DesteProcesso || j.Info.Handle == IntPtr.Zero) continue;
                string p = SemExe(j.Info.Processo);
                if (Array.IndexOf(NAVEGADORES, p) >= 0 || Travas.MotivoDaJanela(j.Info) != null) continue;
                if (exe != null && p == exe) return j;
                // pelo título só quando o .exe não diz nada (Java, iniciador, alvo ilegível): "FPA" num Bloco de notas não conta
                if (exe == null && nomeServe && Limpo(j.Info.Titulo).IndexOf(nome, StringComparison.Ordinal) >= 0) return j;
            }
            return null;
        }
    }

    class JanelaListada
    {
        public InfoJanela Info = new InfoJanela();
        public bool Minimizada;
        public bool DaFrente;

        /// Identificador textual (vale só naquele momento).
        public string Id { get { return Info.Handle.ToInt64().ToString(CultureInfo.InvariantCulture); } }
    }

    // ── Estado da sessão, papéis e mensagens ──

    /// "ativa" | "desconectada" | "bloqueada" | "desconhecida" a partir do que o Windows diz.
    static class Sessao
    {
        public const int WTS_ATIVA = 0, WTS_CONECTADA = 1, WTS_DESCONECTADA = 4;
        public const int ERRO_ACESSO_NEGADO = 5;

        /// estadoWts: WTSConnectState da sessão (-1 = não consegui ler). mesa: nome da área de trabalho que recebe a entrada
        /// (null = não consegui abrir; "Default" = a normal; "Winlogon" = bloqueio/UAC). erroAoAbrir: GetLastError.
        public static string Classificar(int estadoWts, string mesa, int erroAoAbrir)
        {
            if (estadoWts == WTS_DESCONECTADA) return "desconectada";
            if (estadoWts != -1 && estadoWts != WTS_ATIVA && estadoWts != WTS_CONECTADA) return "desconhecida";
            if (mesa == null) return erroAoAbrir == ERRO_ACESSO_NEGADO ? "bloqueada" : "desconhecida";
            string m = mesa.Trim();
            if (m.Length == 0) return "desconhecida";
            return string.Equals(m, "Default", StringComparison.OrdinalIgnoreCase) ? "ativa" : "bloqueada";
        }

        /// O "detalhe" do erro sessao_sem_tela. capturaFalhou = CopyFromScreen lançou exceção (senão a foto veio preta).
        public static string Detalhe(string sessao, bool capturaFalhou)
        {
            if (sessao == "desconectada") return "desconectada";
            if (sessao == "bloqueada") return "bloqueada";
            return capturaFalhou ? "desconhecida" : "preta";
        }
    }

    /// Papel (em português, lista curta) de um elemento: pelo papel da acessibilidade (MSAA) ou pela classe Win32.
    static class Papeis
    {
        public static string DeRoleMsaa(int role)
        {
            switch (role)
            {
                case 0x02: return "menu";
                case 0x0A: return "area";
                case 0x0B: return "menu";
                case 0x0C: return "item_de_menu";
                case 0x0F: return "documento";
                case 0x12: return "janela_de_dialogo";
                case 0x14: return "grupo";
                case 0x16: return "barra_de_ferramentas";
                case 0x17: return "barra_de_status";
                case 0x18: return "tabela";
                case 0x19: return "cabecalho_de_coluna";
                case 0x1C: return "linha";
                case 0x1D: return "celula";
                case 0x1E: return "link";
                case 0x21: return "lista";
                case 0x22: return "item_de_lista";
                case 0x23: return "arvore";
                case 0x24: return "item_de_arvore";
                case 0x25: return "aba";
                case 0x26: return "pagina";
                case 0x29: return "texto";
                case 0x2A: return "campo";
                case 0x2B: return "botao";
                case 0x2C: return "caixa_de_selecao";
                case 0x2D: return "opcao";
                case 0x2E: return "lista_suspensa";
                case 0x2F: return "lista_suspensa";
                case 0x32: return "campo";
                case 0x33: return "controle_deslizante";
                case 0x34: return "botao_de_giro";
                case 0x38: return "botao";
                case 0x39: return "botao";
                case 0x3C: return "abas";
                case 0x3E: return "botao";
                default: return "controle";
            }
        }

        /// estiloDeBotao = (estilo da janela) & 0xF (BS_TYPE) quando a classe é de botão.
        public static string DeClasseWin32(string classe, int estiloDeBotao)
        {
            string c = (classe ?? "").ToLowerInvariant();
            if (c == "button" || c == "tbutton" || c == "tbitbtn" || c == "tspeedbutton" || c == "tcheckbox" || c == "tradiobutton")
            {
                if (c == "tcheckbox") return "caixa_de_selecao";
                if (c == "tradiobutton") return "opcao";
                if (c == "button")
                {
                    switch (estiloDeBotao)
                    {
                        case 2: case 3: case 5: case 6: return "caixa_de_selecao";
                        case 4: case 9: return "opcao";
                        case 7: return "grupo";
                    }
                }
                return "botao";
            }
            if (c.Contains("edit") || c.Contains("memo") || c.Contains("scintilla")) return "campo";
            if (c.Contains("combobox")) return "lista_suspensa";
            if (c == "static" || c == "tstatictext" || c == "tlabel") return "texto";
            if (c.Contains("listbox") || c.Contains("listview")) return "lista";
            if (c.Contains("treeview")) return "arvore";
            if (c.Contains("tabcontrol") || c.Contains("pagecontrol")) return "abas";
            if (c.Contains("grid")) return "tabela";
            if (c.Contains("statusbar")) return "barra_de_status";
            if (c.Contains("toolbar")) return "barra_de_ferramentas";
            return "controle";
        }
    }

    /// Textos da faixa e do balão da bandeja quando a sessão fica sem tela (em português, sem conteúdo nenhum).
    static class Mensagens
    {
        public static string SemTela(string detalhe)
        {
            switch (detalhe)
            {
                case "desconectada":
                    return "Vesperian sem tela: a sessão do Windows foi DESCONECTADA (a janela da Área de Trabalho Remota foi fechada ou perdeu a conexão). "
                        + "Entre de novo nesta sessão e deixe a janela aberta; rode o scripts\\manter-tela.ps1.";
                case "bloqueada":
                    return "Vesperian sem tela: a tela está BLOQUEADA ou numa janela protegida (bloqueio, UAC). "
                        + "Desbloqueie a sessão; o Vesperian nunca digita senha.";
                case "preta":
                    return "Vesperian sem tela: a captura veio toda PRETA (a janela da Área de Trabalho Remota pode estar minimizada). "
                        + "Abra a janela remota desta sessão e deixe-a aberta.";
                default:
                    return "Vesperian sem tela: não consegui capturar a tela desta sessão. Veja se a sessão está conectada e desbloqueada.";
            }
        }

        public static string SemTelaCurta(string detalhe)
        {
            switch (detalhe)
            {
                case "desconectada": return "A sessão do Windows do Vesperian foi desconectada. Entre de novo e deixe a janela remota aberta.";
                case "bloqueada": return "A tela do Vesperian está bloqueada ou protegida. Desbloqueie a sessão.";
                case "preta": return "A tela do Vesperian está preta (janela remota minimizada?). Abra a janela remota.";
                default: return "O Vesperian não conseguiu capturar a tela desta sessão.";
            }
        }
    }

    class AlvoInfo
    {
        public string Nome = "";
        public string Papel = "";
        public string Classe = "";
        public string Processo = "";
        public string Janela = "";
        public bool Senha;
    }

    class ItemDaJanela
    {
        public string Texto = "";
        public string Papel = "";
        public Rectangle Retangulo;   // pixels reais da tela principal
        public bool Senha;            // campo de senha: o Executor descarta, por garantia
        public bool Desabilitado;     // controle desabilitado (cinza): não clica
    }

    class ItensDaJanela
    {
        public List<ItemDaJanela> Itens = new List<ItemDaJanela>();
        public bool Truncado;
    }

    // ── O que o executor precisa do Windows (implementação real abaixo) ──

    interface IComputador
    {
        /// Tamanho real do monitor principal (pixels físicos).
        Size TamanhoDaTela();
        /// Foto do monitor principal em pixels reais. Lança exceção se a sessão não tem tela.
        Bitmap Capturar();
        /// Área da faixa (pixels reais), fora da impressão e dos cliques.
        Rectangle AreaDaFaixa();
        /// botao: "esquerdo" | "direito" | "meio"; vezes: 1, 2 ou 3.
        void Clicar(int xReal, int yReal, string botao, int vezes);
        void Mover(int xReal, int yReal);
        /// Mover o ponteiro por uma trajetória suave e rápida (mouse visível); sem a opção ligada é o mesmo que Mover.
        void MoverSuave(int xReal, int yReal);
        /// A cor (#RRGGBB) e o nome curto do agente que age agora: vão para o realce do clique e o ponteiro. null = padrão.
        void DefinirAgente(string cor, string nome);
        /// Desenha um ponteiro "fantasma" colorido (só desenho, não clica nem move o mouse real).
        void Apontar(int xReal, int yReal, string cor, string nome);
        /// Desenha o cursor atual (posição e forma) na imagem; nunca na captura usada para a impressão digital.
        void DesenharCursor(Bitmap b);
        void BotaoMouse(string botao, bool apertar);
        Point PosicaoDoCursor();
        void Rolar(int xReal, int yReal, int passos, bool horizontal);
        /// Digita; devolve false se "parar()" ficou verdadeiro no meio.
        bool Digitar(string texto, Func<bool> parar);
        void Tecla(List<ushort> modificadores, ushort vk, bool estendida);
        void TeclaApertar(ushort vk, bool estendida, bool apertar);
        void SoltarTudo();
        InfoJanela JanelaDaFrente();
        InfoJanela JanelaNoPonto(int xReal, int yReal);
        List<string> TextosDaFrente(int maximo);
        /// Nome/papel do elemento sob o ponto; nunca o valor de um campo. Lança exceção ou devolve vazio se não souber.
        AlvoInfo AlvoNoPonto(int xReal, int yReal);
        /// Textos da janela da frente com posição (no máximo 500 ms). Nunca o valor de campo de senha.
        ItensDaJanela LerJanela(int maximo);
        bool FocoEmCampoDeSenha();
        /// Área de transferência: o texto (null = não há texto, ex.: imagem; "" = vazia).
        string AreaLer();
        /// "" limpa a área de transferência.
        bool AreaEscrever(string texto);
        /// "ativa" | "desconectada" | "bloqueada" | "desconhecida".
        string EstadoDaSessao();
        bool AtalhoExiste(string caminho);
        bool AbrirAtalho(string caminho);
        /// Janelas de primeiro nível visíveis e com título (até "maximo"), a da frente primeiro, depois na ordem do Windows.
        List<JanelaListada> Janelas(int maximo);
        /// Traz a janela para a frente (restaura se minimizada) e CONFERE; false = não conseguiu.
        bool AtivarJanela(IntPtr handle);
        /// Abre o endereço (já conferido, http/https) no navegador padrão da sessão.
        bool AbrirSite(string url);
        /// Atalhos .lnk do Menu Iniciar (do computador e do usuário) e da Área de Trabalho, até "maximo".
        List<AtalhoInstalado> AtalhosInstalados(int maximo);
        /// O programa de destino do atalho (caminho do .exe) ou null se não souber.
        string AlvoDoAtalho(string caminho);
        /// Minimiza as janelas para mostrar a área de trabalho (não fecha nada e não age dentro de nenhuma).
        bool MostrarAreaDeTrabalho();
    }

    class AtalhoInstalado
    {
        public string Nome;
        public string Caminho;
    }

    class ItemNaEscala
    {
        public string Texto;
        public string Papel;
        public Rectangle Retangulo;
        public Rectangle Real;        // só em "elementos": o retângulo em pixels reais (para clicar no centro)
        public string Id;             // só em "elementos"
        public bool Desabilitado;     // só em "elementos"
        public bool Senha;            // só em "elementos": campo de senha, marcado e sem nome
    }

    /// Resultado de um comando, já com o estado.
    class Resultado
    {
        public string Id;
        public bool Ok;
        public string Erro;
        public string Detalhe;            // do sessao_sem_tela
        public string Sessao;             // estado da sessão (toda resposta pode levar)
        public string Foto;
        public string FotoMime;
        public Rectangle? Regiao;         // na escala do comando
        public Point? Cursor;             // na escala do comando
        public AlvoInfo Alvo;
        public List<ItemNaEscala> Itens;
        public bool? Truncado;
        public string Texto;              // área de transferência (ler)
        public InfoJanela Janela;
        public string Impressao;
        public List<string> Textos = new List<string>();
        public Size Tela;
        public int Lado = Escala.LADO_MAXIMO_DA_FOTO;
        public bool? Estavel;             // esperar_estavel
        public int? EsperouMs;            // esperar_estavel
        public List<JanelaListada> Janelas;   // janelas
        public string ExtraJson;          // pedaço de JSON já montado (arquivos)

        public string ParaJson()
        {
            StringBuilder sb = new StringBuilder(256 + (Foto == null ? 0 : Foto.Length) + (Texto == null ? 0 : Texto.Length));
            sb.Append("{\"id\":").Append(JsonSimples.Texto(Id ?? ""));
            sb.Append(",\"ok\":").Append(Ok ? "true" : "false");
            if (Erro != null) sb.Append(",\"erro\":").Append(JsonSimples.Texto(Erro));
            if (Detalhe != null) sb.Append(",\"detalhe\":").Append(JsonSimples.Texto(Detalhe));
            if (Sessao != null) sb.Append(",\"sessao\":").Append(JsonSimples.Texto(Sessao));
            if (Foto != null) sb.Append(",\"foto\":\"").Append(Foto).Append('"');
            if (FotoMime != null) sb.Append(",\"fotoMime\":").Append(JsonSimples.Texto(FotoMime));
            if (Regiao.HasValue)
                sb.Append(",\"regiao\":{\"x\":").Append(Regiao.Value.X).Append(",\"y\":").Append(Regiao.Value.Y)
                  .Append(",\"l\":").Append(Regiao.Value.Width).Append(",\"a\":").Append(Regiao.Value.Height).Append('}');
            if (Cursor.HasValue)
                sb.Append(",\"cursor\":{\"x\":").Append(Cursor.Value.X).Append(",\"y\":").Append(Cursor.Value.Y).Append('}');
            if (Alvo != null)
                sb.Append(",\"alvo\":{\"nome\":").Append(JsonSimples.Texto(Corte(Alvo.Nome, 120)))
                  .Append(",\"papel\":").Append(JsonSimples.Texto(Corte(Alvo.Papel, 40)))
                  .Append(",\"classe\":").Append(JsonSimples.Texto(Corte(Alvo.Classe, 120)))
                  .Append(",\"processo\":").Append(JsonSimples.Texto(Corte(Alvo.Processo, 80)))
                  .Append(",\"janela\":").Append(JsonSimples.Texto(Corte(Alvo.Janela, 200)))
                  .Append(",\"senha\":").Append(Alvo.Senha ? "true" : "false").Append('}');
            if (Itens != null)
            {
                sb.Append(",\"itens\":[");
                for (int i = 0; i < Itens.Count; i++)
                {
                    ItemNaEscala it = Itens[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"texto\":").Append(JsonSimples.Texto(it.Texto))
                      .Append(",\"papel\":").Append(JsonSimples.Texto(it.Papel))
                      .Append(",\"x\":").Append(it.Retangulo.X).Append(",\"y\":").Append(it.Retangulo.Y)
                      .Append(",\"l\":").Append(it.Retangulo.Width).Append(",\"a\":").Append(it.Retangulo.Height);
                    if (it.Id != null) sb.Append(",\"id\":").Append(JsonSimples.Texto(it.Id));
                    if (it.Desabilitado) sb.Append(",\"desabilitado\":true");
                    if (it.Senha) sb.Append(",\"senha\":true");
                    sb.Append('}');
                }
                sb.Append(']');
            }
            if (Truncado.HasValue) sb.Append(",\"truncado\":").Append(Truncado.Value ? "true" : "false");
            if (Texto != null) sb.Append(",\"texto\":").Append(JsonSimples.Texto(Texto));
            if (Estavel.HasValue) sb.Append(",\"estavel\":").Append(Estavel.Value ? "true" : "false");
            if (EsperouMs.HasValue) sb.Append(",\"esperouMs\":").Append(EsperouMs.Value);
            if (Janelas != null)
            {
                sb.Append(",\"janelas\":[");
                for (int i = 0; i < Janelas.Count; i++)
                {
                    JanelaListada w = Janelas[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":").Append(JsonSimples.Texto(w.Id))
                      .Append(",\"titulo\":").Append(JsonSimples.Texto(Corte(w.Info.Titulo, 200)))
                      .Append(",\"processo\":").Append(JsonSimples.Texto(Corte(w.Info.Processo, 80)))
                      .Append(",\"minimizada\":").Append(w.Minimizada ? "true" : "false")
                      .Append(",\"daFrente\":").Append(w.DaFrente ? "true" : "false")
                      .Append(",\"proibida\":").Append(Travas.MotivoDaJanela(w.Info) != null ? "true" : "false").Append('}');
                }
                sb.Append(']');
            }
            if (ExtraJson != null) sb.Append(',').Append(ExtraJson);
            InfoJanela j = Janela ?? new InfoJanela();
            sb.Append(",\"janela\":{\"titulo\":").Append(JsonSimples.Texto(Corte(j.Titulo, 200)))
              .Append(",\"classe\":").Append(JsonSimples.Texto(Corte(j.Classe, 120)))
              .Append(",\"processo\":").Append(JsonSimples.Texto(Corte(j.Processo, 80))).Append('}');
            sb.Append(",\"impressao\":").Append(Impressao == null ? "null" : JsonSimples.Texto(Impressao));
            sb.Append(",\"textos\":[");
            for (int i = 0; i < Textos.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(JsonSimples.Texto(Textos[i]));
            }
            sb.Append("],\"tela\":{\"l\":").Append(Tela.Width).Append(",\"a\":").Append(Tela.Height).Append("}}");
            return sb.ToString();
        }

        static string Corte(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length > n ? s.Substring(0, n) : s;
        }
    }

    /// Aplica um comando no computador e monta o resultado com o estado. Sem rede: o laço HTTP fica no Agente.
    class Executor
    {
        public const int TEXTO_MAXIMO = 2000;
        public const int AREA_MAXIMA = 100000;
        public const int ESPERA_MAXIMA = 10000;
        public const int ESPERA_DA_JANELA_MAXIMA = 120000;
        public const int FOTO_MAXIMA = 2000000; // caracteres em base64 (= 1,5 MB, o teto que o servidor aceita)
        public const int TEXTOS_MAXIMOS = 60;
        public const int ITENS_PADRAO = 100;
        public const int ITENS_MAXIMOS = 300;
        public const int JANELAS_MAXIMAS = 40;
        public const int JANELAS_PROCURADAS = 200;

        /// A pasta de entregas (null = indisponível: "arquivos" responde pasta_indisponivel).
        public PastaDeEntregas Entregas;

        readonly IComputador _pc;
        readonly string _pastaDosAtalhos;
        readonly Func<bool> _pausado;
        List<string> _atalhos = new List<string>();
        int _lado = Escala.LADO_MAXIMO_DA_FOTO;           // escala do comando em andamento
        Bitmap _telaDoComando;                            // a captura única de foto/conferir, reaproveitada no estado
        string _detalheSemTela;
        readonly object _travaBotao = new object();
        string _botaoApertado;
        System.Threading.Timer _soltarSozinho;
        public int AssentarMs = 150;        // espera depois de agir, antes de ler o estado
        public int PausaCurtaMs = 30;       // entre mover e apertar/soltar
        public int EntreRepeticoesMs = 15;  // entre duas repetições da mesma tecla
        public int SoltarSozinhoMs = 10000; // botao_do_mouse "apertar" sem "soltar"


        public Executor(IComputador pc, string pastaDosAtalhos, Func<bool> pausado)
        {
            _pc = pc;
            _pastaDosAtalhos = pastaDosAtalhos;
            _pausado = pausado;
        }

        /// A lista fechada recebida no entrar (só nomes válidos).
        public void DefinirAtalhos(List<string> nomes)
        {
            List<string> l = new List<string>();
            if (nomes != null) foreach (string n in nomes) if (Travas.NomeDeAtalhoValido(n) && !l.Contains(n)) l.Add(n);
            _atalhos = l;
        }

        public List<string> Atalhos { get { return new List<string>(_atalhos); } }

        /// Solta mouse, teclas e o botão que o servidor deixou apertado (e cancela o "solta sozinho").
        public void SoltarTudo()
        {
            lock (_travaBotao) { LimparBotaoApertado(); }
            try { _pc.SoltarTudo(); } catch (Exception) { }
        }

        // Chamar com _travaBotao.
        void LimparBotaoApertado()
        {
            _botaoApertado = null;
            if (_soltarSozinho != null) { try { _soltarSozinho.Dispose(); } catch (Exception) { } _soltarSozinho = null; }
        }

        /// Comandos que levam coordenada (aceitam "ladoMaximo").
        static bool ComEscala(string tipo)
        {
            switch (tipo)
            {
                case "foto": case "clicar": case "rolar": case "arrastar": case "mover": case "alvo": case "conferir":
                case "ler_janela": case "cursor": case "botao_do_mouse": case "esperar_estavel":
                case "elementos": case "clicar_elemento": case "apontar":
                    return true;
            }
            return false;
        }

        public Resultado Executar(Comando c)
        {
            Resultado r = new Resultado();
            r.Id = c.Id;
            Rectangle? regiao = null;
            _lado = Escala.LADO_MAXIMO_DA_FOTO;
            _detalheSemTela = null;
            try
            {
                if (!c.Conhecido) { r.Erro = "comando_desconhecido"; }
                else if (c.Tipo == "parar")
                {
                    SoltarTudo();
                    r.Ok = true;
                }
                else if (_pausado()) { r.Erro = "parado_na_tela"; }
                else
                {
                    string erroDeLado = ComEscala(c.Tipo) ? LerLado(c) : null;
                    // A cor e o nome do agente que age agora (só desenho: realce do clique e ponteiro). Sem eles, o padrão.
                    _pc.DefinirAgente(RegrasDoNavegador.Texto(c.Args, "cor"), RegrasDoNavegador.Texto(c.Args, "agente"));
                    if (erroDeLado != null) r.Erro = erroDeLado;
                    else
                    {
                        switch (c.Tipo)
                        {
                            case "apontar": r.Erro = Apontar(c); break;
                            case "foto": r.Erro = Foto(c, r); break;
                            case "clicar": r.Erro = Clicar(c); break;
                            case "arrastar": r.Erro = Arrastar(c); break;
                            case "mover": r.Erro = Mover(c); break;
                            case "botao_do_mouse": r.Erro = BotaoDoMouse(c); break;
                            case "cursor": r.Erro = Cursor(r); break;
                            case "digitar": r.Erro = Digitar(c); break;
                            case "tecla": r.Erro = Tecla(c); break;
                            case "rolar": r.Erro = Rolar(c); break;
                            case "esperar": r.Erro = Esperar(c); break;
                            case "esperar_janela": r.Erro = EsperarJanela(c); break;
                            case "abrir_programa": r.Erro = AbrirPrograma(c, r); break;
                            case "conferir": r.Erro = Conferir(c, out regiao); break;
                            case "alvo": r.Erro = Alvo(c, r); break;
                            case "ler_janela": r.Erro = LerJanela(c, r); break;
                            case "elementos": r.Erro = Elementos(c, r); break;
                            case "clicar_elemento": r.Erro = ClicarElemento(c); break;
                            case "area_de_transferencia": r.Erro = AreaDeTransferencia(c, r); break;
                            case "colar": r.Erro = Colar(c); break;
                            case "arquivos": r.Erro = Arquivos(c, r); break;
                            case "esperar_estavel": r.Erro = EsperarEstavel(c, r); break;
                            case "janelas": r.Erro = Janelas(r); break;
                            case "ativar_janela": r.Erro = AtivarJanela(c); break;
                            case "abrir_site": r.Erro = AbrirSite(c, r); break;
                            case "trocar_janela": r.Erro = TrocarJanela(c); break;
                        }
                    }
                    r.Ok = r.Erro == null;
                }
            }
            catch (Exception)
            {
                SoltarTudo();
                r.Ok = false;
                r.Erro = "falha_no_windows";
                r.Foto = null; r.FotoMime = null; r.Regiao = null; r.Cursor = null; r.Alvo = null; r.Itens = null;
                r.Truncado = null; r.Texto = null; r.Estavel = null; r.EsperouMs = null; r.Janelas = null; r.ExtraJson = null;
            }
            r.Lado = _lado;
            if (r.Erro == "sessao_sem_tela") r.Detalhe = _detalheSemTela ?? "desconhecida";
            try { Estado(r, regiao); }
            finally { LiberarTela(); }
            return r;
        }

        void LiberarTela()
        {
            if (_telaDoComando != null) { try { _telaDoComando.Dispose(); } catch (Exception) { } _telaDoComando = null; }
        }

        // ── leitura dos argumentos ───────────────────────────────────────

        static bool Presente(Dictionary<string, object> args, string nome)
        {
            object v;
            return args.TryGetValue(nome, out v) && v != null;
        }

        /// false = ausente ou não é número.
        static bool LerNumero(Dictionary<string, object> args, string nome, out double valor)
        {
            valor = 0;
            object v;
            if (!args.TryGetValue(nome, out v) || v == null) return false;
            if (v is double) { valor = (double)v; return !double.IsNaN(valor) && !double.IsInfinity(valor); }
            string s = v as string;
            return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
        }

        /// Inteiro opcional entre minimo e maximo: ausente = padrão (true); presente e fora/inválido = false.
        static bool InteiroOpcional(Dictionary<string, object> args, string nome, int minimo, int maximo, int padrao, out int valor)
        {
            valor = padrao;
            if (!Presente(args, nome)) return true;
            double d;
            if (!LerNumero(args, nome, out d)) return false;
            if (d != Math.Floor(d) || d < minimo || d > maximo) return false;
            valor = (int)d;
            return true;
        }

        string LerLado(Comando c)
        {
            _lado = Escala.LADO_MAXIMO_DA_FOTO;
            if (!Presente(c.Args, "ladoMaximo")) return null;
            double d;
            if (!LerNumero(c.Args, "ladoMaximo", out d) || !Escala.LadoValido(d)) return "argumentos_invalidos";
            _lado = (int)Math.Round(d);
            return null;
        }

        static string LerBotao(Dictionary<string, object> args, out string botao)
        {
            botao = "esquerdo";
            if (!Presente(args, "botao")) return null;
            string b = args["botao"] as string;
            if (b == null) return "argumentos_invalidos";
            if (b == "") return null;
            if (b != "esquerdo" && b != "direito" && b != "meio") return "argumentos_invalidos";
            botao = b;
            return null;
        }

        static string LerModificadores(Dictionary<string, object> args, out List<ushort> mods)
        {
            mods = new List<ushort>();
            if (!Presente(args, "modificadores")) return null;
            List<object> l = args["modificadores"] as List<object>;
            if (l == null || l.Count > 6) return "argumentos_invalidos";
            foreach (object o in l)
            {
                string s = o as string;
                if (s == null) return "argumentos_invalidos";
                ushort vk;
                switch (s.Trim().ToLowerInvariant())
                {
                    case "ctrl": case "control": vk = Teclas.VK_CONTROL; break;
                    case "shift": vk = Teclas.VK_SHIFT; break;
                    case "alt": vk = Teclas.VK_MENU; break;
                    default: return "argumentos_invalidos";
                }
                if (!mods.Contains(vk)) mods.Add(vk);
            }
            return null;
        }

        /// Região {x,y,l,a} na escala do comando → retângulo real. regiao null = não veio.
        string LerRegiao(Dictionary<string, object> args, out Rectangle? regiao)
        {
            regiao = null;
            object v;
            if (!args.TryGetValue("regiao", out v) || v == null) return null;
            Dictionary<string, object> o = v as Dictionary<string, object>;
            if (o == null) return "argumentos_invalidos";
            double x, y, l, a;
            if (!LerNumero(o, "x", out x) || !LerNumero(o, "y", out y) || !LerNumero(o, "l", out l) || !LerNumero(o, "a", out a))
                return "argumentos_invalidos";
            if (l <= 0 || a <= 0 || x < 0 || y < 0) return "argumentos_invalidos";
            Size real = _pc.TamanhoDaTela();
            Rectangle r = Escala.RegiaoReal(x, y, l, a, real.Width, real.Height, _lado);
            if (r.IsEmpty) return "argumentos_invalidos";
            regiao = r;
            return null;
        }

        /// Ponto (campos cx,cy) na escala do comando → pixel real.
        string Ponto(Dictionary<string, object> args, string cx, string cy, out Point real)
        {
            real = Point.Empty;
            double x, y;
            if (!LerNumero(args, cx, out x) || !LerNumero(args, cy, out y)) return "argumentos_invalidos";
            Size tela = _pc.TamanhoDaTela();
            Size foto = Escala.DaFoto(tela.Width, tela.Height, _lado);
            if (x < 0 || y < 0 || x >= foto.Width || y >= foto.Height) return "argumentos_invalidos";
            real = Escala.ParaReal(x, y, tela.Width, tela.Height, _lado);
            return null;
        }

        // ── comandos ─────────────────────────────────────────────────────

        /// qualidade (1..100) e formato (jpeg|png) da foto; usado por foto e por esperar_estavel com foto.
        static string LerArgsDaFoto(Dictionary<string, object> args, out int qualidade, out string formato)
        {
            qualidade = 70;
            formato = "jpeg";
            if (args.ContainsKey("qualidade"))
            {
                double q = RegrasDoNavegador.Numero(args, "qualidade");
                if (q < 1 || q > 100) return "argumentos_invalidos";
                qualidade = (int)q;
            }
            if (Presente(args, "formato"))
            {
                string f = args["formato"] as string;
                if (f == null) return "argumentos_invalidos";
                f = f.Trim().ToLowerInvariant();
                if (f != "jpeg" && f != "png") return "argumentos_invalidos";
                formato = f;
            }
            return null;
        }



        string Foto(Comando c, Resultado r)
        {
            int qualidade;
            string formato;
            string erroArgs = LerArgsDaFoto(c.Args, out qualidade, out formato);
            if (erroArgs != null) return erroArgs;
            Rectangle? pedida;
            string erro = LerRegiao(c.Args, out pedida);
            if (erro != null) return erro;
            Bitmap tela;
            try { tela = _pc.Capturar(); }
            catch (Exception) { _detalheSemTela = Sessao.Detalhe(SessaoDeForma(), true); return "sessao_sem_tela"; }
            LiberarTela();
            _telaDoComando = tela; // a MESMA captura serve de estado (impressão) depois
            if (SemTela(tela)) { LiberarTela(); _detalheSemTela = Sessao.Detalhe(SessaoDeForma(), false); return "sessao_sem_tela"; }

            Rectangle recorte = pedida.HasValue ? pedida.Value : new Rectangle(0, 0, tela.Width, tela.Height);
            Size destino;
            if (pedida.HasValue)
            {
                // Zoom: recorta na resolução real e só reduz se o lado maior do recorte passar do teto.
                int maior = Math.Max(recorte.Width, recorte.Height);
                if (maior <= _lado) destino = recorte.Size;
                else
                {
                    double f = (double)_lado / maior;
                    destino = new Size(Math.Max(1, (int)Math.Round(recorte.Width * f)), Math.Max(1, (int)Math.Round(recorte.Height * f)));
                }
            }
            else destino = Escala.DaFoto(tela.Width, tela.Height, _lado);

            Bitmap fonte = tela;
            Bitmap cortada = null;
            Bitmap comCursor = null;
            try
            {
                if (OpcoesDoMouse.CursorNaFoto)
                {
                    // Uma CÓPIA recebe o cursor: a captura original (impressão digital, textos) fica sem ele.
                    comCursor = tela.Clone(new Rectangle(0, 0, tela.Width, tela.Height), PixelFormat.Format24bppRgb);
                    _pc.DesenharCursor(comCursor);
                    fonte = comCursor;
                }
                if (pedida.HasValue) { cortada = fonte.Clone(recorte, PixelFormat.Format24bppRgb); fonte = cortada; }
                string b64 = null;
                string mime = "image/jpeg";
                if (formato == "png")
                {
                    b64 = Imagens.PngBase64(fonte, destino.Width, destino.Height);
                    if (b64.Length <= FOTO_MAXIMA) mime = "image/png";
                    else b64 = null; // grande demais: cai para JPEG e diz isso em fotoMime
                }
                if (b64 == null)
                {
                    int[] tentativas = new int[] { qualidade, Math.Min(qualidade, 50), Math.Min(qualidade, 35) };
                    foreach (int q in tentativas)
                    {
                        b64 = Imagens.JpegBase64(fonte, destino.Width, destino.Height, q);
                        if (b64.Length <= FOTO_MAXIMA) break;
                    }
                }
                if (b64 == null || b64.Length > FOTO_MAXIMA) return "foto_grande_demais";
                r.Foto = b64;
                r.FotoMime = mime;
                r.Regiao = Escala.ParaEscala(recorte, tela.Width, tela.Height, _lado);
                return null;
            }
            finally { if (cortada != null) cortada.Dispose(); if (comCursor != null) comCursor.Dispose(); }
        }

        string Clicar(Comando c)
        {
            Point p;
            string erro = Ponto(c.Args, "x", "y", out p);
            if (erro != null) return erro;
            string botao;
            erro = LerBotao(c.Args, out botao);
            if (erro != null) return erro;
            int vezes = RegrasDoNavegador.Booleano(c.Args, "duplo") ? 2 : 1;
            if (!InteiroOpcional(c.Args, "vezes", 1, 3, vezes, out vezes)) return "argumentos_invalidos"; // "vezes" vence "duplo"
            List<ushort> mods;
            erro = LerModificadores(c.Args, out mods);
            if (erro != null) return erro;
            erro = TravasDoPonto(p);
            if (erro != null) return erro;
            erro = ConferirTela();
            if (erro != null) return erro;
            int n = vezes;
            ComModificadores(mods, delegate { _pc.Clicar(p.X, p.Y, botao, n); });
            Assentar();
            return null;
        }

        /// Aperta os modificadores, faz a ação e SEMPRE os solta (também se a ação lançar exceção).
        void ComModificadores(List<ushort> mods, Action acao)
        {
            int apertados = 0;
            try
            {
                foreach (ushort m in mods) { apertados++; _pc.TeclaApertar(m, false, true); }
                acao();
            }
            finally
            {
                for (int i = apertados - 1; i >= 0; i--)
                    try { _pc.TeclaApertar(mods[i], false, false); } catch (Exception) { }
            }
        }

        string Arrastar(Comando c)
        {
            Point a, b;
            string erro = Ponto(c.Args, "x1", "y1", out a);
            if (erro != null) return erro;
            erro = Ponto(c.Args, "x2", "y2", out b);
            if (erro != null) return erro;
            string botao;
            erro = LerBotao(c.Args, out botao);
            if (erro != null) return erro;
            List<ushort> mods;
            erro = LerModificadores(c.Args, out mods);
            if (erro != null) return erro;
            int duracao;
            if (!InteiroOpcional(c.Args, "duracaoMs", 100, 3000, 400, out duracao)) return "argumentos_invalidos";
            erro = TravasDoPonto(a);
            if (erro != null) return erro;
            erro = TravasDoPonto(b);
            if (erro != null) return erro;
            erro = ConferirTela();
            if (erro != null) return erro;
            string interno = null;
            int passos = Math.Max(4, Math.Min(100, duracao / 25));
            int cadaMs = Math.Max(1, duracao / passos);
            ComModificadores(mods, delegate
            {
                bool apertou = false;
                try
                {
                    _pc.Mover(a.X, a.Y);
                    Pausa(PausaCurtaMs);
                    apertou = true;
                    _pc.BotaoMouse(botao, true);
                    for (int i = 1; i <= passos; i++)
                    {
                        if (_pausado()) { interno = "parado_na_tela"; break; }
                        _pc.Mover(a.X + (int)Math.Round((double)(b.X - a.X) * i / passos), a.Y + (int)Math.Round((double)(b.Y - a.Y) * i / passos));
                        Pausa(cadaMs);
                    }
                    if (interno == null) { _pc.Mover(b.X, b.Y); Pausa(PausaCurtaMs); }
                }
                finally
                {
                    if (apertou) { try { _pc.BotaoMouse(botao, false); } catch (Exception) { } }
                }
            });
            if (interno != null) return interno;
            Assentar();
            return null;
        }

        string Mover(Comando c)
        {
            Point p;
            string erro = Ponto(c.Args, "x", "y", out p);
            if (erro != null) return erro;
            erro = TravasDoPonto(p);
            if (erro != null) return erro;
            erro = ConferirTela();
            if (erro != null) return erro;
            _pc.MoverSuave(p.X, p.Y);
            Assentar();
            return null;
        }

        /// Ponteiro "fantasma" colorido: só desenho (onde o agente está olhando); não move o mouse real, não clica e não
        /// pede trava de entrada. Nunca aponta para o que as travas do ponto recusam (janela proibida, campo de senha).
        string Apontar(Comando c)
        {
            Point p;
            string erro = Ponto(c.Args, "x", "y", out p);
            if (erro != null) return erro;
            erro = TravasDoPonto(p);
            if (erro != null) return erro;
            _pc.Apontar(p.X, p.Y, RegrasDoNavegador.Texto(c.Args, "cor"), RegrasDoNavegador.Texto(c.Args, "agente"));
            return null;
        }

        string BotaoDoMouse(Comando c)
        {
            string acao = RegrasDoNavegador.Texto(c.Args, "acao");
            if (acao != "apertar" && acao != "soltar") return "argumentos_invalidos";
            string botao;
            string erro = LerBotao(c.Args, out botao);
            if (erro != null) return erro;
            if (acao == "soltar")
            {
                // Soltar nunca é recusado por janela/tela: recusar deixaria o botão preso.
                // Solta o botão que de fato estava apertado (o registrado) e, se o pedido citou outro, também ele.
                string registrado;
                lock (_travaBotao) { registrado = _botaoApertado; }
                if (registrado != null) { try { _pc.BotaoMouse(registrado, false); } catch (Exception) { } }
                lock (_travaBotao) { LimparBotaoApertado(); }
                if (registrado == null || registrado != botao) _pc.BotaoMouse(botao, false);
                Assentar();
                return null;
            }
            Point pos = _pc.PosicaoDoCursor();
            erro = TravasDoPonto(pos);
            if (erro != null) return erro;
            erro = ConferirTela();
            if (erro != null) return erro;
            string anterior;
            lock (_travaBotao) anterior = _botaoApertado;
            if (anterior != null) { try { _pc.BotaoMouse(anterior, false); } catch (Exception) { } }
            _pc.BotaoMouse(botao, true);
            lock (_travaBotao)
            {
                if (_soltarSozinho != null) { try { _soltarSozinho.Dispose(); } catch (Exception) { } }
                _botaoApertado = botao;
                string quem = botao;
                _soltarSozinho = new System.Threading.Timer(delegate { SoltarBotaoSozinho(quem); }, null, SoltarSozinhoMs, Timeout.Infinite);
            }
            Assentar();
            return null;
        }

        /// Passou o prazo com o botão apertado e sem "soltar": solta.
        void SoltarBotaoSozinho(string botao)
        {
            lock (_travaBotao)
            {
                if (_botaoApertado != botao) return;
                LimparBotaoApertado();
            }
            try { _pc.BotaoMouse(botao, false); } catch (Exception) { }
        }

        string Cursor(Resultado r)
        {
            Point real = _pc.PosicaoDoCursor();
            Size tela = _pc.TamanhoDaTela();
            Size foto = Escala.DaFoto(tela.Width, tela.Height, _lado);
            double f = Escala.Fator(tela.Width, tela.Height, _lado);
            r.Cursor = new Point(Math.Max(0, Math.Min(foto.Width - 1, (int)Math.Round(real.X * f))),
                                 Math.Max(0, Math.Min(foto.Height - 1, (int)Math.Round(real.Y * f))));
            return null;
        }

        string Rolar(Comando c)
        {
            Point p;
            string erro = Ponto(c.Args, "x", "y", out p);
            if (erro != null) return erro;
            if (!c.Args.ContainsKey("passos")) return "argumentos_invalidos";
            int passos = (int)Math.Round(RegrasDoNavegador.Numero(c.Args, "passos"));
            passos = Math.Max(-20, Math.Min(20, passos));
            bool horizontal = false;
            if (Presente(c.Args, "direcao"))
            {
                string d = c.Args["direcao"] as string;
                if (d == "horizontal") horizontal = true;
                else if (d != "vertical") return "argumentos_invalidos";
            }
            erro = TravasDoPonto(p);
            if (erro != null) return erro;
            erro = ConferirTela();
            if (erro != null) return erro;
            _pc.Rolar(p.X, p.Y, passos, horizontal);
            Assentar();
            return null;
        }

        string Digitar(Comando c)
        {
            string texto = RegrasDoNavegador.Texto(c.Args, "texto");
            if (string.IsNullOrEmpty(texto) || texto.Length > TEXTO_MAXIMO) return "argumentos_invalidos";
            string erro = TravasDoTeclado();
            if (erro != null) return erro;
            if (!_pc.Digitar(texto, _pausado)) return "parado_na_tela";
            Assentar();
            return null;
        }

        string Tecla(Comando c)
        {
            List<ushort> mods;
            ushort vk;
            bool estendida;
            string erro = Teclas.Interpretar(RegrasDoNavegador.Texto(c.Args, "teclas"), out mods, out vk, out estendida);
            if (erro != null) return erro;
            int repetir, segurar;
            if (!InteiroOpcional(c.Args, "repetir", 1, 100, 1, out repetir)) return "argumentos_invalidos";
            if (!InteiroOpcional(c.Args, "segurarMs", 0, 5000, 0, out segurar)) return "argumentos_invalidos";
            erro = TravasDoTeclado();
            if (erro != null) return erro;
            for (int i = 0; i < repetir; i++)
            {
                if (i > 0)
                {
                    // A janela da frente pode ter mudado no meio da repetição: confere de novo (sem nova captura).
                    if (_pausado()) return "parado_na_tela";
                    erro = TravasDaJanelaEDoFoco();
                    if (erro != null) return erro;
                    if (EntreRepeticoesMs > 0) Thread.Sleep(EntreRepeticoesMs);
                }
                if (segurar == 0) _pc.Tecla(mods, vk, estendida);
                else if (!Segurar(mods, vk, estendida, segurar)) return "parado_na_tela";
            }
            Assentar();
            return null;
        }

        /// Aperta, espera e SEMPRE solta (tecla e modificadores). false = a pessoa apertou Parar no meio.
        bool Segurar(List<ushort> mods, ushort vk, bool estendida, int ms)
        {
            int apertados = 0;
            bool teclaApertada = false;
            bool ok = true;
            try
            {
                foreach (ushort m in mods) { apertados++; _pc.TeclaApertar(m, false, true); }
                teclaApertada = true;
                _pc.TeclaApertar(vk, estendida, true);
                ok = Dormir(ms);
            }
            finally
            {
                if (teclaApertada) { try { _pc.TeclaApertar(vk, estendida, false); } catch (Exception) { } }
                for (int i = apertados - 1; i >= 0; i--)
                    try { _pc.TeclaApertar(mods[i], false, false); } catch (Exception) { }
            }
            return ok;
        }

        string Esperar(Comando c)
        {
            int ms = (int)Math.Max(0, Math.Min(ESPERA_MAXIMA, RegrasDoNavegador.Numero(c.Args, "ms")));
            return Dormir(ms) ? null : "parado_na_tela";
        }

        string EsperarJanela(Comando c)
        {
            string trecho = RegrasDoNavegador.Normalizar(RegrasDoNavegador.Texto(c.Args, "tituloContem")).Trim();
            if (trecho.Length == 0 || trecho.Length > 200) return "argumentos_invalidos";
            int ate = (int)Math.Max(0, Math.Min(ESPERA_DA_JANELA_MAXIMA, RegrasDoNavegador.Numero(c.Args, "ateMs")));
            DateTime fim = DateTime.UtcNow.AddMilliseconds(ate);
            while (true)
            {
                InfoJanela j = _pc.JanelaDaFrente();
                if (j != null && RegrasDoNavegador.Normalizar(j.Titulo).Contains(trecho)) return null;
                if (DateTime.UtcNow >= fim) return "tempo_esgotado";
                if (!Dormir(250)) return "parado_na_tela";
            }
        }

        // ── arquivos, espera e janelas ────────────────────────────────────────────────

        string Arquivos(Comando c, Resultado r)
        {
            string acao = RegrasDoNavegador.Texto(c.Args, "acao");
            if (acao != "listar" && acao != "ler" && acao != "arquivar") return "argumentos_invalidos";
            string nome = null;
            long inicio = 0;
            int maximo = PastaDeEntregas.LEITURA_PADRAO;
            if (acao != "listar")
            {
                object v;
                nome = c.Args.TryGetValue("nome", out v) ? v as string : null;
                if (string.IsNullOrEmpty(nome)) return "argumentos_invalidos";
            }
            if (acao == "ler")
            {
                if (!InteiroOpcional(c.Args, "maximo", PastaDeEntregas.LEITURA_MINIMA, PastaDeEntregas.LEITURA_MAXIMA, PastaDeEntregas.LEITURA_PADRAO, out maximo))
                    return "argumentos_invalidos";
                if (Presente(c.Args, "inicio"))
                {
                    double d;
                    if (!LerNumero(c.Args, "inicio", out d) || d != Math.Floor(d) || d < 0 || d > 1e15) return "argumentos_invalidos";
                    inicio = (long)d;
                }
            }
            PastaDeEntregas pasta = Entregas;
            if (pasta == null) return "pasta_indisponivel";

            if (acao == "listar")
            {
                List<ArquivoEntregue> lista;
                bool truncado;
                string erro = pasta.Listar(out lista, out truncado);
                if (erro != null) return erro;
                StringBuilder sb = new StringBuilder("\"arquivos\":[");
                for (int i = 0; i < lista.Count; i++)
                {
                    ArquivoEntregue a = lista[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"nome\":").Append(JsonSimples.Texto(a.Nome))
                      .Append(",\"bytes\":").Append(a.Bytes.ToString(CultureInfo.InvariantCulture))
                      .Append(",\"modificadoEm\":").Append(JsonSimples.Texto(Iso(a.ModificadoEmUtc)))
                      .Append(",\"podeLer\":").Append(a.PodeLer ? "true" : "false").Append('}');
                }
                sb.Append("],\"pasta\":").Append(JsonSimples.Texto(pasta.Caminho));
                sb.Append(",\"truncado\":").Append(truncado ? "true" : "false");
                r.ExtraJson = sb.ToString();
                return null;
            }
            if (acao == "ler")
            {
                byte[] pedaco;
                long total;
                bool fim;
                DateTime mod;
                string erro = pasta.Ler(nome, inicio, maximo, out pedaco, out total, out fim, out mod);
                if (erro != null) return erro;
                r.ExtraJson = "\"conteudo\":\"" + Convert.ToBase64String(pedaco) + "\""
                    + ",\"inicio\":" + inicio.ToString(CultureInfo.InvariantCulture)
                    + ",\"bytes\":" + pedaco.Length.ToString(CultureInfo.InvariantCulture)
                    + ",\"total\":" + total.ToString(CultureInfo.InvariantCulture)
                    + ",\"fim\":" + (fim ? "true" : "false")
                    + ",\"modificadoEm\":" + JsonSimples.Texto(Iso(mod));
                return null;
            }
            string arquivadoEm;
            string e2 = pasta.Arquivar(nome, DateTime.Now, out arquivadoEm);
            if (e2 != null) return e2;
            r.ExtraJson = "\"arquivadoEm\":" + JsonSimples.Texto(arquivadoEm);
            return null;
        }

        static string Iso(DateTime utc)
        {
            return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        public int IntervaloEstavelMs = 200;

        /// Espera a tela PARAR DE MUDAR: impressão (dHash) a cada ~200 ms; estável = igual por "quietoMs". O cursor de texto
        /// piscando muda um ou dois bits: distância ≤ 2 conta como igual (a referência só anda quando passa disso).
        string EsperarEstavel(Comando c, Resultado r)
        {
            int ate, quieto;
            if (!InteiroOpcional(c.Args, "ateMs", 500, 15000, 5000, out ate)) return "argumentos_invalidos";
            if (!InteiroOpcional(c.Args, "quietoMs", 200, 2000, 600, out quieto)) return "argumentos_invalidos";
            bool comFoto = false;
            if (Presente(c.Args, "comFoto"))
            {
                if (!(c.Args["comFoto"] is bool)) return "argumentos_invalidos";
                comFoto = (bool)c.Args["comFoto"];
            }
            if (comFoto)
            {
                int q; string f;
                string e0 = LerArgsDaFoto(c.Args, out q, out f);
                if (e0 != null) return e0;
                Rectangle? regiaoDaFoto;
                e0 = LerRegiao(c.Args, out regiaoDaFoto);
                if (e0 != null) return e0;
            }
            if (quieto > ate - 250) quieto = ate - 250; // senão o "estável" nunca seria alcançável antes do prazo
            Stopwatch relogio = Stopwatch.StartNew();
            string referencia = null;
            long desde = 0;
            bool estavel = false;
            while (true)
            {
                if (_pausado()) return "parado_na_tela";
                string impressao;
                string erro = ImpressaoAgora(out impressao);
                if (erro != null) return erro;
                long agora = relogio.ElapsedMilliseconds;
                int d = referencia == null ? -1 : Impressao.Distancia(impressao, referencia);
                if (d < 0 || d > 2) { referencia = impressao; desde = agora; }
                if (agora - desde >= quieto) { estavel = true; break; }
                if (agora >= ate) break;
                int falta = (int)Math.Max(1, Math.Min((long)IntervaloEstavelMs, ate - agora));
                if (!Dormir(falta)) return "parado_na_tela";
            }
            r.Estavel = estavel;
            r.EsperouMs = (int)Math.Min(int.MaxValue, relogio.ElapsedMilliseconds);
            if (comFoto) return Foto(c, r);
            return null;
        }

        /// Só a impressão (dHash) da tela de agora; não gera imagem. Tela preta/captura recusada = sessao_sem_tela.
        string ImpressaoAgora(out string impressao)
        {
            impressao = null;
            bool capturaFalhou = false;
            try
            {
                using (Bitmap b = _pc.Capturar())
                {
                    byte[] bgr; int stride;
                    Imagens.Bytes(b, out bgr, out stride);
                    Rectangle faixa = _pc.AreaDaFaixa();
                    if (!Impressao.TodaPreta(bgr, stride, b.Width, b.Height, faixa))
                    {
                        impressao = Impressao.DaArea(bgr, stride, b.Width, b.Height, new Rectangle(0, 0, b.Width, b.Height), faixa);
                        return null;
                    }
                }
            }
            catch (Exception) { capturaFalhou = true; }
            _detalheSemTela = Sessao.Detalhe(SessaoDeForma(), capturaFalhou);
            return "sessao_sem_tela";
        }

        /// janelas {}: as janelas de primeiro nível (até 40), a da frente primeiro; marca as proibidas.
        string Janelas(Resultado r)
        {
            List<JanelaListada> lista = _pc.Janelas(JANELAS_MAXIMAS);
            r.Janelas = lista ?? new List<JanelaListada>();
            if (r.Janelas.Count > JANELAS_MAXIMAS) r.Janelas.RemoveRange(JANELAS_MAXIMAS, r.Janelas.Count - JANELAS_MAXIMAS);
            return null;
        }

        /// ativar_janela {id} ou {tituloContem}: traz a janela para a frente. Nunca uma janela proibida.
        string AtivarJanela(Comando c)
        {
            object v;
            string id = c.Args.TryGetValue("id", out v) ? v as string : null;
            bool pedeId = Presente(c.Args, "id");
            string trecho = null;
            if (pedeId)
            {
                if (string.IsNullOrEmpty(id) || id.Length > 20) return "argumentos_invalidos";
                foreach (char ch in id) if (ch < '0' || ch > '9') return "argumentos_invalidos";
            }
            else
            {
                object vt;
                string bruto = c.Args.TryGetValue("tituloContem", out vt) ? vt as string : null; // só texto de verdade
                if (bruto == null) return "argumentos_invalidos";
                trecho = RegrasDoNavegador.Normalizar(bruto).Trim();
                if (trecho.Length == 0 || trecho.Length > 200) return "argumentos_invalidos";
            }
            List<JanelaListada> todas = _pc.Janelas(JANELAS_PROCURADAS) ?? new List<JanelaListada>();
            JanelaListada alvo = null;
            bool achouProibida = false;
            foreach (JanelaListada j in todas)
            {
                bool bate = pedeId ? j.Id == id : RegrasDoNavegador.Normalizar(j.Info.Titulo ?? "").Contains(trecho);
                if (!bate) continue;
                if (Travas.MotivoDaJanela(j.Info) != null) { achouProibida = true; continue; }
                alvo = j;
                break; // a mais recente na ordem das janelas
            }
            if (alvo == null) return achouProibida ? "janela_proibida" : "janela_nao_encontrada";
            string erro = ConferirTela();
            if (erro != null) return erro;
            if (!_pc.AtivarJanela(alvo.Info.Handle)) return "falha_no_windows";
            Assentar();
            return null;
        }

        const int PROGRAMAS_PROCURADOS = 3000;

        /// abrir_programa {atalho}: o atalho CADASTRADO (prioridade) ou, sem ele, um programa INSTALADO achado pelo nome.
        /// Nome sensível (terminal, registro, instalador, banco...) é sempre recusado.
        string AbrirPrograma(Comando c, Resultado r)
        {
            string nome = RegrasDoNavegador.Texto(c.Args, "atalho");
            if (!Travas.NomeDeProgramaValido(nome)) return "atalho_fora_da_lista";
            if (ProgramasInstalados.NomeSensivel(nome)) return "programa_proibido";
            if (_atalhos.Contains(nome))
            {
                string caminho = Path.Combine(_pastaDosAtalhos, nome + ".lnk");
                // O caminho final tem que continuar dentro da pasta fixa (nome já sem barras; conferido de novo).
                string pasta = Path.GetFullPath(_pastaDosAtalhos).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!Path.GetFullPath(caminho).StartsWith(pasta, StringComparison.OrdinalIgnoreCase)) return "atalho_fora_da_lista";
                if (_pc.AtalhoExiste(caminho))
                {
                    if (UsarOQueJaEstaAberto(_pc.AlvoDoAtalho(caminho), nome, r)) return null;
                    if (!_pc.AbrirAtalho(caminho)) return "falha_no_windows";
                    Assentar();
                    return null;
                }
                // cadastrado mas sem o arquivo: tenta entre os instalados (cadastrar deixou de ser obrigatório)
            }
            List<AtalhoInstalado> todos = _pc.AtalhosInstalados(PROGRAMAS_PROCURADOS) ?? new List<AtalhoInstalado>();
            bool descartouSensivel, semAlvo;
            List<AtalhoInstalado> candidatos = ProgramasInstalados.Candidatos(nome, todos, _pc.AlvoDoAtalho, out descartouSensivel, out semAlvo);
            if (candidatos.Count == 0)
            {
                // Sempre devolve a lista dos instalados (só nomes, sem os sensíveis) para a I.A escolher o certo por outro
                // nome em vez de desistir ou cair no site — mesmo quando o que batia era sensível ou sem alvo legível
                // (ex.: pediu "planilha" e o atalho é "Excel").
                List<string> nomes = ProgramasInstalados.Nomes(todos, ProgramasInstalados.SUGESTOES_MAXIMAS);
                if (nomes.Count > 0) r.Texto = string.Join("\n", nomes.ToArray());
                return descartouSensivel ? "programa_proibido" : (semAlvo ? "atalho_sem_alvo" : "programa_nao_encontrado");
            }
            AtalhoInstalado escolhido = ProgramasInstalados.Escolha(nome, candidatos);
            if (escolhido == null)
            {
                int n = Math.Min(ProgramasInstalados.OPCOES_MAXIMAS, candidatos.Count);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < n; i++) { if (i > 0) sb.Append('\n'); sb.Append(candidatos[i].Nome); }
                r.Texto = sb.ToString();
                return "varios_programas";
            }
            if (UsarOQueJaEstaAberto(_pc.AlvoDoAtalho(escolhido.Caminho), escolhido.Nome, r)) return null;
            if (!_pc.AbrirAtalho(escolhido.Caminho)) return "falha_no_windows";
            Assentar();
            return null;
        }

        /// O programa já tem janela aberta? Traz ela para a frente em vez de abrir outra (o texto do resultado avisa a I.A).
        bool UsarOQueJaEstaAberto(string alvo, string nomeDoAtalho, Resultado r)
        {
            JanelaListada j;
            try { j = ProgramaJaAberto.Escolher(_pc.Janelas(JANELAS_PROCURADAS), alvo, nomeDoAtalho); }
            catch (Exception) { return false; }
            if (j == null) return false;
            if (ConferirTela() != null || !_pc.AtivarJanela(j.Info.Handle)) return false; // não deu para trazer: abre como antes
            Assentar();
            r.Texto = "ja_estava_aberto: trouxe para a frente a janela que já estava aberta (\"" + Travas.TextoCurto(j.Info.Titulo) + "\"), sem abrir outra.";
            return true;
        }

        /// abrir_site {alvo}: nome conhecido ("youtube") ou endereço; as regras são as do navegador do Vesperian.
        string AbrirSite(Comando c, Resultado r)
        {
            string alvo = RegrasDoNavegador.Texto(c.Args, "alvo");
            if (string.IsNullOrEmpty(alvo)) return "argumentos_invalidos";
            string motivo;
            string url = RegrasDoNavegador.SiteDoAgente(alvo, out motivo);
            if (url == null) { r.Texto = motivo; return "site_bloqueado"; }
            if (!_pc.AbrirSite(url)) return "falha_no_windows";
            Assentar();
            return null;
        }

        /// trocar_janela {tituloContem} ou {areaDeTrabalho:true}: tira o foco de uma janela proibida SEM mexer nela. Traz
        /// uma janela permitida para a frente (nunca uma proibida) ou minimiza tudo para mostrar a área de trabalho.
        /// Não digita, não clica e não fecha nada.
        string TrocarJanela(Comando c)
        {
            object v;
            bool area = c.Args.TryGetValue("areaDeTrabalho", out v) && v is bool && (bool)v;
            if (Presente(c.Args, "areaDeTrabalho") && !(v is bool)) return "argumentos_invalidos";
            if (!area) return AtivarJanela(c);
            string erro = ConferirTela();
            if (erro != null) return erro;
            if (!_pc.MostrarAreaDeTrabalho()) return "falha_no_windows";
            Assentar();
            return null;
        }

        /// conferir: não age. Captura UMA vez e a reaproveita no estado.
        string Conferir(Comando c, out Rectangle? regiao)
        {
            string erro = LerRegiao(c.Args, out regiao);
            if (erro != null) return erro;
            try { LiberarTela(); _telaDoComando = _pc.Capturar(); } catch (Exception) { _telaDoComando = null; }
            return null;
        }

        string Alvo(Comando c, Resultado r)
        {
            Point p;
            string erro = Ponto(c.Args, "x", "y", out p);
            if (erro != null) return erro;
            erro = TravasDoPonto(p);
            if (erro != null) return erro;
            AlvoInfo a = null;
            try { a = _pc.AlvoNoPonto(p.X, p.Y); } catch (Exception) { }
            if (a == null) a = new AlvoInfo();
            AlvoInfo limpo = new AlvoInfo();
            limpo.Senha = a.Senha;
            // Campo de senha: nem o nome sai (o valor nunca é lido; o nome some por garantia).
            limpo.Nome = a.Senha ? "" : Travas.TextoCurto(a.Nome);
            limpo.Papel = Travas.TextoCurto(a.Papel);
            limpo.Classe = Travas.TextoCurto(a.Classe);
            limpo.Processo = Travas.TextoCurto(a.Processo);
            limpo.Janela = Travas.TextoCurto(a.Janela);
            r.Alvo = limpo;
            return null;
        }

        string LerJanela(Comando c, Resultado r)
        {
            int maximo;
            if (!InteiroOpcional(c.Args, "maximo", 1, ITENS_MAXIMOS, ITENS_PADRAO, out maximo)) return "argumentos_invalidos";
            string m = Travas.MotivoDaJanela(_pc.JanelaDaFrente());
            if (m != null) return m;
            ItensDaJanela lidos = null;
            try { lidos = _pc.LerJanela(maximo); } catch (Exception) { }
            List<ItemNaEscala> saida = new List<ItemNaEscala>();
            bool truncado = false;
            if (lidos != null)
            {
                truncado = lidos.Truncado;
                Size tela = _pc.TamanhoDaTela();
                foreach (ItemDaJanela it in lidos.Itens)
                {
                    if (it == null || it.Senha) continue; // campo de senha: nunca
                    string texto = Travas.TextoCurto(it.Texto);
                    if (texto.Length == 0) continue;
                    Rectangle e = Escala.ParaEscala(it.Retangulo, tela.Width, tela.Height, _lado);
                    if (e.IsEmpty) continue;
                    if (saida.Count >= maximo) { truncado = true; break; }
                    ItemNaEscala n = new ItemNaEscala();
                    n.Texto = texto;
                    n.Papel = Travas.TextoCurto(it.Papel);
                    n.Retangulo = e;
                    saida.Add(n);
                }
            }
            r.Itens = saida;
            r.Truncado = truncado;
            return null;
        }

        // ── elementos e clicar pelo nome ───────────────────────────────────────────────
        // Mesma leitura do ler_janela (controles Win32 + acessibilidade MSAA, até 500 ms), com um ID por elemento. O id é
        // um resumo do papel, do nome e do retângulo REAL: se a janela mudou de lugar ou o nome mudou, o id deixa de existir
        // e o clique é recusado (elemento_mudou). Nunca o valor de um campo; campo de senha só marcado e sem nome.

        public const int ELEMENTOS_MAXIMOS = 150;

        /// "e" + 8 hexadecimais de SHA-1("papel|nome|esq|topo|larg|alt"): estável enquanto o elemento não mudar.
        public static string IdDoElemento(string papel, string nome, Rectangle real)
        {
            string chave = (papel ?? "") + "|" + (nome ?? "") + "|" + real.Left + "|" + real.Top + "|" + real.Width + "|" + real.Height;
            using (System.Security.Cryptography.SHA1 h = System.Security.Cryptography.SHA1.Create())
            {
                byte[] d = h.ComputeHash(Encoding.UTF8.GetBytes(chave));
                StringBuilder sb = new StringBuilder("e");
                for (int i = 0; i < 4; i++) sb.Append(d[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static bool IdValido(string id)
        {
            if (id == null || id.Length != 9 || id[0] != 'e') return false;
            for (int i = 1; i < id.Length; i++)
            {
                char ch = id[i];
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f'))) return false;
            }
            return true;
        }

        /// Os elementos da janela da frente, já filtrados (sem texto vazio) e com id.
        /// Erro de janela proibida volta em "erro".
        List<ItemNaEscala> LerElementos(int maximo, out bool truncado, out string erro)
        {
            truncado = false;
            erro = Travas.MotivoDaJanela(_pc.JanelaDaFrente());
            List<ItemNaEscala> saida = new List<ItemNaEscala>();
            if (erro != null) return saida;
            ItensDaJanela lidos = null;
            try { lidos = _pc.LerJanela(ITENS_MAXIMOS); } catch (Exception) { }
            if (lidos == null) return saida;
            truncado = lidos.Truncado;
            Size tela = _pc.TamanhoDaTela();
            foreach (ItemDaJanela it in lidos.Itens)
            {
                if (it == null) continue;
                Rectangle e = Escala.ParaEscala(it.Retangulo, tela.Width, tela.Height, _lado);
                if (e.IsEmpty) continue;
                ItemNaEscala n = new ItemNaEscala();
                n.Retangulo = e;
                n.Real = it.Retangulo;
                if (it.Senha)
                {
                    n.Senha = true;
                    n.Texto = "";
                    n.Papel = "senha";
                    n.Id = IdDoElemento("senha", "", it.Retangulo);
                }
                else
                {
                    string texto = Travas.TextoCurto(it.Texto);
                    if (texto.Length == 0) continue;
                    n.Texto = texto;
                    n.Papel = Travas.TextoCurto(it.Papel);
                    n.Desabilitado = it.Desabilitado;
                    n.Id = IdDoElemento(n.Papel, texto, it.Retangulo);
                }
                if (saida.Count >= maximo) { truncado = true; break; }
                saida.Add(n);
            }
            return saida;
        }

        string Elementos(Comando c, Resultado r)
        {
            int maximo;
            if (!InteiroOpcional(c.Args, "maximo", 1, ELEMENTOS_MAXIMOS, ELEMENTOS_MAXIMOS, out maximo)) return "argumentos_invalidos";
            bool truncado;
            string erro;
            List<ItemNaEscala> lista = LerElementos(maximo, out truncado, out erro);
            if (erro != null) return erro;
            r.Itens = lista;
            r.Truncado = truncado;
            return null;
        }

        /// Clica no centro do elemento achado numa lista NOVA, agora: por id (tem de existir igual) ou por nome (e papel).
        string ClicarElemento(Comando c)
        {
            string id = RegrasDoNavegador.Texto(c.Args, "id");
            string nome = RegrasDoNavegador.Texto(c.Args, "nome");
            string papel = RegrasDoNavegador.Texto(c.Args, "papel");
            bool temId = !string.IsNullOrEmpty(id);
            if (temId && !IdValido(id)) return "argumentos_invalidos";
            if (!temId && string.IsNullOrEmpty(nome)) return "argumentos_invalidos";
            int vezes = RegrasDoNavegador.Booleano(c.Args, "duplo") ? 2 : 1;
            bool truncado;
            string erro;
            List<ItemNaEscala> lista = LerElementos(ITENS_MAXIMOS, out truncado, out erro);
            if (erro != null) return erro;
            ItemNaEscala alvo = null;
            int achados = 0;
            foreach (ItemNaEscala it in lista)
            {
                bool bate;
                if (temId) bate = it.Id == id;
                else bate = !it.Senha && string.Equals(it.Texto, nome, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrEmpty(papel) || string.Equals(it.Papel, papel, StringComparison.OrdinalIgnoreCase));
                if (!bate) continue;
                achados++;
                if (alvo == null) alvo = it;
            }
            if (alvo == null) return temId ? "elemento_mudou" : "elemento_nao_encontrado";
            if (achados > 1 && !temId) return "elemento_repetido";
            // com id e nome juntos (a I.A manda os dois): o nome tem de ser o do id; senão o elemento não é o mesmo
            if (temId && !string.IsNullOrEmpty(nome) && !alvo.Senha
                && !string.Equals(alvo.Texto, nome, StringComparison.OrdinalIgnoreCase)) return "elemento_mudou";
            if (alvo.Senha) return "campo_de_senha";
            if (alvo.Desabilitado) return "elemento_desabilitado";
            Rectangle real = alvo.Real;
            if (real.IsEmpty) return "elemento_mudou";
            Point p = new Point(real.Left + real.Width / 2, real.Top + real.Height / 2);
            erro = TravasDoPonto(p);
            if (erro != null) return erro;
            erro = ConferirTela();
            if (erro != null) return erro;
            int n = vezes;
            _pc.Clicar(p.X, p.Y, "esquerdo", n);
            Assentar();
            return null;
        }

        string AreaDeTransferencia(Comando c, Resultado r)
        {
            string acao = RegrasDoNavegador.Texto(c.Args, "acao");
            if (acao != "ler" && acao != "escrever") return "argumentos_invalidos";
            string texto = null;
            if (acao == "escrever")
            {
                object v;
                if (!c.Args.TryGetValue("texto", out v)) return "argumentos_invalidos";
                texto = v as string;
                if (texto == null || texto.Length > AREA_MAXIMA) return "argumentos_invalidos";
            }
            string erro = TravasDaJanelaEDoFoco();
            if (erro != null) return erro;
            if (acao == "ler")
            {
                string lido = _pc.AreaLer() ?? "";
                bool corta = lido.Length > AREA_MAXIMA;
                if (corta) lido = lido.Substring(0, AREA_MAXIMA);
                r.Texto = lido;
                r.Truncado = corta;
                return null;
            }
            return _pc.AreaEscrever(texto) ? null : "falha_no_windows";
        }

        /// colar = escrever na área de transferência + ctrl+v. A área FICA com o texto colado: o programa de destino pode
        /// ler o Ctrl+V depois de qualquer espera (Electron, Delphi ocupados) e restaurar o texto antigo antes
        /// disso colaria dado errado, sem erro, em campo fiscal. Só restaura se o Ctrl+V nem chegou a sair.
        string Colar(Comando c)
        {
            object valor;
            string texto = c.Args.TryGetValue("texto", out valor) ? valor as string : null; // só texto de verdade
            if (string.IsNullOrEmpty(texto) || texto.Length > AREA_MAXIMA) return "argumentos_invalidos";
            string erro = TravasDoTeclado();
            if (erro != null) return erro;
            string antes = null;
            try { antes = _pc.AreaLer(); } catch (Exception) { }
            if (!_pc.AreaEscrever(texto)) return "falha_no_windows";
            bool enviou = false;
            try
            {
                List<ushort> mods = new List<ushort>(new ushort[] { Teclas.VK_CONTROL });
                _pc.Tecla(mods, (ushort)'V', false);
                enviou = true;
            }
            finally
            {
                // Ctrl+V não saiu: nada vai ler a área, então devolve o que a pessoa tinha (só texto; imagem não volta).
                if (!enviou && antes != null) { try { _pc.AreaEscrever(antes); } catch (Exception) { } }
            }
            Assentar();
            return null;
        }

        // ── travas ───────────────────────────────────────────────────────

        string TravasDoPonto(Point real)
        {
            if (_pc.AreaDaFaixa().Contains(real)) return "ponto_na_faixa";
            string m = Travas.MotivoDaJanela(_pc.JanelaDaFrente());
            if (m != null) return m;
            InfoJanela noPonto = _pc.JanelaNoPonto(real.X, real.Y);
            if (noPonto != null && noPonto.DesteProcesso) return "ponto_na_faixa";
            return Travas.MotivoDaJanela(noPonto);
        }

        /// Janela da frente proibida ou foco em campo de senha (sem olhar a tela).
        string TravasDaJanelaEDoFoco()
        {
            string m = Travas.MotivoDaJanela(_pc.JanelaDaFrente());
            if (m != null) return m;
            if (_pc.FocoEmCampoDeSenha()) return "campo_de_senha";
            return null;
        }

        string TravasDoTeclado()
        {
            string m = TravasDaJanelaEDoFoco();
            if (m != null) return m;
            return ConferirTela();
        }

        string SessaoDeForma()
        {
            try { return _pc.EstadoDaSessao() ?? "desconhecida"; } catch (Exception) { return "desconhecida"; }
        }

        /// Antes de agir: a sessão tem tela? (foto preta ou captura recusada = sessão desconectada.)
        string ConferirTela()
        {
            bool capturaFalhou = false;
            try
            {
                using (Bitmap b = _pc.Capturar())
                    if (!SemTela(b)) return null;
            }
            catch (Exception) { capturaFalhou = true; }
            _detalheSemTela = Sessao.Detalhe(SessaoDeForma(), capturaFalhou);
            return "sessao_sem_tela";
        }

        bool SemTela(Bitmap b)
        {
            byte[] bgr; int stride;
            Imagens.Bytes(b, out bgr, out stride);
            return Impressao.TodaPreta(bgr, stride, b.Width, b.Height, _pc.AreaDaFaixa());
        }

        void Assentar()
        {
            if (AssentarMs > 0) Thread.Sleep(AssentarMs);
        }

        static void Pausa(int ms)
        {
            if (ms > 0) Thread.Sleep(ms);
        }

        /// Espera em pedaços; false se a pessoa apertou Parar no meio.
        bool Dormir(int ms)
        {
            DateTime fim = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < fim)
            {
                if (_pausado()) return false;
                int falta = (int)(fim - DateTime.UtcNow).TotalMilliseconds;
                Thread.Sleep(Math.Max(1, Math.Min(100, falta)));
            }
            return !_pausado();
        }

        // ── estado (em toda resposta) ────────────────────────────────────

        void Estado(Resultado r, Rectangle? regiao)
        {
            Size real = Size.Empty;
            try { real = _pc.TamanhoDaTela(); } catch (Exception) { }
            r.Tela = Escala.DaFoto(Math.Max(1, real.Width), Math.Max(1, real.Height), _lado);
            try { r.Janela = _pc.JanelaDaFrente(); } catch (Exception) { r.Janela = new InfoJanela(); }
            try
            {
                string s = _pc.EstadoDaSessao();
                if (s == "ativa" || s == "desconectada" || s == "bloqueada" || s == "desconhecida") r.Sessao = s;
            }
            catch (Exception) { r.Sessao = "desconhecida"; }
            try
            {
                // foto/conferir já capturaram: a mesma captura serve (nenhuma ação aconteceu depois dela).
                Bitmap b = _telaDoComando;
                bool dono = false;
                if (b == null) { b = _pc.Capturar(); dono = true; }
                try
                {
                    byte[] bgr; int stride;
                    Imagens.Bytes(b, out bgr, out stride);
                    Rectangle faixa = _pc.AreaDaFaixa();
                    // Tela preta (sessão sem tela): sem impressão (null), para nunca "conferir" uma tela preta.
                    if (Impressao.TodaPreta(bgr, stride, b.Width, b.Height, faixa)) r.Impressao = null;
                    else
                    {
                        Rectangle area = regiao.HasValue ? regiao.Value : new Rectangle(0, 0, b.Width, b.Height);
                        r.Impressao = Impressao.DaArea(bgr, stride, b.Width, b.Height, area, faixa);
                    }
                }
                finally { if (dono) b.Dispose(); }
            }
            catch (Exception) { r.Impressao = null; }
            try
            {
                List<string> t = _pc.TextosDaFrente(TEXTOS_MAXIMOS);
                r.Textos = t ?? new List<string>();
            }
            catch (Exception) { r.Textos = new List<string>(); }
        }
    }

    /// Bitmap → bytes BGR, JPEG em base64.
    static class Imagens
    {
        public static void Bytes(Bitmap b, out byte[] bgr, out int stride)
        {
            Rectangle r = new Rectangle(0, 0, b.Width, b.Height);
            BitmapData d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                stride = Math.Abs(d.Stride);
                bgr = new byte[stride * b.Height];
                if (d.Stride > 0) Marshal.Copy(d.Scan0, bgr, 0, bgr.Length);
                else
                    for (int y = 0; y < b.Height; y++)
                        Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), bgr, y * stride, stride);
            }
            finally { b.UnlockBits(d); }
        }

        public static byte[] Jpeg(Bitmap origem, int largura, int altura, long qualidade)
        {
            using (Bitmap menor = new Bitmap(largura, altura, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(menor))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(origem, 0, 0, largura, altura);
                }
                ImageCodecInfo codec = null;
                foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                    if (c.MimeType == "image/jpeg") { codec = c; break; }
                using (MemoryStream ms = new MemoryStream())
                {
                    if (codec == null) menor.Save(ms, ImageFormat.Jpeg);
                    else
                    {
                        EncoderParameters p = new EncoderParameters(1);
                        p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, qualidade);
                        menor.Save(ms, codec, p);
                    }
                    return ms.ToArray();
                }
            }
        }

        public static byte[] Png(Bitmap origem, int largura, int altura)
        {
            using (Bitmap menor = new Bitmap(largura, altura, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(menor))
                {
                    g.InterpolationMode = (largura == origem.Width && altura == origem.Height) ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
                    g.DrawImage(origem, 0, 0, largura, altura);
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    menor.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        public static string PngBase64(Bitmap origem, int largura, int altura)
        {
            return Convert.ToBase64String(Png(origem, largura, altura));
        }

        /// O quadro do fluxo ao vivo: lado maior ≤ ladoMaximo, JPEG na qualidade pedida; se passar do teto, comprime mais e
        /// reduz (até 4 tentativas). null = não coube.
        public static byte[] JpegDoFluxo(Bitmap tela, int ladoMaximo, long qualidade, int maximoBytes)
        {
            int lado = Math.Max(320, ladoMaximo);
            long q = Math.Max(20, Math.Min(95, qualidade));
            for (int tentativa = 0; tentativa < 4; tentativa++)
            {
                double f = Math.Min(1.0, (double)lado / Math.Max(tela.Width, tela.Height));
                int l = Math.Max(1, (int)Math.Round(tela.Width * f)), a = Math.Max(1, (int)Math.Round(tela.Height * f));
                byte[] jpeg = Jpeg(tela, l, a, q);
                if (jpeg.Length <= maximoBytes) return jpeg;
                q = Math.Max(20, q - 15);
                lado = lado * 3 / 4;
            }
            return null;
        }

        public static string JpegBase64(Bitmap origem, int largura, int altura, long qualidade)
        {
            return Convert.ToBase64String(Jpeg(origem, largura, altura, qualidade));
        }

        /// Miniatura ao vivo: base64 com no máximo 80 KB (reduz tamanho e qualidade até caber). null = não coube.
        public static string Miniatura(Bitmap tela, int maximoBase64)
        {
            int lado = 720;
            long[] qualidades = new long[] { 55, 40, 30 };
            for (int tentativa = 0; tentativa < 4; tentativa++)
            {
                double f = Math.Min(1.0, (double)lado / Math.Max(tela.Width, tela.Height));
                int l = Math.Max(1, (int)Math.Round(tela.Width * f)), a = Math.Max(1, (int)Math.Round(tela.Height * f));
                foreach (long q in qualidades)
                {
                    string b64 = JpegBase64(tela, l, a, q);
                    if (b64.Length <= maximoBase64) return b64;
                }
                lado = lado * 3 / 4;
            }
            return null;
        }
    }

    /// Diz se a tela mudou entre dois quadros sem comparar todos os pixels: amostra uma grade (um ponto a cada "passo" pixels, em
    /// tons de cinza) e compara. Pura e testável. Uma letra digitada num campo muda alguns pontos da grade de 8 px; o piscar do
    /// cursor de texto (poucos pixels) fica abaixo do mínimo de pontos.
    static class DetectorDeMudanca
    {
        public const int PASSO = 8;
        public const int LIMIAR_POR_PONTO = 24;
        public const int MINIMO_DE_PONTOS = 3;

        /// bgr: bytes de 24 bits por pixel (como Imagens.Bytes); devolve os tons de cinza da grade.
        public static byte[] Amostrar(byte[] bgr, int stride, int largura, int altura, int passo)
        {
            int p = Math.Max(1, passo);
            int cols = (largura + p - 1) / p, linhas = (altura + p - 1) / p;
            byte[] r = new byte[cols * linhas];
            int i = 0;
            for (int y = 0; y < altura; y += p)
            {
                int linha = y * stride;
                for (int x = 0; x < largura; x += p)
                {
                    int o = linha + x * 3;
                    r[i++] = (byte)((bgr[o] * 29 + bgr[o + 1] * 150 + bgr[o + 2] * 77) >> 8);
                }
            }
            return r;
        }

        /// Mudou? Sem quadro anterior (ou de tamanho diferente) = mudou.
        public static bool Mudou(byte[] antes, byte[] agora)
        {
            if (antes == null || agora == null || antes.Length != agora.Length) return true;
            int pontos = 0;
            for (int i = 0; i < agora.Length; i++)
            {
                int d = antes[i] - agora[i];
                if (d < 0) d = -d;
                if (d >= LIMIAR_POR_PONTO && ++pontos >= MINIMO_DE_PONTOS) return true;
            }
            return false;
        }
    }

    // ── Laço HTTP (contrato §6) ──────────────────────────────────────────────

    class PasseRecusadoException : Exception
    {
        public PasseRecusadoException() : base("401") { }
    }

    /// Avisos para a faixa e a bandeja (a implementação real atualiza a faixa).
    interface IAvisos
    {
        /// situacao: "conectando", "conectado", "trabalhando", "reconectando", "parado_pelo_servidor", "revogado".
        void Situacao(string situacao, string detalhe);
    }

    class Agente
    {
        public const string VERSAO = "1.11.0";

        /// O que ESTE programa sabe fazer (anunciado no "entrar"; o servidor só usa o que está aqui). Cada nome tem o
        /// comando/argumento correspondente no Executor.
        public static readonly string[] CAPACIDADES = new string[]
        {
            "foto_regiao", "foto_lado", "foto_png", "clique_meio", "clique_triplo", "clique_modificadores", "arrastar", "mover",
            "botao_do_mouse", "cursor", "rolar_horizontal", "tecla_repetir", "tecla_segurar", "alvo", "ler_janela",
            "area_de_transferencia", "colar", "estado_da_sessao",
            // ("arquivos" só é anunciada com a pasta de entregas pronta: ver CapacidadesJson)
            "esperar_estavel", "janelas",
            // abrir site, abrir programa instalado pelo nome (sem atalho cadastrado) e trocar de janela
            "abrir_site", "programa_instalado", "trocar_janela",
            // listar os elementos da janela e clicar pelo NOME (acessibilidade do Windows, a mesma do "alvo")
            "elementos",
            // mouse visível (trajetória suave, realce do clique, cursor na foto) e ponteiros coloridos de equipe
            "mouse_visivel", "cursor_na_foto", "ponteiro_colorido",
            // tela ao vivo por fluxo de quadros (POST /fluxo, só quando a tela muda)
            "fluxo_ao_vivo"
        };
        public const int MINIATURA_MAXIMA = 80 * 1024;

        readonly string _servidor;
        readonly string _passe;
        readonly IComputador _pc;
        readonly IAvisos _avisos;
        readonly Executor _executor;
        readonly PastaDeEntregas _entregas;
        readonly ManualResetEvent _sair = new ManualResetEvent(false);
        readonly object _travaQuadros = new object();
        volatile bool _pausado;
        bool _quadrosAtivos;
        int _quadrosIntervaloMs = 1000;
        DateTime _quadrosAte = DateTime.MinValue;
        // o fluxo de quadros (quando há alguém assistindo no painel)
        bool _fluxoPedido;
        int _fluxoQps = 10, _fluxoQualidade = 60, _fluxoLado = 1280;
        public const int FLUXO_MAXIMO_BYTES = 280 * 1024;
        Thread _laco, _lacoDosQuadros;
        int _intervaloMs = 0;
        bool _semTelaOciosa;

        public int EsperaInicialMs = 2000;
        /// Teto da espera entre tentativas: abaixo dos 60 s em que o servidor considera o PC "fora do ar".
        public int EsperaMaximaMs = 15000;
        public int TempoDoProximoMs = 40000;
        public string PcId;
        public string Nome;
        public bool Revogado;
        public Action<string> Log = delegate { };

        public Agente(string servidor, string passe, IComputador pc, IAvisos avisos, string pastaDosAtalhos)
            : this(servidor, passe, pc, avisos, pastaDosAtalhos, null)
        {
        }

        /// pastaDeEntregas: o caminho configurado (null = sem pasta: capacidade "arquivos" não anunciada). O programa a cria
        /// se não existir; se não conseguir criar/abrir, "arquivos" responde pasta_indisponivel e não é anunciada.
        public Agente(string servidor, string passe, IComputador pc, IAvisos avisos, string pastaDosAtalhos, string pastaDeEntregas)
        {
            _servidor = servidor.TrimEnd('/');
            _passe = passe;
            _pc = pc;
            _avisos = avisos;
            _executor = new Executor(pc, pastaDosAtalhos, delegate { return _pausado; });
            if (pastaDeEntregas != null)
            {
                string erroDaPasta;
                _entregas = PastaDeEntregas.Preparar(pastaDeEntregas, out erroDaPasta);
                _executor.Entregas = _entregas;
            }
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { } // TLS 1.2
            PrepararRede();
        }

        /// O .NET Framework deixa só 2 conexões por servidor: o "proximo" (espera longa), as miniaturas e o "resultado"
        /// entravam na fila uns dos outros e estouravam o tempo (o PC "caía" sem a rede ter caído).
        /// Conexão parada há muito tempo costuma já ter sido fechada pelo proxy/roteador: descarta antes de reaproveitar.
        public static void PrepararRede()
        {
            try
            {
                if (ServicePointManager.DefaultConnectionLimit < 16) ServicePointManager.DefaultConnectionLimit = 16;
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.MaxServicePointIdleTime = 20000;
            }
            catch (Exception) { }
        }

        /// Última vez que o laço deu sinal de vida (o vigia do Programa reinicia o agente se ele travar de vez).
        long _vivoEm = DateTime.UtcNow.Ticks;
        public DateTime VivoEm { get { return new DateTime(Interlocked.Read(ref _vivoEm), DateTimeKind.Utc); } }
        void Vivo() { Interlocked.Exchange(ref _vivoEm, DateTime.UtcNow.Ticks); }

        public Executor Executor { get { return _executor; } }
        public bool Pausado { get { return _pausado; } }

        /// A pessoa apertou "Parar" na faixa: nenhum comando é aceito até "Continuar".
        public void Pausar()
        {
            _pausado = true;
            _executor.SoltarTudo();
            Log("pausado na tela");
        }

        public void Continuar()
        {
            _pausado = false;
            Log("continuado na tela");
        }

        public void Iniciar()
        {
            _laco = new Thread(Laco);
            _laco.IsBackground = true;
            _laco.Name = "Agente";
            _laco.Start();
            _lacoDosQuadros = new Thread(LacoDosQuadros);
            _lacoDosQuadros.IsBackground = true;
            _lacoDosQuadros.Name = "Quadros";
            _lacoDosQuadros.Start();
        }

        public void Encerrar()
        {
            _sair.Set();
        }

        public bool Esperar(int ms)
        {
            return _laco == null || _laco.Join(ms);
        }

        bool Dormir(int ms)
        {
            Vivo();
            bool continua = !_sair.WaitOne(Math.Max(0, ms));
            Vivo();
            return continua;
        }

        void Laco()
        {
            int espera = EsperaInicialMs;
            bool entrou = false;
            while (!_sair.WaitOne(0))
            {
                try
                {
                    if (!entrou)
                    {
                        _avisos.Situacao("conectando", null);
                        Entrar();
                        entrou = true;
                        espera = EsperaInicialMs;
                        _avisos.Situacao(_pausado ? "pausado" : "conectado", Nome);
                    }
                    string resposta = Post("proximo", "{}", TempoDoProximoMs);
                    espera = EsperaInicialMs;
                    Dictionary<string, object> o = JsonSimples.Objeto(string.IsNullOrEmpty(resposta) ? "{}" : resposta);
                    if (o == null) throw new IOException("resposta inválida");
                    AtualizarQuadros(o);
                    object vc;
                    Dictionary<string, object> co = o.TryGetValue("comando", out vc) ? vc as Dictionary<string, object> : null;
                    if (co == null) { VerSessaoOciosa(); if (!Dormir(_intervaloMs)) break; continue; }
                    Comando c = Comando.Ler(co);
                    if (c == null) { Log("comando inválido recebido"); if (!Dormir(_intervaloMs)) break; continue; }
                    if (!_pausado && c.Tipo != "parar") _avisos.Situacao("trabalhando", Descrever(c));
                    Vivo();
                    Resultado r;
                    try { r = _executor.Executar(c); }
                    catch (Exception ex)
                    {
                        // Um defeito num comando não derruba a conexão nem deixa o servidor esperando: volta como erro.
                        Log("comando " + c.Tipo + " falhou por dentro (" + ex.GetType().Name + ")");
                        r = new Resultado(); r.Id = c.Id; r.Ok = false; r.Erro = "erro_interno";
                    }
                    Vivo();
                    Log(c.Tipo + " " + Curto(c.Id) + " " + (r.Ok ? "ok" : ("erro=" + r.Erro)));
                    if (c.Tipo == "parar" && r.Ok) _avisos.Situacao("parado_pelo_servidor", null);
                    else if (r.Erro == "sessao_sem_tela") _avisos.Situacao("sem_tela", r.Detalhe ?? "desconhecida");
                    else if (!_pausado) _avisos.Situacao("conectado", Nome);
                    EnviarResultado(r);
                }
                catch (PasseRecusadoException)
                {
                    Revogado = true;
                    Log("401: passe revogado ou PC removido; o agente parou");
                    _avisos.Situacao("revogado", null);
                    _sair.Set();
                    break;
                }
                catch (Exception e)
                {
                    entrou = false;
                    Log("sem conexão (" + e.GetType().Name + "); nova tentativa em " + (espera / 1000) + " s");
                    _avisos.Situacao("reconectando", (espera / 1000) + " s");
                    if (!Dormir(espera)) break;
                    espera = Math.Min(EsperaMaximaMs, espera * 2);
                }
            }
        }

        /// Sem comando para fazer: se a sessão perdeu a tela (desconectada/bloqueada), a faixa e o balão já avisam, sem
        /// esperar um comando falhar. Voltou ao normal = a faixa volta ao normal.
        void VerSessaoOciosa()
        {
            string s;
            try { s = _pc.EstadoDaSessao(); } catch (Exception) { return; }
            if (s == "desconectada" || s == "bloqueada") { _semTelaOciosa = true; _avisos.Situacao("sem_tela", s); }
            else if (_semTelaOciosa && s == "ativa") { _semTelaOciosa = false; _avisos.Situacao(_pausado ? "pausado" : "conectado", Nome); }
        }

        /// A tela mudou de tamanho: o servidor recebe o "entrar" de novo (com o tamanho novo).
        public void Reanunciar()
        {
            Thread t = new Thread(delegate() { try { Entrar(); } catch (Exception) { } });
            t.IsBackground = true;
            t.Start();
        }

        void Entrar()
        {
            Size real = _pc.TamanhoDaTela();
            Size foto = Escala.DaFoto(Math.Max(1, real.Width), Math.Max(1, real.Height));
            string corpo = "{\"versao\":" + JsonSimples.Texto(VERSAO)
                + ",\"maquina\":" + JsonSimples.Texto(Environment.MachineName)
                + ",\"usuarioDoWindows\":" + JsonSimples.Texto(Environment.UserName)
                + ",\"capacidades\":" + CapacidadesJson(_entregas != null)
                + (_entregas != null ? ",\"pastaDeEntregas\":" + JsonSimples.Texto(_entregas.Caminho) : "")
                + ",\"tela\":{\"l\":" + foto.Width + ",\"a\":" + foto.Height + "}"
                // a resolução de verdade (o servidor avisa quando não é 1920×1080)
                + ",\"telaReal\":{\"l\":" + real.Width + ",\"a\":" + real.Height + "}}";
            Dictionary<string, object> o = JsonSimples.Objeto(Post("entrar", corpo, 20000));
            if (o == null) throw new IOException("resposta inválida no entrar");
            PcId = RegrasDoNavegador.Texto(o, "pcId");
            Nome = RegrasDoNavegador.Texto(o, "nome");
            _intervaloMs = (int)Math.Max(0, Math.Min(10000, RegrasDoNavegador.Numero(o, "intervaloMs")));
            List<string> atalhos = new List<string>();
            foreach (object a in RegrasDoNavegador.Lista(o, "atalhos")) { string s = a as string; if (s != null) atalhos.Add(s); }
            _executor.DefinirAtalhos(atalhos);
            Log("entrou (pc " + Curto(PcId) + ", " + atalhos.Count + " atalhos, pasta de entregas " + (_entregas != null ? "pronta" : "indisponível") + ")");
        }

        public static string CapacidadesJson(bool comArquivos)
        {
            List<string> todas = new List<string>(CAPACIDADES);
            if (comArquivos) { todas.Add("arquivos"); }
            StringBuilder sb = new StringBuilder("[");
            for (int i = 0; i < todas.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(JsonSimples.Texto(todas[i]));
            }
            return sb.Append(']').ToString();
        }

        public static string NomesJson(List<string> nomes)
        {
            StringBuilder sb = new StringBuilder("[");
            for (int i = 0; i < nomes.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(JsonSimples.Texto(nomes[i]));
            }
            return sb.Append(']').ToString();
        }

        /// Manda o resultado; se a rede cair, tenta de novo (o comando NUNCA é executado duas vezes).
        void EnviarResultado(Resultado r)
        {
            string corpo = r.ParaJson();
            int espera = EsperaInicialMs;
            for (int tentativa = 0; ; tentativa++)
            {
                try { Post("resultado", corpo, 60000); return; }
                catch (PasseRecusadoException) { throw; }
                catch (Exception)
                {
                    if (tentativa >= 5) throw;
                    if (!Dormir(espera)) return;
                    espera = Math.Min(EsperaMaximaMs, espera * 2);
                }
            }
        }

        void AtualizarQuadros(Dictionary<string, object> o)
        {
            object v;
            if (!o.TryGetValue("quadros", out v)) return;
            Dictionary<string, object> q = v as Dictionary<string, object>;
            lock (_travaQuadros)
            {
                if (q == null || !RegrasDoNavegador.Booleano(q, "ativo"))
                {
                    _quadrosAtivos = false; _fluxoPedido = false;
                    return;
                }
                _quadrosAtivos = true;
                // Sem notícia do servidor por 60 s (a tela renova o "assistir" a cada 60 s), as miniaturas param sozinhas.
                _quadrosAte = DateTime.UtcNow.AddSeconds(60);
                int ms = (int)RegrasDoNavegador.Numero(q, "intervaloMs");
                _quadrosIntervaloMs = Math.Max(500, Math.Min(10000, ms <= 0 ? 1000 : ms));
                // com alguém assistindo, o servidor pede o fluxo (e o ritmo)
                _fluxoPedido = RegrasDoNavegador.Booleano(q, "fluxo");
                AplicarRitmoDoFluxo(q);
            }
        }

        void LacoDosQuadros()
        {
            byte[] amostraAnterior = null;
            Point cursorAnterior = Point.Empty;
            DateTime ultimoEnvio = DateTime.MinValue;
            while (!_sair.WaitOne(0))
            {
                bool ativo, fluxo; int intervalo, qps, qualidade, lado;
                lock (_travaQuadros)
                {
                    ativo = _quadrosAtivos && DateTime.UtcNow < _quadrosAte;
                    intervalo = _quadrosIntervaloMs;
                    fluxo = ativo && _fluxoPedido;
                    qps = _fluxoQps; qualidade = _fluxoQualidade; lado = _fluxoLado;
                }
                if (!ativo) { amostraAnterior = null; if (!Dormir(300)) break; continue; }
                DateTime inicio = DateTime.UtcNow;
                if (fluxo)
                {
                    try { PassoDoFluxo(ref amostraAnterior, ref cursorAnterior, ref ultimoEnvio, qualidade, lado); }
                    catch (PasseRecusadoException) { break; }
                    catch (Exception) { /* sem tela ou rede: o próximo passo tenta de novo */ }
                    int gastoDoFluxo = (int)(DateTime.UtcNow - inicio).TotalMilliseconds;
                    if (!Dormir(Math.Max(15, (1000 / Math.Max(1, qps)) - gastoDoFluxo))) break;
                    continue;
                }
                amostraAnterior = null;
                try
                {
                    string b64;
                    using (Bitmap tela = _pc.Capturar())
                    {
                        if (OpcoesDoMouse.CursorNaFoto) { try { _pc.DesenharCursor(tela); } catch (Exception) { } }
                        b64 = Imagens.Miniatura(tela, MINIATURA_MAXIMA);
                    }
                    if (b64 != null) Post("quadro", "{\"jpeg\":\"" + b64 + "\"}", 15000);
                }
                catch (PasseRecusadoException) { break; }
                catch (Exception) { /* sem tela ou rede: a próxima tenta de novo */ }
                int gasto = (int)(DateTime.UtcNow - inicio).TotalMilliseconds;
                if (!Dormir(Math.Max(100, intervalo - gasto))) break;
            }
        }

        /// Um passo do fluxo ao vivo: captura, vê se a tela (ou o mouse) mudou e, só então (ou a cada 2 s, para o visor nunca
        /// ficar sem sinal), manda o quadro por POST /worker/fluxo. A resposta traz o ritmo seguinte.
        void PassoDoFluxo(ref byte[] amostraAnterior, ref Point cursorAnterior, ref DateTime ultimoEnvio, int qualidade, int lado)
        {
            using (Bitmap tela = _pc.Capturar())
            {
                byte[] bgr; int stride;
                Imagens.Bytes(tela, out bgr, out stride);
                byte[] amostra = DetectorDeMudanca.Amostrar(bgr, stride, tela.Width, tela.Height, DetectorDeMudanca.PASSO);
                Point cursor = Point.Empty;
                try { cursor = _pc.PosicaoDoCursor(); } catch (Exception) { }
                bool mudou = DetectorDeMudanca.Mudou(amostraAnterior, amostra) || cursor != cursorAnterior;
                bool renovar = (DateTime.UtcNow - ultimoEnvio).TotalMilliseconds > 2000;
                if (!mudou && !renovar) return;
                if (OpcoesDoMouse.CursorNaFoto) { try { _pc.DesenharCursor(tela); } catch (Exception) { } }
                byte[] jpeg = Imagens.JpegDoFluxo(tela, lado, qualidade, FLUXO_MAXIMO_BYTES);
                if (jpeg == null) return;
                string resposta = PostBytes("fluxo", jpeg, "image/jpeg", 10000);
                amostraAnterior = amostra;
                cursorAnterior = cursor;
                ultimoEnvio = DateTime.UtcNow;
                Dictionary<string, object> o = JsonSimples.Objeto(string.IsNullOrEmpty(resposta) ? "{}" : resposta);
                if (o == null) return;
                lock (_travaQuadros)
                {
                    // sem visor (continuar=false) o servidor manda voltar às miniaturas: o "proximo" avisa quando houver de novo
                    object continuar;
                    if (o.TryGetValue("continuar", out continuar) && continuar is bool && !(bool)continuar) _fluxoPedido = false;
                    AplicarRitmoDoFluxo(o);
                }
            }
        }

        /// Lê qps, qualidade e lado (do "proximo" ou da resposta do fluxo) e guarda dentro dos limites do protocolo.
        void AplicarRitmoDoFluxo(Dictionary<string, object> o)
        {
            int qps = (int)RegrasDoNavegador.Numero(o, "qps");
            int qualidade = (int)RegrasDoNavegador.Numero(o, "qualidade");
            int lado = (int)RegrasDoNavegador.Numero(o, "lado");
            if (qps > 0) _fluxoQps = Math.Max(5, Math.Min(15, qps));
            if (qualidade > 0) _fluxoQualidade = Math.Max(30, Math.Min(90, qualidade));
            if (lado > 0) _fluxoLado = Math.Max(640, Math.Min(1920, lado));
        }

        string Post(string rota, string corpo, int tempoMs)
        {
            return PostBytes(rota, Encoding.UTF8.GetBytes(corpo), "application/json; charset=utf-8", tempoMs);
        }

        string PostBytes(string rota, byte[] dados, string tipoDoCorpo, int tempoMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(_servidor + "/api/agente/" + rota);
            req.Method = "POST";
            req.ContentType = tipoDoCorpo;
            req.Accept = "application/json";
            req.UserAgent = "VesperianAgent/" + VERSAO;
            req.Headers["Authorization"] = "Agente " + _passe;
            req.Timeout = tempoMs;
            req.ReadWriteTimeout = tempoMs;
            req.AllowAutoRedirect = false;
            req.KeepAlive = true;
            req.ContentLength = dados.Length;
            try
            {
                using (Stream s = req.GetRequestStream()) s.Write(dados, 0, dados.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int status = (int)resp.StatusCode;
                    if (status < 200 || status >= 300) throw new IOException("HTTP " + status);
                    return LerAte(resp.GetResponseStream(), 1024 * 1024);
                }
            }
            catch (WebException e)
            {
                HttpWebResponse resp = e.Response as HttpWebResponse;
                if (resp != null)
                {
                    int status = (int)resp.StatusCode;
                    resp.Close();
                    if (status == 401) throw new PasseRecusadoException();
                    throw new IOException("HTTP " + status);
                }
                throw;
            }
        }

        static string LerAte(Stream s, int maximo)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] b = new byte[8192];
                int n;
                while ((n = s.Read(b, 0, b.Length)) > 0)
                {
                    ms.Write(b, 0, n);
                    if (ms.Length > maximo) throw new IOException("resposta grande demais");
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        /// O que a faixa mostra (nunca o texto digitado).
        static string Descrever(Comando c)
        {
            switch (c.Tipo)
            {
                case "foto": return "olhando a tela";
                case "clicar": return "clicando";
                case "digitar": return "digitando";
                case "tecla": return "apertando " + RegrasDoNavegador.Cortar(RegrasDoNavegador.Texto(c.Args, "teclas"), 20);
                case "rolar": return "rolando";
                case "esperar": return "esperando";
                case "esperar_janela": return "esperando a janela";
                case "abrir_programa": return "abrindo " + RegrasDoNavegador.Cortar(RegrasDoNavegador.Texto(c.Args, "atalho"), 30);
                case "conferir": return "conferindo a tela";
                case "arrastar": return "arrastando";
                case "mover": return "mexendo o mouse";
                case "botao_do_mouse": return "usando o mouse";
                case "cursor": return "olhando o mouse";
                case "alvo": return "olhando um item da tela";
                case "ler_janela": return "lendo a janela";
                case "area_de_transferencia": return "usando a área de transferência";
                case "colar": return "colando";
                case "arquivos": return "olhando os arquivos entregues";
                case "esperar_estavel": return "esperando a tela parar";
                case "janelas": return "olhando as janelas abertas";
                case "ativar_janela": return "trocando de janela";
                case "abrir_site": return "abrindo um site";
                case "trocar_janela": return "trocando de janela";
                default: return "";
            }
        }

        static string Curto(string s)
        {
            if (string.IsNullOrEmpty(s)) return "-";
            return s.Length > 12 ? s.Substring(0, 12) : s;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════
    //  Parte do Windows (Win32): NÃO executada num Windows ainda
    // ═════════════════════════════════════════════════════════════════════════

    class ComputadorWindows : IComputador
    {
        static readonly object _travaFaixa = new object();
        static Rectangle _faixa = Rectangle.Empty;

        public static void DefinirFaixa(Rectangle r) { lock (_travaFaixa) _faixa = r; }

        public Rectangle AreaDaFaixa()
        {
            Rectangle f;
            lock (_travaFaixa) f = _faixa;
            // A faixa está em coordenadas de tela; a foto começa no canto do monitor principal.
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            f.Offset(-tela.Left, -tela.Top);
            return f;
        }

        public Size TamanhoDaTela()
        {
            return Screen.PrimaryScreen.Bounds.Size;
        }

        public Bitmap Capturar()
        {
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            Bitmap b = new Bitmap(tela.Width, tela.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (Graphics g = Graphics.FromImage(b))
                    g.CopyFromScreen(tela.Left, tela.Top, 0, 0, tela.Size, CopyPixelOperation.SourceCopy);
                return b;
            }
            catch
            {
                b.Dispose();
                throw;
            }
        }

        static uint FlagDoBotao(string botao, bool apertar)
        {
            if (botao == "direito") return apertar ? 0x0008u : 0x0010u;   // RIGHTDOWN / RIGHTUP
            if (botao == "meio") return apertar ? 0x0020u : 0x0040u;      // MIDDLEDOWN / MIDDLEUP
            return apertar ? 0x0002u : 0x0004u;                           // LEFTDOWN / LEFTUP
        }

        // ── mouse visível: trajetória suave, anel no clique, cursor na foto, cor do agente ─────────

        string _corDoAgente;
        string _nomeDoAgente;

        public void DefinirAgente(string cor, string nome)
        {
            _corDoAgente = cor;
            _nomeDoAgente = nome;
        }

        Color CorAtual() { return RealceDoClique.CorValida(_corDoAgente, RealceDoClique.COR_PADRAO); }

        Point NaTela(int x, int y)
        {
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            return new Point(x + tela.Left, y + tela.Top);
        }

        public void MoverSuave(int x, int y)
        {
            if (!OpcoesDoMouse.MouseVisivel) { Mover(x, y); return; }
            Point de = PosicaoDoCursor();
            Point para = new Point(x, y);
            double dx = para.X - de.X, dy = para.Y - de.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            List<Point> pontos = TrajetoriaDoMouse.Pontos(de, para);
            int pausa = TrajetoriaDoMouse.PausaMs(dist, pontos.Count);
            for (int i = 0; i < pontos.Count; i++)
            {
                Mover(pontos[i].X, pontos[i].Y);
                if (pausa > 0 && i + 1 < pontos.Count) Thread.Sleep(pausa);
            }
        }

        public void Apontar(int x, int y, string cor, string nome)
        {
            RealceNaTela.Fantasma(NaTela(x, y), RealceDoClique.CorValida(cor, RealceDoClique.COR_PADRAO), nome);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT ptScreenPos; }
        [StructLayout(LayoutKind.Sequential)]
        struct ICONINFO { public bool fIcon; public int xHotspot; public int yHotspot; public IntPtr hbmMask; public IntPtr hbmColor; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO ii);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, int passo, IntPtr fundo, int flags);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

        public void DesenharCursor(Bitmap b)
        {
            CURSORINFO ci = new CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
            if (!GetCursorInfo(ref ci) || (ci.flags & 1) == 0 || ci.hCursor == IntPtr.Zero) return; // cursor escondido: nada a desenhar
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            Point pos = new Point(ci.ptScreenPos.X - tela.Left, ci.ptScreenPos.Y - tela.Top);
            Point quente = Point.Empty;
            ICONINFO ii;
            if (GetIconInfo(ci.hCursor, out ii))
            {
                quente = new Point(ii.xHotspot, ii.yHotspot);
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
            bool desenhou = false;
            using (Graphics g = Graphics.FromImage(b))
            {
                IntPtr hdc = g.GetHdc();
                try { desenhou = DrawIconEx(hdc, pos.X - quente.X, pos.Y - quente.Y, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3); } // DI_NORMAL
                catch (Exception) { desenhou = false; }
                finally { g.ReleaseHdc(hdc); }
                if (!desenhou)
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    Point[] seta = CursorNaFoto.SetaPadrao(pos);
                    g.FillPolygon(Brushes.White, seta);
                    g.DrawPolygon(Pens.Black, seta);
                }
            }
        }

        public void Clicar(int x, int y, string botao, int vezes)
        {
            MoverSuave(x, y);
            RealceNaTela.Anel(NaTela(x, y), CorAtual(), _nomeDoAgente);
            Thread.Sleep(30);
            for (int i = 0; i < vezes; i++)
            {
                BotaoMouse(botao, true);
                Thread.Sleep(20);
                BotaoMouse(botao, false);
                if (i + 1 < vezes) Thread.Sleep(60);
            }
        }

        public void BotaoMouse(string botao, bool apertar)
        {
            Mouse(FlagDoBotao(botao, apertar), 0, 0, 0);
        }

        public Point PosicaoDoCursor()
        {
            POINT p;
            if (!GetCursorPos(out p)) throw new InvalidOperationException("GetCursorPos");
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            return new Point(p.X - tela.Left, p.Y - tela.Top);
        }

        public void Rolar(int x, int y, int passos, bool horizontal)
        {
            Mover(x, y);
            Thread.Sleep(30);
            // Vertical: positivo = descer (a roda para baixo é negativa). Horizontal: positivo = direita (HWHEEL positivo).
            if (horizontal) Mouse(0x1000u, 0, 0, passos * 120);
            else Mouse(0x0800u, 0, 0, -passos * 120);
        }

        public void TeclaApertar(ushort vk, bool estendida, bool apertar)
        {
            uint flags = (estendida ? 0x0001u : 0u) | (apertar ? 0u : 0x0002u);
            Teclado(vk, 0, flags);
        }

        public bool Digitar(string texto, Func<bool> parar)
        {
            foreach (char c in texto)
            {
                if (parar()) { SoltarTudo(); return false; }
                if (c == '\r') continue;
                if (c == '\n') { Teclado(0x0D, 0, 0); Teclado(0x0D, 0, 0x0002u); Thread.Sleep(3); continue; }
                if (c < 0x20 && c != '\t') continue;
                Teclado(0, c, 0x0004u);           // UNICODE
                Teclado(0, c, 0x0004u | 0x0002u); // UNICODE | KEYUP
                Thread.Sleep(3); // programas antigos (Delphi) perdem letras com tudo de uma vez
            }
            return true;
        }

        public void Tecla(List<ushort> mods, ushort vk, bool estendida)
        {
            try
            {
                foreach (ushort m in mods) Teclado(m, 0, 0);
                uint ext = estendida ? 0x0001u : 0u;
                Teclado(vk, 0, ext);
                Teclado(vk, 0, ext | 0x0002u);
            }
            finally
            {
                for (int i = mods.Count - 1; i >= 0; i--) Teclado(mods[i], 0, 0x0002u);
            }
        }

        public void SoltarTudo()
        {
            try
            {
                Mouse(0x0004u, 0, 0, 0);
                Mouse(0x0010u, 0, 0, 0);
                Mouse(0x0040u, 0, 0, 0);
                ushort[] teclas = new ushort[] { 0x10, 0x11, 0x12, 0x5B, 0x5C };
                foreach (ushort vk in teclas) Teclado(vk, 0, 0x0002u);
            }
            catch (Exception) { }
        }

        public InfoJanela JanelaDaFrente()
        {
            return Info(GetForegroundWindow());
        }

        public InfoJanela JanelaNoPonto(int x, int y)
        {
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            POINT p;
            p.X = tela.Left + x;
            p.Y = tela.Top + y;
            IntPtr h = WindowFromPoint(p);
            if (h == IntPtr.Zero) return null;
            IntPtr raiz = GetAncestor(h, 2); // GA_ROOT
            return Info(raiz == IntPtr.Zero ? h : raiz);
        }

        static InfoJanela Info(IntPtr h)
        {
            InfoJanela j = new InfoJanela();
            j.Handle = h;
            if (h == IntPtr.Zero) return j;
            StringBuilder sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            j.Titulo = sb.ToString();
            sb = new StringBuilder(256);
            GetClassName(h, sb, sb.Capacity);
            j.Classe = sb.ToString();
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            j.DesteProcesso = pid == (uint)Process.GetCurrentProcess().Id;
            try { j.Processo = Process.GetProcessById((int)pid).ProcessName; } catch (Exception) { j.Processo = ""; }
            return j;
        }

        public List<string> TextosDaFrente(int maximo)
        {
            List<string> textos = new List<string>();
            IntPtr frente = GetForegroundWindow();
            if (frente == IntPtr.Zero) return textos;
            uint pid;
            GetWindowThreadProcessId(frente, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return textos;
            List<IntPtr> filhas = new List<IntPtr>();
            EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                filhas.Add(h);
                return filhas.Count < 600;
            };
            EnumChildWindows(frente, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            DateTime prazo = DateTime.UtcNow.AddMilliseconds(1500);
            foreach (IntPtr h in filhas)
            {
                if (textos.Count >= maximo || DateTime.UtcNow > prazo) break;
                if (!IsWindowVisible(h)) continue;
                StringBuilder cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                string classe = cls.ToString();
                if (EhCampoDeSenha(h, classe)) continue; // senha NUNCA é lida
                string t = TextoDe(h);
                t = Travas.TextoCurto(t);
                if (t.Length == 0 || textos.Contains(t)) continue;
                textos.Add(t);
            }
            return textos;
        }

        static string TextoDe(IntPtr h)
        {
            IntPtr tamanho;
            if (SendMessageTimeout(h, 0x000E /* WM_GETTEXTLENGTH */, IntPtr.Zero, IntPtr.Zero, 0x0002 | 0x0001, 100, out tamanho) == IntPtr.Zero)
                return "";
            int n = (int)Math.Min(1024, Math.Max(0, tamanho.ToInt64()));
            if (n == 0) return "";
            StringBuilder sb = new StringBuilder(n + 1);
            IntPtr lido;
            if (SendMessageTimeoutTexto(h, 0x000D /* WM_GETTEXT */, new IntPtr(n + 1), sb, 0x0002 | 0x0001, 100, out lido) == IntPtr.Zero)
                return "";
            return sb.ToString();
        }

        static bool EhCampoDeSenha(IntPtr h, string classe)
        {
            if (!Travas.ClasseDeTexto(classe)) return false;
            int estilo = GetWindowLong(h, -16);
            IntPtr ch = IntPtr.Zero;
            if ((estilo & 0x20) == 0)
                SendMessageTimeout(h, 0x00D2 /* EM_GETPASSWORDCHAR */, IntPtr.Zero, IntPtr.Zero, 0x0002 | 0x0001, 100, out ch);
            return Travas.PareceCampoDeSenha(classe, estilo, (int)ch.ToInt64());
        }

        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);

        public bool FocoEmCampoDeSenha()
        {
            IntPtr frente = GetForegroundWindow();
            if (frente == IntPtr.Zero) return false;
            uint pid;
            uint tid = GetWindowThreadProcessId(frente, out pid);
            GUITHREADINFO gti = new GUITHREADINFO();
            gti.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
            if (!GetGUIThreadInfo(tid, ref gti) || gti.hwndFocus == IntPtr.Zero) return false;
            StringBuilder cls = new StringBuilder(256);
            GetClassName(gti.hwndFocus, cls, cls.Capacity);
            return EhCampoDeSenha(gti.hwndFocus, cls.ToString());
        }

        // ── alvo, ler_janela, área de transferência, estado da sessão ─────────────────────
        // Tudo com teto de tempo; falhou = devolve o que conseguiu (ou lança, e o Executor
        // responde falha_no_windows). Nunca o valor de um campo de senha; nunca conteúdo no log.

        /// Roda "acao" numa thread de fundo e espera até "ms". false = estourou o tempo ou lançou exceção. A thread
        /// abandonada só mexe em objetos que o chamador não usa mais (cada ação confere o "cancelado" antes de gravar).
        static bool ComTempo(Action acao, int ms)
        {
            bool lancou = false;
            Thread t = new Thread(delegate()
            {
                try { acao(); }
                catch (Exception) { lancou = true; }
            });
            t.IsBackground = true;
            t.Name = "AgenteLeitura";
            t.Start();
            bool terminou = t.Join(ms);
            return terminou && !lancou;
        }

        static Rectangle ParaTelaPrincipal(int esquerda, int topo, int largura, int altura)
        {
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            return new Rectangle(esquerda - tela.Left, topo - tela.Top, Math.Max(0, largura), Math.Max(0, altura));
        }

        static int EstiloDeBotao(IntPtr h, string classe)
        {
            string c = (classe ?? "").ToLowerInvariant();
            return c == "button" ? (GetWindowLong(h, -16) & 0xF) : 0;
        }

        static string ProcessoDe(IntPtr h)
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                return Process.GetProcessById((int)pid).ProcessName;
            }
            catch (Exception) { return ""; }
        }

        static string ClasseDe(IntPtr h)
        {
            StringBuilder cls = new StringBuilder(256);
            GetClassName(h, cls, cls.Capacity);
            return cls.ToString();
        }

        public AlvoInfo AlvoNoPonto(int x, int y)
        {
            AlvoInfo alvo = new AlvoInfo();
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            POINT p;
            p.X = tela.Left + x;
            p.Y = tela.Top + y;
            IntPtr h = WindowFromPoint(p);
            if (h == IntPtr.Zero) return alvo;
            // O controle filho mais fundo sob o ponto (WindowFromPoint já devolve o filho; refina para filhos "transparentes").
            try
            {
                POINT cliente = p;
                if (ScreenToClient(h, ref cliente))
                {
                    IntPtr fundo = ChildWindowFromPointEx(h, cliente, 0x0001 | 0x0002 | 0x0004); // CWP_SKIPINVISIBLE|DISABLED|TRANSPARENT
                    if (fundo != IntPtr.Zero && fundo != h) h = fundo;
                }
            }
            catch (Exception) { }
            string classe = ClasseDe(h);
            IntPtr raiz = GetAncestor(h, 2);
            if (raiz == IntPtr.Zero) raiz = h;
            alvo.Classe = classe;
            alvo.Processo = ProcessoDe(raiz);
            StringBuilder sb = new StringBuilder(512);
            GetWindowText(raiz, sb, sb.Capacity);
            alvo.Janela = sb.ToString();
            alvo.Senha = EhCampoDeSenha(h, classe);

            string nome = null;
            string papel = null;
            bool protegidoPelaAcessibilidade = false;
            if (!alvo.Senha)
            {
                string nomeA = null, papelA = null;
                bool protegido = false;
                ComTempo(delegate
                {
                    Accessibility.IAccessible acc;
                    object filho;
                    if (AccessibleObjectFromPoint(p, out acc, out filho) != 0 || acc == null) return;
                    if (filho == null) filho = 0;
                    try { nomeA = acc.get_accName(filho); } catch (Exception) { }
                    try { papelA = Papeis.DeRoleMsaa(Convert.ToInt32(acc.get_accRole(filho))); } catch (Exception) { }
                    try { if ((Convert.ToInt32(acc.get_accState(filho)) & EstadoProtegido) != 0) protegido = true; } catch (Exception) { }
                }, 800);
                protegidoPelaAcessibilidade = protegido;
                nome = nomeA;
                papel = papelA;
            }
            if (protegidoPelaAcessibilidade) alvo.Senha = true;
            if (alvo.Senha) return alvo; // nada além de "senha": true
            if (string.IsNullOrEmpty(nome) && !Travas.ClasseComValor(classe)) nome = TextoDe(h); // nunca o valor de um campo
            if (string.IsNullOrEmpty(papel)) papel = Papeis.DeClasseWin32(classe, EstiloDeBotao(h, classe));
            alvo.Nome = nome ?? "";
            alvo.Papel = papel ?? "";
            return alvo;
        }

        const int EstadoProtegido = 0x20000000;   // STATE_SYSTEM_PROTECTED
        const int EstadoIndisponivel = 0x00000001; // STATE_SYSTEM_UNAVAILABLE (desabilitado)
        const int EstadoInvisivel = 0x00008000;   // STATE_SYSTEM_INVISIBLE
        const int EstadoForaDaTela = 0x00010000;  // STATE_SYSTEM_OFFSCREEN

        public ItensDaJanela LerJanela(int maximo)
        {
            ItensDaJanela saida = new ItensDaJanela();
            object trava = new object();
            bool[] cancelado = new bool[1];
            DateTime prazo = DateTime.UtcNow.AddMilliseconds(500);
            IntPtr frente = GetForegroundWindow();
            if (frente == IntPtr.Zero) return saida;
            uint pid;
            GetWindowThreadProcessId(frente, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return saida;

            // 1) controles Win32 filhos (rápido, no próprio processo de leitura)
            List<IntPtr> filhas = new List<IntPtr>();
            EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                filhas.Add(h);
                return filhas.Count < 800;
            };
            EnumChildWindows(frente, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            foreach (IntPtr h in filhas)
            {
                if (saida.Itens.Count >= maximo) { saida.Truncado = true; break; }
                if (DateTime.UtcNow > prazo) { saida.Truncado = true; break; }
                if (!IsWindowVisible(h)) continue;
                RECT r;
                if (!GetWindowRect(h, out r)) continue;
                Rectangle ret = ParaTelaPrincipal(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                if (ret.Width <= 0 || ret.Height <= 0) continue;
                string classe = ClasseDe(h);
                ItemDaJanela it = new ItemDaJanela();
                it.Retangulo = ret;
                if (EhCampoDeSenha(h, classe)) { it.Senha = true; it.Papel = "senha"; saida.Itens.Add(it); continue; }
                it.Texto = TextoDe(h);
                it.Papel = Papeis.DeClasseWin32(classe, EstiloDeBotao(h, classe));
                it.Desabilitado = !IsWindowEnabled(h);
                if (string.IsNullOrEmpty(it.Texto)) continue;
                saida.Itens.Add(it);
            }

            // 2) acessibilidade (botões, itens de menu, itens de lista, abas...), no que sobrou do prazo
            int falta = (int)(prazo - DateTime.UtcNow).TotalMilliseconds;
            if (falta > 30 && saida.Itens.Count < maximo)
            {
                List<ItemDaJanela> achados = new List<ItemDaJanela>();
                bool truncadoAcc = false;
                ComTempo(delegate
                {
                    Accessibility.IAccessible raiz = null;
                    Guid iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
                    if (AccessibleObjectFromWindow(frente, 0xFFFFFFFC /* OBJID_CLIENT */, ref iid, out raiz) != 0 || raiz == null) return;
                    int visitados = 0;
                    Percorrer(raiz, 0, achados, trava, cancelado, prazo, maximo * 3, ref visitados, ref truncadoAcc);
                }, falta);
                lock (trava)
                {
                    cancelado[0] = true; // a thread de leitura, se ainda viva, para de gravar
                    foreach (ItemDaJanela a in achados)
                    {
                        if (saida.Itens.Count >= maximo) { saida.Truncado = true; break; }
                        bool repetido = false;
                        foreach (ItemDaJanela e in saida.Itens)
                            if (e.Texto == a.Texto && e.Retangulo == a.Retangulo) { repetido = true; break; }
                        if (!repetido) saida.Itens.Add(a);
                    }
                    if (truncadoAcc) saida.Truncado = true;
                }
            }
            return saida;
        }

        /// Percorre a árvore MSAA (profundidade e quantidade limitadas) guardando nome, papel e retângulo. Nunca lê o
        /// valor (accValue); campo protegido (senha) é pulado com tudo dentro.
        static void Percorrer(Accessibility.IAccessible no, int fundo, List<ItemDaJanela> achados, object trava, bool[] cancelado,
            DateTime prazo, int teto, ref int visitados, ref bool truncado)
        {
            if (fundo > 7) return;
            int n;
            try { n = no.accChildCount; } catch (Exception) { return; }
            if (n <= 0) return;
            if (n > 200) { n = 200; truncado = true; }
            object[] filhos = new object[n];
            int obtidos;
            if (AccessibleChildren(no, 0, n, filhos, out obtidos) != 0) return;
            for (int i = 0; i < obtidos; i++)
            {
                if (cancelado[0] || DateTime.UtcNow > prazo || visitados >= teto) { truncado = true; return; }
                visitados++;
                object f = filhos[i];
                Accessibility.IAccessible acc = f as Accessibility.IAccessible;
                object id = acc != null ? (object)0 : f; // filho simples: o próprio inteiro é o id
                Accessibility.IAccessible dono = acc ?? no;
                try
                {
                    int estado = Convert.ToInt32(dono.get_accState(id));
                    if ((estado & EstadoProtegido) != 0) continue;
                    if ((estado & (EstadoInvisivel | EstadoForaDaTela)) != 0) continue;
                    int papelMsaa = Convert.ToInt32(dono.get_accRole(id));
                    string nome = null;
                    try { nome = dono.get_accName(id); } catch (Exception) { }
                    nome = Travas.TextoCurto(nome);
                    if (nome.Length > 0 && PapelComTexto(papelMsaa))
                    {
                        int e, t, l, a;
                        dono.accLocation(out e, out t, out l, out a, id);
                        Rectangle ret = ParaTelaPrincipal(e, t, l, a);
                        if (ret.Width > 0 && ret.Height > 0)
                        {
                            ItemDaJanela it = new ItemDaJanela();
                            it.Texto = nome;
                            it.Papel = Papeis.DeRoleMsaa(papelMsaa);
                            it.Retangulo = ret;
                            it.Desabilitado = (estado & EstadoIndisponivel) != 0;
                            lock (trava) { if (!cancelado[0]) achados.Add(it); }
                        }
                    }
                }
                catch (Exception) { }
                if (acc != null) Percorrer(acc, fundo + 1, achados, trava, cancelado, prazo, teto, ref visitados, ref truncado);
            }
        }

        /// Papéis MSAA que valem como "texto na tela" (botões, menus, listas, abas, links, textos fixos, células).
        static bool PapelComTexto(int role)
        {
            switch (role)
            {
                case 0x0C: case 0x22: case 0x24: case 0x25: case 0x1E: case 0x29: case 0x2B: case 0x2C: case 0x2D:
                case 0x19: case 0x1D: case 0x1C: case 0x2A: case 0x2E: case 0x2F: case 0x38: case 0x39: case 0x3E:
                    return true;
            }
            return false;
        }

        // ── área de transferência (só texto, numa thread STA) ──

        public string AreaLer()
        {
            string resultado = null;
            bool falhou = true;
            Thread t = new Thread(delegate()
            {
                for (int i = 0; i < 5; i++)
                {
                    try
                    {
                        if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                            resultado = Clipboard.GetText(TextDataFormat.UnicodeText);
                        else
                        {
                            IDataObject d = Clipboard.GetDataObject();
                            resultado = (d != null && d.GetFormats().Length == 0) ? "" : null; // vazia x outro formato (imagem...)
                        }
                        falhou = false;
                        return;
                    }
                    catch (Exception) { Thread.Sleep(60); } // ocupada por outro programa
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            if (!t.Join(3000) || falhou) throw new InvalidOperationException("area_de_transferencia");
            return resultado;
        }

        public bool AreaEscrever(string texto)
        {
            bool ok = false;
            Thread t = new Thread(delegate()
            {
                for (int i = 0; i < 5; i++)
                {
                    try
                    {
                        if (string.IsNullOrEmpty(texto)) Clipboard.Clear();
                        else Clipboard.SetDataObject(texto, true, 5, 60); // copy=true: continua depois que a thread acaba
                        ok = true;
                        return;
                    }
                    catch (Exception) { Thread.Sleep(60); }
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            return t.Join(3000) && ok;
        }

        // ── estado da sessão ──

        public string EstadoDaSessao()
        {
            int estadoWts = -1;
            try
            {
                IntPtr buffer;
                uint bytes;
                if (WTSQuerySessionInformation(IntPtr.Zero, 0xFFFFFFFF /* WTS_CURRENT_SESSION */, 8 /* WTSConnectState */, out buffer, out bytes))
                {
                    try { if (buffer != IntPtr.Zero && bytes >= 4) estadoWts = Marshal.ReadInt32(buffer); }
                    finally { WTSFreeMemory(buffer); }
                }
            }
            catch (Exception) { }
            string mesa = null;
            int erro = 0;
            try
            {
                IntPtr area = OpenInputDesktop(0, false, 0x0001 /* DESKTOP_READOBJECTS */);
                if (area == IntPtr.Zero) erro = Marshal.GetLastWin32Error();
                else
                {
                    try
                    {
                        byte[] nome = new byte[512];
                        uint precisa;
                        if (GetUserObjectInformation(area, 2 /* UOI_NAME */, nome, (uint)nome.Length, out precisa))
                            mesa = Encoding.Unicode.GetString(nome, 0, (int)Math.Min(nome.Length, precisa)).TrimEnd('\0');
                    }
                    finally { CloseDesktop(area); }
                }
            }
            catch (Exception) { }
            return Sessao.Classificar(estadoWts, mesa, erro);
        }

        // ── janelas ───────────────────────────────────────

        public List<JanelaListada> Janelas(int maximo)
        {
            List<JanelaListada> lista = new List<JanelaListada>();
            IntPtr frente = GetForegroundWindow();
            uint meuPid = (uint)Process.GetCurrentProcess().Id;
            EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                try
                {
                    if (!IsWindowVisible(h)) return true;
                    if (GetWindowTextLength(h) <= 0) return true;
                    int ex = GetWindowLong(h, -20); // GWL_EXSTYLE
                    // Janela de ferramenta (sem botão na barra de tarefas) não entra, salvo se pedir barra de tarefas.
                    if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;
                    if (JanelaEscondidaPeloWindows(h)) return true;
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == meuPid) return true; // a faixa do Vesperian
                    InfoJanela info = Info(h);
                    if (info.Classe == "Progman") return true;
                    JanelaListada j = new JanelaListada();
                    j.Info = info;
                    j.Minimizada = IsIconic(h);
                    j.DaFrente = h == frente;
                    lista.Add(j);
                }
                catch (Exception) { }
                return lista.Count < 300;
            };
            EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            // a da frente primeiro; as demais na ordem do Windows (de cima para baixo)
            int pos = lista.FindIndex(delegate(JanelaListada j) { return j.DaFrente; });
            if (pos > 0) { JanelaListada f = lista[pos]; lista.RemoveAt(pos); lista.Insert(0, f); }
            if (lista.Count > maximo) lista.RemoveRange(maximo, lista.Count - maximo);
            return lista;
        }

        /// Janela de aplicativo da Loja que o Windows "esconde" (cloaked) continua visível para o IsWindowVisible.
        static bool JanelaEscondidaPeloWindows(IntPtr h)
        {
            try
            {
                int valor;
                if (DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out valor, 4) == 0) return valor != 0;
            }
            catch (Exception) { } // dwmapi.dll ou o atributo ausente (Windows antigo): não esconde nada
            return false;
        }

        public bool AtivarJanela(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero || !IsWindow(h)) return false;
                if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
                if (EstaNaFrente(h)) return true;
                // O Windows não deixa um processo em segundo plano roubar o foco. Primeiro a técnica do AttachThreadInput
                // (a nossa thread passa a "fazer parte" da thread da janela que está na frente).
                TentarTrazer(h);
                if (EsperarFrente(h)) return true;
                // Reserva: um ALT neutro (apertar e soltar, nada mais) libera o SetForegroundWindow.
                try { Teclado(0x12, 0, 0); Teclado(0x12, 0, 0x0002u); }
                catch (Exception) { }
                TentarTrazer(h);
                return EsperarFrente(h);
            }
            catch (Exception) { return false; }
        }

        static void TentarTrazer(IntPtr h)
        {
            IntPtr frente = GetForegroundWindow();
            uint pidDaFrente;
            uint threadDaFrente = frente == IntPtr.Zero ? 0u : GetWindowThreadProcessId(frente, out pidDaFrente);
            uint minha = GetCurrentThreadId();
            bool anexou = false;
            try
            {
                if (threadDaFrente != 0 && threadDaFrente != minha) anexou = AttachThreadInput(minha, threadDaFrente, true);
                BringWindowToTop(h);
                SetForegroundWindow(h);
            }
            finally
            {
                if (anexou) { try { AttachThreadInput(minha, threadDaFrente, false); } catch (Exception) { } }
            }
        }

        static bool EsperarFrente(IntPtr h)
        {
            for (int i = 0; i < 6; i++)
            {
                if (EstaNaFrente(h)) return true;
                Thread.Sleep(40);
            }
            return EstaNaFrente(h);
        }

        /// A janela (ou uma janela dela, como o diálogo) é a da frente?
        static bool EstaNaFrente(IntPtr h)
        {
            IntPtr f = GetForegroundWindow();
            if (f == IntPtr.Zero) return false;
            if (f == h) return true;
            IntPtr raiz = GetAncestor(f, 2); // GA_ROOT
            return raiz == h;
        }

        public bool AtalhoExiste(string caminho)
        {
            return File.Exists(caminho);
        }

        public bool AbrirSite(string url)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception) { return false; }
        }

        public List<AtalhoInstalado> AtalhosInstalados(int maximo)
        {
            List<AtalhoInstalado> lista = new List<AtalhoInstalado>();
            string[] pastas = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs")
            };
            foreach (string pasta in pastas)
            {
                if (string.IsNullOrEmpty(pasta)) continue;
                Varrer(pasta, 0, lista, maximo);
            }
            return lista;
        }

        static void Varrer(string pasta, int fundo, List<AtalhoInstalado> lista, int maximo)
        {
            if (fundo > 4 || lista.Count >= maximo) return;
            try
            {
                foreach (string f in Directory.GetFiles(pasta, "*.lnk"))
                {
                    if (lista.Count >= maximo) return;
                    AtalhoInstalado a = new AtalhoInstalado();
                    a.Nome = Path.GetFileNameWithoutExtension(f);
                    a.Caminho = f;
                    lista.Add(a);
                }
                foreach (string d in Directory.GetDirectories(pasta))
                {
                    // atalho simbólico/junção para fora do Menu Iniciar não é seguido
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    Varrer(d, fundo + 1, lista, maximo);
                }
            }
            catch (Exception) { }
        }

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        static extern uint MsiGetShortcutTarget(string atalho, StringBuilder produto, StringBuilder funcionalidade, StringBuilder componente);
        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        static extern int MsiGetComponentPath(string produto, string componente, StringBuilder caminho, ref int tamanho);

        public string AlvoDoAtalho(string caminho)
        {
            string s = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t != null)
                {
                    object shell = Activator.CreateInstance(t);
                    object atalho = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { caminho });
                    s = atalho.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, atalho, null) as string;
                }
            }
            catch (Exception) { s = null; }
            if (!string.IsNullOrEmpty(s)) return s;
            // Atalho "advertised" do Windows Installer (Office, programas MSI): o alvo vem do componente instalado.
            try
            {
                StringBuilder produto = new StringBuilder(40), funcao = new StringBuilder(40), componente = new StringBuilder(40);
                if (MsiGetShortcutTarget(caminho, produto, funcao, componente) != 0) return null;
                int n = 1024;
                StringBuilder alvo = new StringBuilder(n);
                int estado = MsiGetComponentPath(produto.ToString(), componente.ToString(), alvo, ref n);
                if (estado < 0 || alvo.Length == 0) return null;
                return alvo.ToString();
            }
            catch (Exception) { return null; }
        }

        public bool MostrarAreaDeTrabalho()
        {
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                if (t == null) return false;
                object shell = Activator.CreateInstance(t);
                t.InvokeMember("MinimizeAll", BindingFlags.InvokeMethod, null, shell, null);
                return true;
            }
            catch (Exception) { return false; }
        }

        public bool AbrirAtalho(string caminho)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(caminho);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception) { return false; }
        }

        public void Mover(int x, int y)
        {
            Size t = TamanhoDaTela();
            Mouse(0x8000u | 0x0001u, Escala.Absoluto(x, t.Width), Escala.Absoluto(y, t.Height), 0); // ABSOLUTE | MOVE
        }

        static void Mouse(uint flags, int x, int y, int dados)
        {
            INPUT[] e = new INPUT[1];
            e[0].type = 0;
            e[0].U.mi.dx = x;
            e[0].U.mi.dy = y;
            e[0].U.mi.mouseData = (uint)dados;
            e[0].U.mi.dwFlags = flags;
            SendInput(1, e, Marshal.SizeOf(typeof(INPUT)));
        }

        static void Teclado(ushort vk, ushort scan, uint flags)
        {
            INPUT[] e = new INPUT[1];
            e[0].type = 1;
            e[0].U.ki.wVk = vk;
            e[0].U.ki.wScan = scan;
            e[0].U.ki.dwFlags = flags;
            SendInput(1, e, Marshal.SizeOf(typeof(INPUT)));
        }

        delegate bool EnumWindowsProc(IntPtr h, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREADINFO
        {
            public int cbSize; public int flags; public IntPtr hwndActive; public IntPtr hwndFocus; public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner; public IntPtr hwndMoveSize; public IntPtr hwndCaret; public RECT rcCaret;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public InputUnion U; }

        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] entradas, int tamanho);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int comando);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAnexar, uint idAlvo, bool anexar);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int atributo, out int valor, int tamanho);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder texto, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder texto, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int indice);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr pai, EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO info);
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr pai, POINT p, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr OpenInputDesktop(uint flags, bool herdar, uint acesso);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr area);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "GetUserObjectInformationW")]
        static extern bool GetUserObjectInformation(IntPtr objeto, int indice, byte[] info, uint tamanho, out uint precisa);
        [DllImport("wtsapi32.dll", SetLastError = true)]
        static extern bool WTSQuerySessionInformation(IntPtr servidor, uint sessao, int classe, out IntPtr buffer, out uint bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memoria);
        [DllImport("oleacc.dll")]
        static extern int AccessibleObjectFromPoint(POINT p, [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible acc,
            [MarshalAs(UnmanagedType.Struct)] out object filho);
        [DllImport("oleacc.dll")]
        static extern int AccessibleObjectFromWindow(IntPtr h, uint idObjeto, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible acc);
        [DllImport("oleacc.dll")]
        static extern int AccessibleChildren(Accessibility.IAccessible pai, int inicio, int quantos,
            [Out] object[] filhos, out int obtidos);
        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr resultado);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
        static extern IntPtr SendMessageTimeoutTexto(IntPtr h, uint msg, IntPtr w, StringBuilder l, uint flags, uint ms, out IntPtr resultado);
    }

    /// As opções do mouse visível (ligadas por padrão; "0", "nao" ou "false" na variável de ambiente desliga).
    static class OpcoesDoMouse
    {
        public static bool MouseVisivel = Ligado("VESPERIAN_MOUSE_VISIVEL");
        public static bool CursorNaFoto = Ligado("VESPERIAN_CURSOR_NA_FOTO");

        static bool Ligado(string nome)
        {
            string v = Environment.GetEnvironmentVariable(nome);
            if (v == null) return true;
            v = v.Trim().ToLowerInvariant();
            return v != "0" && v != "nao" && v != "não" && v != "false";
        }
    }

    /// A janela em camada transparente do realce do clique e do ponteiro fantasma: LAYERED|TRANSPARENT|TOPMOST|
    /// NOACTIVATE, ou seja, nunca recebe clique nem rouba o foco; mostra a automação, não a esconde. Alfa por pixel
    /// (UpdateLayeredWindow), borda lisa. Vive na thread do RealceNaTela.
    class JanelaDoRealce : Form
    {
        const int WS_POPUP = unchecked((int)0x80000000);
        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        int _quadro;
        Point _centro;
        Color _cor = RealceDoClique.COR_PADRAO;
        string _nome = "";
        bool _fantasma;
        DateTime _ate;
        DateTime _inicio;

        public JanelaDoRealce()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(RealceDoClique.LARGURA, RealceDoClique.ALTURA);
            _timer.Tick += delegate { Passo(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= RealceDoClique.ESTILO_EX;
                cp.Style = WS_POPUP;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        /// Anel que cresce e some no ponto (coordenadas de tela).
        public void Anel(Point pontoDaTela, Color cor, string nome)
        {
            _fantasma = false; _quadro = 0; _cor = cor; _nome = nome ?? "";
            Posicionar(pontoDaTela);
            _timer.Interval = RealceDoClique.INTERVALO_MS;
            _timer.Start();
            Desenhar();
        }

        /// Ponteiro fantasma: seta + robozinho + nome; fica enquanto for renovado (some 2,5 s depois do último apontar).
        public void Fantasma(Point pontoDaTela, Color cor, string nome)
        {
            if (!_fantasma) _inicio = DateTime.UtcNow;
            _fantasma = true; _cor = cor; _nome = nome ?? "";
            _ate = DateTime.UtcNow.AddMilliseconds(2500);
            Posicionar(pontoDaTela);
            _timer.Interval = 50;
            _timer.Start();
            Desenhar();
        }

        void Posicionar(Point p)
        {
            _centro = new Point(RealceDoClique.LARGURA / 2, RealceDoClique.ALTURA / 2);
            if (_fantasma) _centro = new Point(10, 8); // a ponta da seta fica no ponto
            Location = new Point(p.X - _centro.X, p.Y - _centro.Y);
            if (!Visible) Show();
        }

        void Passo()
        {
            if (_fantasma)
            {
                if (DateTime.UtcNow > _ate) { _timer.Stop(); Hide(); return; }
            }
            else
            {
                _quadro++;
                if (_quadro > RealceDoClique.QUADROS) { _timer.Stop(); Hide(); return; }
            }
            Desenhar();
        }

        void Desenhar()
        {
            try
            {
                using (Bitmap b = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.Clear(Color.Transparent);
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        if (_fantasma) DesenharFantasma(g); else DesenharAnel(g);
                    }
                    Aplicar(b);
                }
            }
            catch (Exception) { /* só desenho: nunca derruba a tarefa */ }
        }

        void DesenharAnel(Graphics g)
        {
            int r = RealceDoClique.Raio(_quadro);
            int a = RealceDoClique.Alfa(_quadro);
            using (Pen p = new Pen(Color.FromArgb(a, _cor), 4f))
                g.DrawEllipse(p, _centro.X - r, _centro.Y - r, r * 2, r * 2);
            using (Brush br = new SolidBrush(Color.FromArgb(a / 3, _cor)))
                g.FillEllipse(br, _centro.X - r, _centro.Y - r, r * 2, r * 2);
            RotuloDoNome(g, new Point(_centro.X + r + 4, _centro.Y + r - 6), a);
        }

        void DesenharFantasma(Graphics g)
        {
            Point[] seta = CursorNaFoto.SetaPadrao(new Point(_centro.X, _centro.Y));
            using (Brush br = new SolidBrush(Color.FromArgb(230, _cor)))
                g.FillPolygon(br, seta);
            using (Pen p = new Pen(Color.FromArgb(235, Color.White), 1.6f))
                g.DrawPolygon(p, seta);
            double t = (DateTime.UtcNow - _inicio).TotalSeconds;
            int indice = IndiceDaCor(_cor);
            InsetoDoAgente.Desenhar(g, _centro.X + 14, _centro.Y + 14, 34, indice, "piloto", "parado", t);
            RotuloDoNome(g, new Point(_centro.X + 50, _centro.Y + 28), 235);
        }

        void RotuloDoNome(Graphics g, Point onde, int alfa)
        {
            string nome = RealceDoClique.NomeCurto(_nome);
            if (nome.Length == 0) return;
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                SizeF tam = g.MeasureString(nome, f);
                RectangleF caixa = new RectangleF(onde.X, onde.Y, tam.Width + 8, tam.Height + 2);
                using (Brush fundo = new SolidBrush(Color.FromArgb(Math.Min(alfa, 220), _cor)))
                    g.FillRectangle(fundo, caixa);
                using (Brush texto = new SolidBrush(Color.FromArgb(alfa, Color.White)))
                    g.DrawString(nome, f, texto, onde.X + 4, onde.Y + 1);
            }
        }

        static int IndiceDaCor(Color c)
        {
            for (int i = 0; i < InsetoDoAgente.Paleta.Length; i++)
            {
                Color p = InsetoDoAgente.Cor(InsetoDoAgente.Paleta[i]);
                if (p.R == c.R && p.G == c.G && p.B == c.B) return i;
            }
            return 0;
        }

        // ── alfa por pixel ─────────────────────────────────────────────────

        [StructLayout(LayoutKind.Sequential)]
        struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Point pptDst, ref Size psize, IntPtr hdcSrc,
            ref Point pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

        void Aplicar(Bitmap b)
        {
            if (!IsHandleCreated) return;
            IntPtr tela = GetDC(IntPtr.Zero);
            IntPtr mem = CreateCompatibleDC(tela);
            IntPtr hb = IntPtr.Zero;
            IntPtr antigo = IntPtr.Zero;
            try
            {
                hb = b.GetHbitmap(Color.FromArgb(0));
                antigo = SelectObject(mem, hb);
                Size tam = new Size(b.Width, b.Height);
                Point origem = Point.Empty;
                Point pos = Location;
                BLENDFUNCTION bf = new BLENDFUNCTION();
                bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1; // AC_SRC_OVER, AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, tela, ref pos, ref tam, mem, ref origem, 0, ref bf, 2); // ULW_ALPHA
            }
            finally
            {
                if (antigo != IntPtr.Zero) SelectObject(mem, antigo);
                if (hb != IntPtr.Zero) DeleteObject(hb);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, tela);
            }
        }
    }

    /// Dono da thread (com a fila de mensagens) onde vivem as janelas do realce e dos ponteiros fantasmas. Tudo que chega
    /// aqui é só desenho; qualquer falha é engolida (a tarefa nunca depende do realce).
    static class RealceNaTela
    {
        static readonly object _trava = new object();
        static Control _controle;
        static readonly Dictionary<string, JanelaDoRealce> _fantasmas = new Dictionary<string, JanelaDoRealce>();

        static bool Garantir()
        {
            lock (_trava)
            {
                if (_controle != null) return true;
                ManualResetEvent pronto = new ManualResetEvent(false);
                Thread t = new Thread(delegate ()
                {
                    try
                    {
                        Control c = new Control();
                        IntPtr h = c.Handle;
                        _controle = c;
                        pronto.Set();
                        Application.Run();
                    }
                    catch (Exception) { pronto.Set(); }
                });
                t.IsBackground = true;
                t.Name = "RealceDoMouse";
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                pronto.WaitOne(3000);
                return _controle != null;
            }
        }

        /// O anel do clique no ponto de tela (a janela some sozinha em ~300 ms).
        public static void Anel(Point pontoDaTela, Color cor, string nome)
        {
            if (!OpcoesDoMouse.MouseVisivel || !Garantir()) return;
            try
            {
                _controle.BeginInvoke(new Action(delegate
                {
                    JanelaDoRealce j = new JanelaDoRealce();
                    j.Anel(pontoDaTela, cor, nome);
                    System.Windows.Forms.Timer fim = new System.Windows.Forms.Timer();
                    fim.Interval = RealceDoClique.QUADROS * RealceDoClique.INTERVALO_MS + 400;
                    fim.Tick += delegate { fim.Stop(); fim.Dispose(); j.Close(); j.Dispose(); };
                    fim.Start();
                }));
            }
            catch (Exception) { }
        }

        /// O ponteiro fantasma de um agente (uma janela por agente, até 10).
        public static void Fantasma(Point pontoDaTela, Color cor, string nome)
        {
            if (!OpcoesDoMouse.MouseVisivel || !Garantir()) return;
            string chave = RealceDoClique.NomeCurto(nome);
            try
            {
                _controle.BeginInvoke(new Action(delegate
                {
                    JanelaDoRealce j;
                    if (!_fantasmas.TryGetValue(chave, out j))
                    {
                        if (_fantasmas.Count >= 10) return;
                        j = new JanelaDoRealce();
                        _fantasmas[chave] = j;
                    }
                    j.Fantasma(pontoDaTela, cor, nome);
                }));
            }
            catch (Exception) { }
        }
    }

    /// Como a faixa aparece no PC: "sem" (padrão no PC do Vesperian: só o ícone da bandeja, que muda de cor),
    /// "discreta" (caixinha no canto de cima) ou "completa" (faixa no topo, como barra de aplicativo).
    static class ModoDaFaixa
    {
        public const string SEM = "sem";
        public const string DISCRETA = "discreta";
        public const string COMPLETA = "completa";
        const string ARQUIVO = "faixa-modo";

        public static string Normalizar(string modo)
        {
            string m = (modo ?? "").Trim().ToLowerInvariant();
            return m == DISCRETA || m == COMPLETA ? m : SEM;
        }

        public static string Atual
        {
            get
            {
                try
                {
                    string f = Path.Combine(Local.Pasta, ARQUIVO);
                    return File.Exists(f) ? Normalizar(File.ReadAllText(f)) : SEM;
                }
                catch (Exception) { return SEM; }
            }
        }

        public static void Guardar(string modo)
        {
            try { File.WriteAllText(Path.Combine(Local.Pasta, ARQUIVO), Normalizar(modo)); } catch (Exception) { }
        }
    }

    /// Faixa no monitor principal. Modo "completa": barra de aplicativo no topo (as janelas maximizadas ficam abaixo
    /// dela). Modo "discreta": caixinha no canto de cima à direita. Modo "sem": não aparece (o ícone da bandeja avisa).
    /// Sem roubar o foco. "Parar" / "Continuar" e Ctrl+Alt+Pause em qualquer modo.
    class Faixa : Form
    {
        /// Cor e texto do estado atual, para o ícone da bandeja (chamado na thread da tela).
        public Action<Color, string> AoMudar;
        string _modo = ModoDaFaixa.SEM;
        readonly Label _texto;
        readonly Button _botao;
        readonly Func<bool> _pausado;
        readonly Action _alternar;
        bool _fechar;
        bool _barra;
        int _mensagemDaBarra;
        int _altura;

        public Faixa(Func<bool> pausado, Action alternar)
        {
            _pausado = pausado;
            _alternar = alternar;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Text = "Vesperian trabalhando neste computador";
            float dpi = 96f;
            try { using (Graphics g = CreateGraphics()) dpi = g.DpiY; } catch (Exception) { }
            _altura = (int)Math.Round(26 * dpi / 96f);
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            Bounds = new Rectangle(tela.Left, tela.Top, tela.Width, _altura);
            _texto = new Label();
            _texto.ForeColor = Color.White;
            _texto.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            _texto.AutoSize = false;
            _texto.AutoEllipsis = true;
            _texto.TextAlign = ContentAlignment.MiddleLeft;
            _botao = new Button();
            _botao.FlatStyle = FlatStyle.Flat;
            _botao.FlatAppearance.BorderColor = Color.White;
            _botao.ForeColor = Color.White;
            _botao.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            _botao.TabStop = false;
            _botao.Click += delegate { _alternar(); };
            Controls.Add(_texto);
            Controls.Add(_botao);
            Mostrar("conectando", null);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x00000008 /* WS_EX_TOPMOST */;
                return cp;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Ctrl+Alt+Pause (e Ctrl+Alt+Break, que o Windows manda quando o Ctrl está junto) = Parar / Continuar.
            try { RegisterHotKey(Handle, 1, 0x0001 | 0x0002 | 0x4000 /* ALT|CTRL|NOREPEAT */, 0x13 /* VK_PAUSE */); } catch (Exception) { }
            try { RegisterHotKey(Handle, 2, 0x0001 | 0x0002 | 0x4000, 0x03 /* VK_CANCEL */); } catch (Exception) { }
            // O PC é do Vesperian: faixa nenhuma, nunca. O ícone da bandeja muda de cor e
            // Ctrl+Alt+Pause continua parando.
            AplicarModo(ModoDaFaixa.SEM);
        }

        public string Modo { get { return _modo; } }

        /// Troca o modo na hora (menu da bandeja). Sem faixa = janela fora da tela e área da faixa vazia (o Vesperian
        /// clica e enxerga a tela toda).
        public void AplicarModo(string modo)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(AplicarModo), modo); } catch (Exception) { }
                return;
            }
            _modo = ModoDaFaixa.Normalizar(modo);
            TirarBarra();
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            if (_modo == ModoDaFaixa.COMPLETA)
            {
                Bounds = new Rectangle(tela.Left, tela.Top, tela.Width, _altura);
                RegistrarBarra();
            }
            else if (_modo == ModoDaFaixa.DISCRETA)
            {
                int l = Math.Min(tela.Width, _altura * 15);
                Bounds = new Rectangle(tela.Right - l, tela.Top, l, _altura);
            }
            else
            {
                Bounds = new Rectangle(-32000, -32000, 1, 1);
            }
            Opacity = _modo == ModoDaFaixa.SEM ? 0 : 1; // invisível mesmo se o Windows trouxer a janela para a tela
            Arrumar();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Arrumar();
        }

        void Arrumar()
        {
            if (_botao == null) return;
            if (_modo == ModoDaFaixa.SEM) { ComputadorWindows.DefinirFaixa(Rectangle.Empty); return; }
            int l = (int)Math.Round(Height * 3.6);
            _botao.Bounds = new Rectangle(Width - l - 6, 2, l, Math.Max(10, Height - 4));
            _texto.Bounds = new Rectangle(10, 0, Math.Max(50, Width - l - 24), Height);
            ComputadorWindows.DefinirFaixa(Bounds);
        }

        /// Texto e cor da faixa (nunca o texto digitado).
        public void Mostrar(string situacao, string detalhe)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string, string>(Mostrar), situacao, detalhe); } catch (Exception) { }
                return;
            }
            string texto;
            Color cor;
            bool botao = true;
            if (_pausado())
            {
                texto = "Vesperian parado nesta tela (você apertou Parar). Nenhum comando é aceito até Continuar.";
                cor = Color.FromArgb(180, 83, 9);
            }
            else
            {
                switch (situacao)
                {
                    case "trabalhando":
                        texto = "Vesperian trabalhando neste computador" + (string.IsNullOrEmpty(detalhe) ? "" : " — " + detalhe);
                        cor = Color.FromArgb(185, 28, 28);
                        break;
                    case "parado_pelo_servidor":
                        texto = "Vesperian trabalhando neste computador — parada pelo servidor (esperando o próximo comando)";
                        cor = Color.FromArgb(185, 28, 28);
                        break;
                    case "reconectando":
                        texto = "Vesperian trabalhando neste computador — sem conexão com o servidor, tentando de novo"
                            + (string.IsNullOrEmpty(detalhe) ? "" : " em " + detalhe);
                        cor = Color.FromArgb(82, 82, 91);
                        break;
                    case "revogado":
                        texto = "agente do Vesperian parado: o passe foi revogado ou este PC foi removido no servidor. Gere um passe novo no painel do Vesperian.";
                        cor = Color.FromArgb(82, 82, 91);
                        botao = false;
                        break;
                    case "sem_tela":
                        // O Vesperian está sem tela (sessão desconectada, bloqueada ou captura preta): diz o que fazer.
                        texto = Mensagens.SemTelaCurta(detalhe);
                        cor = Color.FromArgb(180, 83, 9);
                        break;
                    case "conectando":
                        texto = "Vesperian trabalhando neste computador — conectando ao servidor…";
                        cor = Color.FromArgb(82, 82, 91);
                        break;
                    default:
                        texto = "Vesperian trabalhando neste computador" + (string.IsNullOrEmpty(detalhe) ? "" : " (" + detalhe + ")");
                        cor = Color.FromArgb(185, 28, 28);
                        break;
                }
            }
            _texto.Text = texto;
            BackColor = cor;
            _botao.BackColor = ControlPaint.Dark(cor);
            _botao.Text = _pausado() ? "Continuar" : "Parar";
            _botao.Visible = botao;
            if (_modo != ModoDaFaixa.SEM && !TopMost) TopMost = true;
            if (AoMudar != null) { try { AoMudar(cor, texto); } catch (Exception) { } }
        }

        // ── barra de aplicativo (SHAppBarMessage) ────────────────────────

        void RegistrarBarra()
        {
            try
            {
                _mensagemDaBarra = RegisterWindowMessage("Vesperian.Faixa");
                APPBARDATA abd = Dados();
                abd.uCallbackMessage = _mensagemDaBarra;
                if (SHAppBarMessage(0x00000000 /* ABM_NEW */, ref abd) == 0) return;
                _barra = true;
                Posicionar();
            }
            catch (Exception) { _barra = false; }
        }

        void Posicionar()
        {
            if (!_barra) return;
            Rectangle tela = Screen.PrimaryScreen.Bounds;
            APPBARDATA abd = Dados();
            abd.uEdge = 1; // ABE_TOP
            abd.rc.Left = tela.Left;
            abd.rc.Right = tela.Right;
            abd.rc.Top = tela.Top;
            abd.rc.Bottom = tela.Top + _altura;
            SHAppBarMessage(0x00000002 /* ABM_QUERYPOS */, ref abd);
            abd.rc.Bottom = abd.rc.Top + _altura;
            SHAppBarMessage(0x00000003 /* ABM_SETPOS */, ref abd);
            Bounds = new Rectangle(abd.rc.Left, abd.rc.Top, abd.rc.Right - abd.rc.Left, _altura);
            ComputadorWindows.DefinirFaixa(Bounds);
        }

        void TirarBarra()
        {
            if (!_barra) return;
            _barra = false;
            try { APPBARDATA abd = Dados(); SHAppBarMessage(0x00000001 /* ABM_REMOVE */, ref abd); } catch (Exception) { }
        }

        APPBARDATA Dados()
        {
            APPBARDATA abd = new APPBARDATA();
            abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
            abd.hWnd = Handle;
            return abd;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 /* WM_HOTKEY */) { try { _alternar(); } catch (Exception) { } return; }
            if (_barra && m.Msg == _mensagemDaBarra && m.WParam.ToInt64() == 1 /* ABN_POSCHANGED */) Posicionar();
            if (m.Msg == 0x007E /* WM_DISPLAYCHANGE */) { base.WndProc(ref m); Posicionar(); return; }
            base.WndProc(ref m);
        }

        public void FecharDeVez()
        {
            _fechar = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 na faixa não a esconde: enquanto o agente roda, ela fica.
            if (!_fechar && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            try { UnregisterHotKey(Handle, 1); UnregisterHotKey(Handle, 2); } catch (Exception) { }
            TirarBarra();
            base.OnFormClosing(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public int uCallbackMessage; public int uEdge; public RECT rc; public IntPtr lParam; }
        [DllImport("shell32.dll")] static extern uint SHAppBarMessage(uint msg, ref APPBARDATA dados);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string nome);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr janela, int id, uint mods, uint tecla);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr janela, int id);
    }

    /// Ícone da bandeja com uma bolinha da cor do estado (vermelho trabalhando, laranja parada ou sem tela, cinza sem
    /// conexão): é o aviso principal quando a faixa está desligada.
    static class IconeDoEstado
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icone);
        static IntPtr _anterior = IntPtr.Zero;

        public static void Aplicar(NotifyIcon bandeja, Icon base_, Color cor, string texto)
        {
            if (bandeja == null) return;
            try
            {
                using (Bitmap b = new Bitmap(16, 16))
                {
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        if (base_ != null) g.DrawIcon(base_, new Rectangle(0, 0, 16, 16));
                        using (SolidBrush pincel = new SolidBrush(cor)) g.FillEllipse(pincel, 7, 7, 9, 9);
                        using (Pen borda = new Pen(Color.White, 1.5f)) g.DrawEllipse(borda, 7, 7, 9, 9);
                    }
                    IntPtr h = b.GetHicon();
                    bandeja.Icon = Icon.FromHandle(h);
                    if (_anterior != IntPtr.Zero) DestroyIcon(_anterior);
                    _anterior = h;
                }
                string t = string.IsNullOrEmpty(texto) ? "Vesperian Agent" : texto;
                bandeja.Text = t.Length > 63 ? t.Substring(0, 60) + "..." : t;
            }
            catch (Exception) { }
        }
    }

    /// Janelinha da primeira vez: endereço do servidor e passe.
    class JanelaDeConfiguracao : Form
    {
        readonly TextBox _servidor = new TextBox();
        readonly TextBox _passe = new TextBox();
        readonly CheckBox _iniciar = new CheckBox();
        public string Servidor;
        public string Passe;
        public bool IniciarComWindows;

        public JanelaDeConfiguracao(string servidorAtual, bool iniciarAtual)
        {
            Text = "Vesperian Agent";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            ClientSize = new Size(460, 230);
            Label explica = new Label();
            explica.Text = "Este programa deixa o Vesperian usar ESTA sessão do Windows (só esta). Crie o agente no painel "
                + "do Vesperian (Computadores › Gerar passe) e cole aqui o endereço do servidor e o passe agt_….";
            explica.SetBounds(14, 10, 432, 48);
            Label l1 = new Label(); l1.Text = "Endereço do servidor (ex.: http://10.0.2.2:8765)"; l1.SetBounds(14, 62, 432, 18);
            _servidor.SetBounds(14, 80, 432, 24);
            _servidor.Text = servidorAtual ?? "http://10.0.2.2:8765";
            Label l2 = new Label(); l2.Text = "Passe do PC do Vesperian (agt_…)"; l2.SetBounds(14, 110, 432, 18);
            _passe.SetBounds(14, 128, 432, 24);
            _passe.UseSystemPasswordChar = true;
            _iniciar.Text = "Iniciar com o Windows (atalho na pasta Inicializar deste usuário)";
            _iniciar.SetBounds(14, 160, 432, 22);
            _iniciar.Checked = iniciarAtual;
            Button ok = new Button(); ok.Text = "Conectar"; ok.SetBounds(270, 192, 86, 28);
            Button cancelar = new Button(); cancelar.Text = "Cancelar"; cancelar.SetBounds(362, 192, 84, 28);
            cancelar.DialogResult = DialogResult.Cancel;
            ok.Click += delegate
            {
                string s = Travas.ServidorValido(_servidor.Text);
                string p = (_passe.Text ?? "").Trim();
                if (s == null) { MessageBox.Show(this, "Use https:// ou http:// com um endereço da rede local (ex.: http://10.0.2.2:8765).", Text); return; }
                if (!Travas.PasseValido(p)) { MessageBox.Show(this, "O passe começa com agt_ e só tem letras, números, _ e -.", Text); return; }
                Servidor = s;
                Passe = p;
                IniciarComWindows = _iniciar.Checked;
                DialogResult = DialogResult.OK;
                Close();
            };
            AcceptButton = ok;
            CancelButton = cancelar;
            Controls.AddRange(new Control[] { explica, l1, _servidor, l2, _passe, _iniciar, ok, cancelar });
        }
    }

    /// Texto sem acento e em minúsculas (comparações de nomes e títulos).
    static class TextoSimples
    {
        public static string Normalizar(string s)
        {
            if (s == null) return "";
            string d = s.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder();
            foreach (char c in d)
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }

    /// Pasta, configuração (DPAPI), log e atalho de inicialização.
    static class Local
    {
        static readonly byte[] Entropia = Encoding.UTF8.GetBytes("Vesperian.config.v1");

        public static string Pasta
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vesperian"); }
        }

        public static string PastaDosAtalhos { get { return Path.Combine(Pasta, "atalhos"); } }

        public const string PASTA_DE_ENTREGAS_PADRAO = "C:\\VesperEntregas";

        /// Cria a pasta com acesso só do usuário atual (sem herdar permissões) e a subpasta dos atalhos.
        public static void PrepararPasta()
        {
            DirectorySecurity ds = new DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            ds.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            if (!Directory.Exists(Pasta)) Directory.CreateDirectory(Pasta, ds);
            else Directory.SetAccessControl(Pasta, ds);
            if (!Directory.Exists(PastaDosAtalhos)) Directory.CreateDirectory(PastaDosAtalhos);
        }

        /// Grava servidor e passe; a pasta de entregas só muda se vier uma (null = mantém a que já estava; sem nenhuma, o
        /// programa usa o padrão).
        public static void Salvar(string servidor, string passe, string pastaDeEntregas)
        {
            PrepararPasta();
            if (pastaDeEntregas == null) pastaDeEntregas = LerEntregasGuardada();
            string texto = servidor + "\n" + passe + (string.IsNullOrEmpty(pastaDeEntregas) ? "" : "\n" + pastaDeEntregas);
            byte[] claro = Encoding.UTF8.GetBytes(texto);
            byte[] cifrado = ProtectedData.Protect(claro, Entropia, DataProtectionScope.CurrentUser);
            Array.Clear(claro, 0, claro.Length);
            File.WriteAllText(Path.Combine(Pasta, "config"), Convert.ToBase64String(cifrado), Encoding.ASCII);
        }

        public static void Salvar(string servidor, string passe)
        {
            Salvar(servidor, passe, null);
        }

        /// A pasta de entregas gravada na configuração (null = nenhuma gravada).
        public static string LerEntregasGuardada()
        {
            string s, p, e;
            return Ler(out s, out p, out e) ? e : null;
        }

        public static bool Ler(out string servidor, out string passe)
        {
            string e;
            return Ler(out servidor, out passe, out e);
        }

        /// pastaDeEntregas: a gravada (null = nenhuma; o chamador usa o padrão).
        public static bool Ler(out string servidor, out string passe, out string pastaDeEntregas)
        {
            servidor = null;
            passe = null;
            pastaDeEntregas = null;
            try
            {
                string arq = Path.Combine(Pasta, "config");
                if (!File.Exists(arq)) return false;
                byte[] claro = ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(arq).Trim()), Entropia, DataProtectionScope.CurrentUser);
                string[] partes = Encoding.UTF8.GetString(claro).Split('\n');
                Array.Clear(claro, 0, claro.Length);
                if (partes.Length != 2 && partes.Length != 3) return false;
                servidor = Travas.ServidorValido(partes[0]);
                passe = partes[1];
                if (partes.Length == 3) pastaDeEntregas = PastaDeEntregas.Normalizar(partes[2]);
                return servidor != null && Travas.PasseValido(passe);
            }
            catch (Exception) { return false; }
        }

        static readonly object _travaLog = new object();

        /// Log sem conteúdo digitado, sem passe, sem foto. Gira em 1 MB.
        public static void Log(string linha)
        {
            try
            {
                lock (_travaLog)
                {
                    string arq = Path.Combine(Pasta, "agente.log");
                    if (File.Exists(arq) && new FileInfo(arq).Length > 1024 * 1024)
                    {
                        string velho = arq + ".1";
                        if (File.Exists(velho)) File.Delete(velho);
                        File.Move(arq, velho);
                    }
                    File.AppendAllText(arq, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + linha + "\r\n", Encoding.UTF8);
                }
            }
            catch (Exception) { }
        }

        static string AtalhoDeInicio
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Vesperian Agent.lnk"); }
        }

        public static bool IniciaComWindows { get { return File.Exists(AtalhoDeInicio); } }

        public static void IniciarComWindows(bool ligar)
        {
            try
            {
                if (!ligar) { if (File.Exists(AtalhoDeInicio)) File.Delete(AtalhoDeInicio); return; }
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { AtalhoDeInicio });
                Type lt = lnk.GetType();
                string exe = Application.ExecutablePath;
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(exe) });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Vesperian Agent" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                Marshal.FinalReleaseComObject(lnk);
                Marshal.FinalReleaseComObject(shell);
            }
            catch (Exception) { }
        }
    }

    /// Ponte dos avisos do agente para a faixa e a bandeja.
    class AvisosNaTela : IAvisos
    {
        public Faixa Faixa;
        public NotifyIcon Bandeja;
        string _semTelaAvisado; // o balão de "sem tela" sai uma vez por motivo, não a cada comando

        public void Situacao(string situacao, string detalhe)
        {
            if (Faixa != null) Faixa.Mostrar(situacao, detalhe);
            if (situacao == "revogado") Balao("agente do Vesperian parado",
                "O passe foi revogado ou o PC foi removido no servidor. Gere um passe novo no painel do Vesperian.");
            else if (situacao == "sem_tela")
            {
                if (_semTelaAvisado != detalhe)
                {
                    _semTelaAvisado = detalhe;
                    Balao("Vesperian sem tela", Mensagens.SemTela(detalhe));
                }
            }
            else if (situacao == "conectado") _semTelaAvisado = null; // "trabalhando" não zera: o balão não repete a cada comando
        }

        void Balao(string titulo, string texto)
        {
            if (Bandeja == null) return;
            try { Bandeja.ShowBalloonTip(10000, titulo, texto, ToolTipIcon.Warning); }
            catch (Exception) { }
        }
    }

    /// Manter o PC do Vesperian acordado e sem bloquear quando ninguém mexe (ligado por padrão; desliga no menu da bandeja).
    static class Acordado
    {
        /// Parado há quanto tempo o toque de mouse acontece (o bloqueio mais curto do Windows costuma ser 5 min).
        public const int CUTUCAR_DEPOIS_MS = 4 * 60 * 1000;
        /// Sem sinal do laço por tanto tempo = travado (o comando mais longo, esperar_janela, fica bem abaixo disso).
        public static readonly TimeSpan TRAVADO_DEPOIS = TimeSpan.FromMinutes(10);
        const string ARQUIVO_DESLIGADO = "acordado-desligado";

        public static bool Ligado
        {
            get { try { return !File.Exists(Path.Combine(Local.Pasta, ARQUIVO_DESLIGADO)); } catch (Exception) { return true; } }
        }

        public static void Ligar(bool ligar)
        {
            try
            {
                string arq = Path.Combine(Local.Pasta, ARQUIVO_DESLIGADO);
                if (ligar) { if (File.Exists(arq)) File.Delete(arq); }
                else File.WriteAllText(arq, "1");
                Local.Log(ligar ? "manter o PC acordado: ligado" : "manter o PC acordado: desligado");
                if (!ligar) Soltar();
            }
            catch (Exception) { }
        }

        /// Regra pura (testada): só cutuca ligado, com a sessão na tela e parado há tempo suficiente.
        public static bool PrecisaCutucar(bool ligado, string sessao, long paradoMs)
        {
            return ligado && sessao == "ativa" && paradoMs >= CUTUCAR_DEPOIS_MS;
        }

        /// Regra pura (testada): o laço está travado?
        public static bool Travado(DateTime vivoEm, DateTime agora)
        {
            return agora - vivoEm > TRAVADO_DEPOIS;
        }

        public static void Manter(Func<string> sessao)
        {
            if (!Ligado) return;
            // ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED: vale enquanto esta thread (a da tela) viver.
            SetThreadExecutionState(0x80000000u | 0x00000001u | 0x00000002u);
            long parado = Parado();
            if (parado >= CUTUCAR_DEPOIS_MS && PrecisaCutucar(true, sessao(), parado)) Cutucar();
        }

        public static void Soltar()
        {
            SetThreadExecutionState(0x80000000u);
        }

        static long Parado()
        {
            LASTINPUTINFO li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref li)) return 0;
            return unchecked((uint)Environment.TickCount - li.dwTime);
        }

        /// Movimento de mouse de 0 pixel: o ponteiro não sai do lugar, mas o Windows conta como "alguém mexeu".
        static void Cutucar()
        {
            INPUT[] i = new INPUT[1];
            i[0].type = 0; // INPUT_MOUSE
            i[0].mi.dx = 0;
            i[0].mi.dy = 0;
            i[0].mi.dwFlags = 0x0001; // MOUSEEVENTF_MOVE (relativo)
            SendInput(1, i, Marshal.SizeOf(typeof(INPUT)));
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public MOUSEINPUT mi; }

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint esFlags);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int tamanho);
    }

    /// Põe a tela da sessão do Vesperian em 1920×1080.
    /// No console (depois do tscon) o próprio Windows troca. Na Área de Trabalho Remota quem manda é a conexão: o
    /// Windows recusa a troca e o agente avisa no log; abra a conexão em 1920×1080 (arquivo .rdp do instalador).
    static class TelaFullHd
    {
        public const int LARGURA = 1920, ALTURA = 1080;
        /// Depois de uma recusa, só tenta de novo para o mesmo tamanho daqui a 10 min (sem piscar a tela à toa).
        public static readonly TimeSpan ESPERA_DEPOIS_DE_RECUSA = TimeSpan.FromMinutes(10);
        const string ARQUIVO_DESLIGADO = "fullhd-desligado";
        static Size _recusado = Size.Empty;
        static DateTime _recusadoEm = DateTime.MinValue;

        public static bool Ligado
        {
            get { try { return !File.Exists(Path.Combine(Local.Pasta, ARQUIVO_DESLIGADO)); } catch (Exception) { return true; } }
        }

        public static void Ligar(bool ligar)
        {
            try
            {
                string arq = Path.Combine(Local.Pasta, ARQUIVO_DESLIGADO);
                if (ligar) { if (File.Exists(arq)) File.Delete(arq); _recusado = Size.Empty; }
                else File.WriteAllText(arq, "1");
                Local.Log(ligar ? "tela em 1920x1080: ligado" : "tela em 1920x1080: desligado");
            }
            catch (Exception) { }
        }

        /// Regra pura (testada): tentar trocar agora?
        public static bool DeveTentar(bool ligado, Size atual, Size recusado, DateTime recusadoEm, DateTime agora)
        {
            if (!ligado || atual.Width <= 0 || atual.Height <= 0) return false;
            if (atual.Width == LARGURA && atual.Height == ALTURA) return false;
            if (atual == recusado && agora - recusadoEm < ESPERA_DEPOIS_DE_RECUSA) return false;
            return true;
        }

        /// true = a resolução mudou (o servidor deve receber o tamanho novo).
        public static bool Manter(Action<string> log)
        {
            Size atual = Screen.PrimaryScreen.Bounds.Size;
            if (!DeveTentar(Ligado, atual, _recusado, _recusadoEm, DateTime.UtcNow)) return false;
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            if (!EnumDisplaySettings(null, -1 /* ENUM_CURRENT_SETTINGS */, ref dm)) { Recusou(atual, log, "não li a tela atual"); return false; }
            dm.dmPelsWidth = LARGURA;
            dm.dmPelsHeight = ALTURA;
            dm.dmFields = 0x00080000 | 0x00100000; // DM_PELSWIDTH | DM_PELSHEIGHT
            int teste = ChangeDisplaySettings(ref dm, 0x00000002 /* CDS_TEST */);
            if (teste != 0) { Recusou(atual, log, "o Windows não oferece 1920x1080 aqui (código " + teste + ")"); return false; }
            int r = ChangeDisplaySettings(ref dm, 0x00000001 /* CDS_UPDATEREGISTRY */);
            if (r != 0) { Recusou(atual, log, "o Windows recusou (código " + r + ")"); return false; }
            log("tela trocada de " + atual.Width + "x" + atual.Height + " para 1920x1080");
            _recusado = Size.Empty;
            return true;
        }

        static void Recusou(Size atual, Action<string> log, string motivo)
        {
            if (atual != _recusado) log("tela em " + atual.Width + "x" + atual.Height + ", não deu para pôr em 1920x1080: " + motivo
                + ". Na Área de Trabalho Remota, abra a conexão em 1920x1080.");
            _recusado = atual;
            _recusadoEm = DateTime.UtcNow;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dispositivo, int modo, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);
    }

    static class Programa
    {
        const string MUTEX = "Local\\Vesperian.Unico";
        const string EVENTO_SAIR = "Local\\Vesperian.Sair";

        [STAThread]
        static int Main(string[] args)
        {
            string servidorArg = null, passeArg = null, entregasArg = null;
            bool sair = false, soConfigurar = false, mostrarEntregas = false, seFechado = false, reiniciar = false;
            foreach (string a in args)
            {
                string x = a.Trim();
                if (x.StartsWith("/servidor:", StringComparison.OrdinalIgnoreCase)) servidorArg = x.Substring(10);
                else if (x.StartsWith("/passe:", StringComparison.OrdinalIgnoreCase)) passeArg = x.Substring(7);
                else if (x.Equals("/sair", StringComparison.OrdinalIgnoreCase)) sair = true;
                else if (x.Equals("/so-configurar", StringComparison.OrdinalIgnoreCase)) soConfigurar = true;
                else if (x.StartsWith("/entregas:", StringComparison.OrdinalIgnoreCase)) entregasArg = x.Substring(10);
                else if (x.Equals("/entregas-atual", StringComparison.OrdinalIgnoreCase)) mostrarEntregas = true;
                // /se-fechado: a tarefa agendada "agente sempre aberto" chama a cada poucos minutos; já aberto = sai calado.
                else if (x.Equals("/se-fechado", StringComparison.OrdinalIgnoreCase)) seFechado = true;
                // /reiniciar: o próprio agente se reabre depois de um erro grave ou travamento (espera o antigo fechar).
                else if (x.Equals("/reiniciar", StringComparison.OrdinalIgnoreCase)) reiniciar = true;
            }

            if (mostrarEntregas)
            {
                // Para o script de instalação saber qual pasta está em uso (só o caminho, na saída padrão).
                try { Console.Out.Write(PastaEmUso()); } catch (Exception) { }
                return 0;
            }

            if (sair)
            {
                try { using (EventWaitHandle e = EventWaitHandle.OpenExisting(EVENTO_SAIR)) e.Set(); } catch (Exception) { }
                return 0;
            }

            // Erro inesperado em qualquer parte: registra e segue (tela) ou se reabre sozinho (fora da tela).
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e)
            {
                Local.Log("erro inesperado na tela (" + (e.Exception == null ? "?" : e.Exception.GetType().Name) + "); o agente continua");
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                Local.Log("erro grave (" + (ex == null ? "?" : ex.GetType().Name) + "); o agente vai se reabrir");
                Reabrir();
            };

            DpiPorMonitor();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // /passe:- = lê o passe da entrada padrão (o script de instalação não o põe na linha de comando).
            if (passeArg == "-")
            {
                try { passeArg = (Console.In.ReadLine() ?? "").Trim(); } catch (Exception) { passeArg = ""; }
            }
            string entregasNova = null;
            if (entregasArg != null)
            {
                entregasNova = PastaDeEntregas.Normalizar(entregasArg);
                if (entregasNova == null)
                {
                    if (!soConfigurar) MessageBox.Show("Pasta de entregas inválida (use um caminho completo, como C:\\VesperEntregas).", "Vesperian Agent");
                    return 2;
                }
            }
            if (servidorArg == null && passeArg == null && entregasNova != null && soConfigurar)
            {
                // Só trocar a pasta de entregas, mantendo servidor e passe já guardados.
                string s0, p0;
                if (!Local.Ler(out s0, out p0)) return 2;
                try { Local.Salvar(s0, p0, entregasNova); }
                catch (Exception) { return 4; }
                Local.Log("pasta de entregas trocada");
                return 0;
            }
            if (servidorArg != null || passeArg != null)
            {
                string s = Travas.ServidorValido(servidorArg);
                string p = (passeArg ?? "").Trim();
                if (s == null || !Travas.PasseValido(p))
                {
                    if (!soConfigurar) MessageBox.Show("Servidor ou passe (agt_…) inválido.", "Vesperian Agent");
                    return 2;
                }
                try { Local.Salvar(s, p, entregasNova); }
                catch (Exception) { if (!soConfigurar) MessageBox.Show("Não consegui guardar a configuração.", "Vesperian Agent"); return 4; }
                Local.Log("configuração gravada (servidor " + s + ")");
                if (soConfigurar) return 0;
            }
            else if (soConfigurar) return 2;

            bool novo;
            using (Mutex unico = new Mutex(true, MUTEX, out novo))
            {
                if (!novo && reiniciar)
                {
                    // O agente antigo ainda está fechando: espera até 30 s pela vez.
                    try { novo = unico.WaitOne(30000); }
                    catch (AbandonedMutexException) { novo = true; } // o antigo morreu segurando: a vez é nossa
                }
                if (!novo)
                {
                    if (!seFechado && !reiniciar)
                        MessageBox.Show("O agente do Vesperian já está aberto nesta sessão (veja o ícone na bandeja).", "Vesperian Agent");
                    return 3;
                }
                string servidor, passe, entregas;
                try { Local.PrepararPasta(); } catch (Exception) { }
                if (!Local.Ler(out servidor, out passe, out entregas))
                {
                    if (seFechado || reiniciar) return 1; // sem configuração, a tarefa agendada não abre janela nenhuma
                    using (JanelaDeConfiguracao j = new JanelaDeConfiguracao(null, true))
                    {
                        if (j.ShowDialog() != DialogResult.OK) return 1;
                        servidor = j.Servidor;
                        passe = j.Passe;
                        try { Local.Salvar(servidor, passe); }
                        catch (Exception) { MessageBox.Show("Não consegui guardar a configuração.", "Vesperian Agent"); return 4; }
                        Local.IniciarComWindows(j.IniciarComWindows);
                    }
                }
                Rodar(servidor, passe, entregas ?? Local.PASTA_DE_ENTREGAS_PADRAO);
                return 0;
            }
        }

        /// A pasta de entregas em uso: a gravada na configuração ou o padrão.
        static string PastaEmUso()
        {
            return Local.LerEntregasGuardada() ?? Local.PASTA_DE_ENTREGAS_PADRAO;
        }

        static readonly ManualResetEvent eventoDeSaida = new ManualResetEvent(false);
        static volatile bool saidaPedida;

        /// Abre outra cópia do agente que espera esta fechar (/reiniciar). Nunca abre duas vezes nem depois do "Sair".
        static int _reabriu;
        static void Reabrir()
        {
            if (saidaPedida || Interlocked.Exchange(ref _reabriu, 1) == 1) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, "/reiniciar");
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
                Process.Start(psi);
            }
            catch (Exception) { Local.Log("não consegui me reabrir; a tarefa agendada abre de novo em alguns minutos"); }
        }

        static void Rodar(string servidor, string passe, string pastaDeEntregas)
        {
            AvisosNaTela avisos = new AvisosNaTela();
            ComputadorWindows pc = new ComputadorWindows();
            Agente agente = new Agente(servidor, passe, pc, avisos, Local.PastaDosAtalhos, pastaDeEntregas);
            agente.Log = Local.Log;
            Faixa faixa = null;
            faixa = new Faixa(delegate { return agente.Pausado; }, delegate
            {
                if (agente.Revogado) return;
                if (agente.Pausado) agente.Continuar(); else agente.Pausar();
                faixa.Mostrar(agente.Pausado ? "pausado" : "conectado", agente.Nome);
                // Sem faixa na tela, o atalho Ctrl+Alt+Pause precisa de um retorno visível.
                if (faixa.Modo != ModoDaFaixa.DISCRETA && faixa.Modo != ModoDaFaixa.COMPLETA && avisos.Bandeja != null)
                {
                    try
                    {
                        avisos.Bandeja.ShowBalloonTip(4000, "agente do Vesperian", agente.Pausado
                            ? "Parada. Nenhum comando é aceito até Continuar (Ctrl+Alt+Pause de novo)."
                            : "Continuando.", ToolTipIcon.Info);
                    }
                    catch (Exception) { }
                }
            });
            avisos.Faixa = faixa;

            NotifyIcon bandeja = new NotifyIcon();
            Icon iconeBase;
            try { iconeBase = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { iconeBase = SystemIcons.Application; }
            bandeja.Icon = iconeBase;
            bandeja.Text = "Vesperian Agent";
            faixa.AoMudar = delegate(Color cor, string texto) { IconeDoEstado.Aplicar(bandeja, iconeBase, cor, texto); };
            ContextMenu menu = new ContextMenu();
            MenuItem parar = new MenuItem("Parar / Continuar");
            parar.Click += delegate
            {
                if (agente.Revogado) return;
                if (agente.Pausado) agente.Continuar(); else agente.Pausar();
                faixa.Mostrar(agente.Pausado ? "pausado" : "conectado", agente.Nome);
            };
            MenuItem iniciar = new MenuItem("Iniciar com o Windows");
            iniciar.Checked = Local.IniciaComWindows;
            iniciar.Click += delegate { Local.IniciarComWindows(!Local.IniciaComWindows); iniciar.Checked = Local.IniciaComWindows; };
            MenuItem trocar = new MenuItem("Trocar servidor ou passe…");
            trocar.Click += delegate
            {
                using (JanelaDeConfiguracao j = new JanelaDeConfiguracao(servidor, Local.IniciaComWindows))
                {
                    if (j.ShowDialog() != DialogResult.OK) return;
                    try { Local.Salvar(j.Servidor, j.Passe); } catch (Exception) { return; }
                    Local.IniciarComWindows(j.IniciarComWindows);
                    MessageBox.Show("Guardado. O agente vai fechar; abra-o de novo para usar o passe novo.", "Vesperian Agent");
                    Application.Exit();
                }
            };
            MenuItem acordado = new MenuItem("Não deixar o PC dormir nem bloquear");
            acordado.Checked = Acordado.Ligado;
            acordado.Click += delegate { Acordado.Ligar(!Acordado.Ligado); acordado.Checked = Acordado.Ligado; };
            MenuItem sair = new MenuItem("Sair");
            sair.Click += delegate { saidaPedida = true; Application.Exit(); };
            // Faixa na tela: sem faixa (padrão), discreta ou completa. Guardado neste PC.
            MenuItem modoFaixa = new MenuItem("Faixa na tela");
            string[] modos = { ModoDaFaixa.SEM, ModoDaFaixa.DISCRETA, ModoDaFaixa.COMPLETA };
            string[] nomes = { "Sem faixa (só o ícone)", "Discreta (canto de cima)", "Completa (topo da tela)" };
            for (int i = 0; i < modos.Length; i++)
            {
                string m = modos[i];
                MenuItem item = new MenuItem(nomes[i]);
                item.RadioCheck = true;
                item.Checked = ModoDaFaixa.Atual == m;
                item.Click += delegate
                {
                    ModoDaFaixa.Guardar(m);
                    faixa.AplicarModo(m);
                    foreach (MenuItem outro in modoFaixa.MenuItems) outro.Checked = false;
                    ((MenuItem)modoFaixa.MenuItems[Array.IndexOf(modos, m)]).Checked = true;
                };
                modoFaixa.MenuItems.Add(item);
            }
            MenuItem fullHd = new MenuItem("Manter a tela em 1920×1080");
            fullHd.Checked = TelaFullHd.Ligado;
            fullHd.Click += delegate { TelaFullHd.Ligar(!TelaFullHd.Ligado); fullHd.Checked = TelaFullHd.Ligado; };
            menu.MenuItems.AddRange(new MenuItem[] { parar, iniciar, acordado, fullHd, trocar, new MenuItem("-"), sair });
            bandeja.ContextMenu = menu;
            bandeja.Visible = true;
            avisos.Bandeja = bandeja;

            // /sair vindo de outro processo (script de instalação/atualização).
            EventWaitHandle eventoSair = new EventWaitHandle(false, EventResetMode.AutoReset, EVENTO_SAIR);
            Thread vigia = new Thread(delegate()
            {
                try
                {
                    eventoSair.WaitOne();
                    saidaPedida = true;
                    faixa.BeginInvoke(new Action(Application.Exit));
                }
                catch (Exception) { }
            });
            vigia.IsBackground = true;
            vigia.Start();

            Local.Log("agente iniciado (versão " + Agente.VERSAO + ")");
            faixa.Shown += delegate { agente.Iniciar(); };

            // Sem ninguém mexendo, o Windows apagava a tela, bloqueava ou dormia: o Vesperian ficava sem tela ("caía" no AFK).
            // A cada 30 s, na thread da tela: pede para manter tela e PC ligados e, parado há 4 min, um toque de mouse
            // sem mover o ponteiro zera o relógio de inatividade (protetor de tela com senha, bloqueio por inatividade).
            System.Windows.Forms.Timer relogioAcordado = new System.Windows.Forms.Timer();
            relogioAcordado.Interval = 30000;
            relogioAcordado.Tick += delegate
            {
                try { Acordado.Manter(pc.EstadoDaSessao); } catch (Exception) { }
                try { if (TelaFullHd.Manter(Local.Log)) agente.Reanunciar(); } catch (Exception) { }
            };
            relogioAcordado.Start();
            try { Acordado.Manter(pc.EstadoDaSessao); } catch (Exception) { }
            // A tela do Vesperian em 1920×1080 (o aplicativo inteiro cabe e a I.A enxerga melhor): tenta já ao abrir.
            try { TelaFullHd.Manter(Local.Log); } catch (Exception) { }

            // Vigia: o laço do agente parou de dar sinal de vida por muito tempo (rede presa, defeito) = reabre o agente.
            Thread vigiaDoLaco = new Thread(delegate()
            {
                while (!eventoDeSaida.WaitOne(60000))
                {
                    if (agente.Revogado) return;
                    if (Acordado.Travado(agente.VivoEm, DateTime.UtcNow))
                    {
                        Local.Log("o laço do agente travou (sem sinal desde " + agente.VivoEm.ToString("HH:mm:ss") + " UTC); reabrindo");
                        Reabrir();
                        try { faixa.BeginInvoke(new Action(Application.Exit)); } catch (Exception) { Environment.Exit(5); }
                        return;
                    }
                }
            });
            vigiaDoLaco.IsBackground = true;
            vigiaDoLaco.Name = "Vigia";
            vigiaDoLaco.Start();
            Application.ApplicationExit += delegate
            {
                eventoDeSaida.Set();
                relogioAcordado.Stop();
                try { Acordado.Soltar(); } catch (Exception) { }
                agente.Encerrar();
                try { pc.SoltarTudo(); } catch (Exception) { }
                bandeja.Visible = false;
                bandeja.Dispose();
                try { faixa.FecharDeVez(); } catch (Exception) { }
                Local.Log("agente encerrado");
            };
            Application.Run(faixa);
        }

        static void DpiPorMonitor()
        {
            try { if (SetProcessDpiAwareness(2) == 0) return; } catch (Exception) { }
            try { SetProcessDPIAware(); } catch (Exception) { }
        }

        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int valor);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    }
}
