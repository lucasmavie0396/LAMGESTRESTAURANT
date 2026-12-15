using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Runtime.Versioning;
using LAMGestRestaurant.Application.Impressao;

namespace LAMGestRestaurant.Infrastructure.Impressao;

/// <summary>
/// Impressão pelo spooler do Windows (qualquer impressora com driver: térmica de talão 58/80 mm ou A4), sem diálogo,
/// com a disposição da <see cref="Disposicao"/> (igual ao PDF). Usada pelo servidor e pelo agente de impressão dos postos.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ImpressaoWindows
{
    /// <summary>Impressoras instaladas no Windows deste computador (para quem corre o processo).</summary>
    public static IReadOnlyList<string> Instaladas() =>
        [.. PrinterSettings.InstalledPrinters.Cast<string>().Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Imprime o documento; com <paramref name="ficheiro"/>, imprime para ficheiro (ex.: «Microsoft Print to PDF», diagnóstico).</summary>
    public static void Imprimir(string nomeWindows, int larguraPapelMm, DocumentoImpressao documento, byte[]? logotipo = null, string? ficheiro = null) =>
        Executar(nomeWindows, larguraPapelMm, documento, logotipo, ficheiro);

    /// <summary>Logótipo legível; uma imagem inválida não impede a impressão do documento.</summary>
    private static Image? CarregarLogotipo(byte[]? dados)
    {
        if (dados is null || dados.Length == 0)
            return null;
        try
        {
            return Image.FromStream(new MemoryStream(dados));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Fontes Arial do tamanho do papel e medição em milímetros (tipográfica, sem as folgas do GDI+).</summary>
    private sealed class Fontes : IMedidorTexto, IDisposable
    {
        private readonly Font normal, negrito, grande;
        private readonly Bitmap imagem = new(1, 1);
        private readonly Graphics medida;

        public Fontes(int larguraPapelMm)
        {
            var tamanho = (float)Disposicao.TamanhoFonte(larguraPapelMm);
            normal = new Font("Arial", tamanho);
            negrito = new Font("Arial", tamanho, FontStyle.Bold);
            grande = new Font("Arial", tamanho * 1.35f, FontStyle.Bold);
            medida = Graphics.FromImage(imagem);
            medida.PageUnit = GraphicsUnit.Millimeter;
        }

        public Font Fonte(EstiloTexto e) => e switch { EstiloTexto.Grande => grande, EstiloTexto.Negrito => negrito, _ => normal };
        public double Largura(string texto, EstiloTexto estilo) =>
            texto.Length == 0 ? 0 : medida.MeasureString(texto, Fonte(estilo), PointF.Empty, StringFormat.GenericTypographic).Width;
        public double Altura(EstiloTexto estilo) => Fonte(estilo).GetHeight(medida);

        public void Dispose()
        {
            normal.Dispose(); negrito.Dispose(); grande.Dispose(); medida.Dispose(); imagem.Dispose();
        }
    }

    /// <summary>Largura que as térmicas imprimem quando o driver não a indica: 72 mm no rolo de 80 mm, 48 mm no de 58 mm.</summary>
    public static double ImprimivelPadrao(int larguraPapelMm) => Disposicao.ImprimivelPadrao(larguraPapelMm);

    private static void Executar(string nomeWindows, int larguraPapelMm, DocumentoImpressao documento, byte[]? logotipo, string? ficheiro)
    {
        // Só comandos (ex.: abrir a gaveta): não há nada para desenhar.
        if (documento.SoComandos)
        {
            if (ficheiro is null)
                EnviarComandos(nomeWindows, documento.Titulo, [.. documento.AbrirGaveta ? AbrirGavetaEscPos : [], .. documento.Bip?.Comandos() ?? []]);
            return;
        }

        // Impressoras sem driver próprio («Generic / Text Only»): o talão vai já pronto em ESC/POS.
        if (EscPos.Directo(documento, larguraPapelMm))
        {
            using var logoDirecto = CarregarLogotipo(logotipo);
            EnviarEscPos(nomeWindows, larguraPapelMm, documento, logoDirecto, ficheiro);
            return;
        }

        var a4 = larguraPapelMm >= Disposicao.LarguraA4;
        using var pd = new PrintDocument { DocumentName = documento.Titulo, PrintController = new StandardPrintController() };
        pd.PrinterSettings.PrinterName = nomeWindows;
        if (!pd.PrinterSettings.IsValid)
            throw new InvalidOperationException($"A impressora «{nomeWindows}» não está disponível neste servidor.");
        if (ficheiro is not null)
        {
            pd.PrinterSettings.PrintToFile = true;
            pd.PrinterSettings.PrintFileName = ficheiro;
        }

        // Talão: desenha-se na área que a impressora imprime de facto (o driver indica-a), a partir do seu início,
        // para o texto ficar encostado à esquerda e nada ser cortado à direita.
        double? imprimivel = null;
        var deslocamento = 0.0;
        if (!a4 && documento.Etiquetas is null)
        {
            var indicada = pd.DefaultPageSettings.PrintableArea.Width * 0.254;
            var padrao = ImprimivelPadrao(larguraPapelMm);
            // Alguns drivers indicam quase a largura do papel (ex.: 78 mm), mas a cabeça só imprime 72 mm, centrados: nunca
            // passar desse valor e, nesse caso, centrar o desenho na área indicada (cortava dos dois lados).
            imprimivel = indicada >= 30 ? Math.Min(indicada, padrao) : padrao;
            deslocamento = indicada > padrao ? (Math.Min(indicada, larguraPapelMm) - padrao) / 2 : 0;
        }

        using var fontes = new Fontes(larguraPapelMm);
        using var logo = CarregarLogotipo(logotipo);
        var paginas = Disposicao.Dispor(documento, larguraPapelMm, logo is null ? null : (double)logo.Width / logo.Height, fontes, imprimivel);

        static int Centesimos(double mm) => (int)Math.Ceiling(mm / 25.4 * 100);
        if (a4)
        {
            if (pd.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4) is { } papelA4)
                pd.DefaultPageSettings.PaperSize = papelA4;
        }
        else
            // Rolo: uma única «página» com a largura do papel e a altura do conteúdo.
            pd.DefaultPageSettings.PaperSize = new PaperSize("LAMGest talão", Centesimos(imprimivel is null ? paginas[0].Largura : larguraPapelMm), Centesimos(paginas[0].Altura));
        pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

        var proxima = 0;
        pd.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            g.PageUnit = GraphicsUnit.Millimeter;
            // O GDI desenha a partir da área imprimível. A4 e etiquetas: desloca para que (0, 0) seja o canto do papel, como no PDF;
            // talões: o desenho já foi feito para a área imprimível e começa nela.
            if (imprimivel is null)
                g.TranslateTransform(-e.PageSettings.HardMarginX * 0.254f, -e.PageSettings.HardMarginY * 0.254f);
            else if (deslocamento > 0)
                g.TranslateTransform((float)deslocamento, 0);
            Desenhar(g, paginas[proxima], fontes, logo);
            proxima++;
            e.HasMorePages = proxima < paginas.Count;
        };
        pd.Print();

        // Depois do talão: abrir a gaveta, apitar e/ou cortar o papel (comandos ESC/POS directos, não passam pelo desenho).
        if (ficheiro is null && (documento.Cortar || documento.AbrirGaveta || documento.Bip is not null))
            EnviarComandos(nomeWindows, documento.Titulo + " (comandos)",
                [.. documento.AbrirGaveta ? AbrirGavetaEscPos : [], .. documento.Bip?.Comandos() ?? [], .. documento.Cortar ? CortarEscPos : []]);
    }

    /// <summary>ESC p 0 25 250: impulso no pino 2 do conector da gaveta (o padrão das gavetas ligadas à impressora).</summary>
    public static readonly byte[] AbrirGavetaEscPos = EscPos.AbrirGaveta;

    /// <summary>Avança o papel até à lâmina e corta (GS V 66 n: corte com avanço, aceite pelas térmicas compatíveis Epson).</summary>
    public static readonly byte[] CortarEscPos = EscPos.Cortar;

    /// <summary>
    /// Talão em ESC/POS directo (imagem ou texto), enviado em bruto: funciona com o driver «Generic / Text Only».
    /// Com <paramref name="ficheiro"/> grava os bytes nesse ficheiro (diagnóstico).
    /// </summary>
    private static void EnviarEscPos(string nomeWindows, int larguraPapelMm, DocumentoImpressao documento, Image? logo, string? ficheiro)
    {
        var bytes = documento.Envio == EnvioTalao.EscPosTexto
            ? EscPos.TalaoTexto(documento, larguraPapelMm, logo is null ? null : (double)logo.Width / logo.Height,
                logo is null ? null : (l, a) => RasterDe(logo, l, a))
            : EscPos.TalaoImagem(documento, ImagemTalao(documento, larguraPapelMm, logo));
        if (ficheiro is not null)
            File.WriteAllBytes(ficheiro, bytes);
        else
            EnviarComandos(nomeWindows, documento.Titulo, bytes);
    }

    /// <summary>O talão desenhado como na impressão pelo driver, na largura das colunas (8 pontos por mm), a preto e branco.</summary>
    public static Raster ImagemTalao(DocumentoImpressao documento, int larguraPapelMm, Image? logo)
    {
        var colunas = EscPos.Colunas(documento, larguraPapelMm);
        using var fontes = new Fontes(larguraPapelMm);
        var pagina = Disposicao.Dispor(documento, larguraPapelMm, logo is null ? null : (double)logo.Width / logo.Height, fontes,
            EscPos.LarguraImpressa(colunas))[0];
        var ppp = (float)(EscPos.PontosPorMm * 25.4);
        using var imagem = new Bitmap((int)Math.Round(EscPos.LarguraImpressa(colunas) * EscPos.PontosPorMm),
            Math.Max(1, (int)Math.Ceiling(pagina.Altura * EscPos.PontosPorMm)), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        imagem.SetResolution(ppp, ppp);
        using (var g = Graphics.FromImage(imagem))
        {
            g.Clear(Color.White);
            g.PageUnit = GraphicsUnit.Millimeter;
            // Texto sem tons de cinzento: a preto e branco fica nítido; o logótipo é que leva pontilhado.
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            Desenhar(g, pagina, fontes, logo);
        }
        return PretoEBranco(imagem);
    }

    /// <summary>Logótipo no tamanho pedido (pontos), a preto e branco.</summary>
    private static Raster RasterDe(Image logo, int largura, int altura)
    {
        using var imagem = new Bitmap(Math.Max(1, largura), Math.Max(1, altura), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(imagem))
        {
            g.Clear(Color.White);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(logo, 0, 0, imagem.Width, imagem.Height);
        }
        return PretoEBranco(imagem);
    }

    /// <summary>
    /// Passa a preto e branco com pontilhado (Floyd–Steinberg): o preto e o branco puros ficam iguais, os cinzentos (logótipo)
    /// viram pontos. Transparência conta como branco (o bitmap foi limpo a branco antes de desenhar).
    /// </summary>
    private static Raster PretoEBranco(Bitmap imagem)
    {
        int l = imagem.Width, a = imagem.Height;
        var dados = imagem.LockBits(new Rectangle(0, 0, l, a), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        var bytes = new byte[dados.Stride * a];
        try
        {
            System.Runtime.InteropServices.Marshal.Copy(dados.Scan0, bytes, 0, bytes.Length);
        }
        finally
        {
            imagem.UnlockBits(dados);
        }
        var cinza = new float[l * a];
        for (var y = 0; y < a; y++)
            for (var x = 0; x < l; x++)
            {
                var i = y * dados.Stride + x * 3;
                cinza[y * l + x] = 0.114f * bytes[i] + 0.587f * bytes[i + 1] + 0.299f * bytes[i + 2];
            }
        var raster = new Raster(l, a);
        for (var y = 0; y < a; y++)
            for (var x = 0; x < l; x++)
            {
                var antigo = cinza[y * l + x];
                var preto = antigo < 128;
                raster[x, y] = preto;
                var erro = antigo - (preto ? 0 : 255);
                if (erro == 0) continue;
                if (x + 1 < l) cinza[y * l + x + 1] += erro * 7 / 16;
                if (y + 1 < a)
                {
                    if (x > 0) cinza[(y + 1) * l + x - 1] += erro * 3 / 16;
                    cinza[(y + 1) * l + x] += erro * 5 / 16;
                    if (x + 1 < l) cinza[(y + 1) * l + x + 1] += erro * 1 / 16;
                }
            }
        return raster;
    }

    /// <summary>Envia bytes tal e qual para a impressora (trabalho RAW no spooler do Windows).</summary>
    public static void EnviarComandos(string nomeWindows, string titulo, byte[] comandos)
    {
        if (comandos.Length == 0)
            return;
        if (!Spooler.OpenPrinter(nomeWindows, out var impressora, IntPtr.Zero))
            throw new InvalidOperationException($"A impressora «{nomeWindows}» não está disponível neste servidor.");
        try
        {
            var doc = new Spooler.DocInfo { NomeDocumento = titulo, Tipo = "RAW" };
            if (Spooler.StartDocPrinter(impressora, 1, doc) == 0)
                throw new InvalidOperationException($"A impressora «{nomeWindows}» recusou o comando.");
            try
            {
                Spooler.StartPagePrinter(impressora);
                var memoria = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(comandos.Length);
                try
                {
                    System.Runtime.InteropServices.Marshal.Copy(comandos, 0, memoria, comandos.Length);
                    if (!Spooler.WritePrinter(impressora, memoria, comandos.Length, out _))
                        throw new InvalidOperationException($"Não foi possível enviar o comando para a impressora «{nomeWindows}».");
                }
                finally
                {
                    System.Runtime.InteropServices.Marshal.FreeCoTaskMem(memoria);
                }
                Spooler.EndPagePrinter(impressora);
            }
            finally
            {
                Spooler.EndDocPrinter(impressora);
            }
        }
        finally
        {
            Spooler.ClosePrinter(impressora);
        }
    }

    private static class Spooler
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public sealed class DocInfo
        {
            public string? NomeDocumento;
            public string? Ficheiro;
            public string? Tipo;
        }

        [System.Runtime.InteropServices.DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern bool OpenPrinter(string nome, out IntPtr impressora, IntPtr predefinicoes);

        [System.Runtime.InteropServices.DllImport("winspool.drv", SetLastError = true)]
        public static extern bool ClosePrinter(IntPtr impressora);

        [System.Runtime.InteropServices.DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern int StartDocPrinter(IntPtr impressora, int nivel, [System.Runtime.InteropServices.In] DocInfo doc);

        [System.Runtime.InteropServices.DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndDocPrinter(IntPtr impressora);

        [System.Runtime.InteropServices.DllImport("winspool.drv", SetLastError = true)]
        public static extern bool StartPagePrinter(IntPtr impressora);

        [System.Runtime.InteropServices.DllImport("winspool.drv", SetLastError = true)]
        public static extern bool EndPagePrinter(IntPtr impressora);

        [System.Runtime.InteropServices.DllImport("winspool.drv", SetLastError = true)]
        public static extern bool WritePrinter(IntPtr impressora, IntPtr bytes, int quantos, out int escritos);
    }

    /// <summary>
    /// Primeira página do documento em PNG, à resolução de uma impressora térmica (203 ppp), com o mesmo desenho da impressão:
    /// pré-visualização das etiquetas nas Configurações.
    /// </summary>
    public static byte[] Png(DocumentoImpressao documento, int larguraPapelMm, double pontosPorPolegada = 203, byte[]? logotipo = null)
    {
        using var fontes = new Fontes(larguraPapelMm);
        using var logo = CarregarLogotipo(logotipo);
        var pagina = Disposicao.Dispor(documento, larguraPapelMm, logo is null ? null : (double)logo.Width / logo.Height, fontes)[0];
        var escala = pontosPorPolegada / 25.4;
        using var imagem = new Bitmap(Math.Max(1, (int)Math.Ceiling(pagina.Largura * escala)), Math.Max(1, (int)Math.Ceiling(pagina.Altura * escala)));
        imagem.SetResolution((float)pontosPorPolegada, (float)pontosPorPolegada);
        using (var g = Graphics.FromImage(imagem))
        {
            g.Clear(Color.White);
            g.PageUnit = GraphicsUnit.Millimeter;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Desenhar(g, pagina, fontes, logo);
        }
        using var saida = new MemoryStream();
        imagem.Save(saida, System.Drawing.Imaging.ImageFormat.Png);
        return saida.ToArray();
    }

    private static void Desenhar(Graphics g, PaginaDisposta pagina, Fontes fontes, Image? logo)
    {
        static Color C((int R, int G, int B) c) => Color.FromArgb(c.R, c.G, c.B);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        {
            foreach (var op in pagina.Operacoes)
            {
                switch (op)
                {
                    case OpFundo f:
                        using (var fundo = new SolidBrush(C(Paleta.Fundo(f.Tipo))))
                            g.FillRectangle(fundo, (float)f.X, (float)f.Y, (float)f.Largura, (float)f.Altura);
                        break;
                    case OpCaixa q:
                        using (var contorno = new Pen(C(q.Forte ? Paleta.Forte : q.Alerta ? Paleta.CaixaAlerta : Paleta.Clara), q.Forte ? 0.5f : 0.25f))
                            g.DrawRectangle(contorno, (float)q.X, (float)q.Y, (float)q.Largura, (float)q.Altura);
                        break;
                    case OpLinha l:
                        using (var caneta = new Pen(l.Forte ? C(Paleta.Forte) : l.Clara ? C(Paleta.Clara) : Color.Black, l.Forte ? 0.5f : l.Clara ? 0.15f : 0.25f))
                        {
                            if (l.Tracejada) caneta.DashStyle = DashStyle.Dash;
                            g.DrawLine(caneta, (float)l.X1, (float)l.Y, (float)l.X2, (float)l.Y);
                        }
                        break;
                    case OpLogotipo i when logo is not null:
                        g.DrawImage(logo, (float)i.X, (float)i.Y, (float)i.Largura, (float)i.Altura);
                        break;
                    case OpMatriz q:
                        var suave = g.SmoothingMode;
                        g.SmoothingMode = SmoothingMode.None;
                        for (var linha = 0; linha < q.Modulos.Count; linha++)
                            for (var col = 0; col < q.Modulos[linha].Count; col++)
                                if (q.Modulos[linha][col])
                                    g.FillRectangle(Brushes.Black, (float)(q.X + col * q.LadoModulo), (float)(q.Y + linha * q.LadoModulo), (float)q.LadoModulo, (float)q.LadoModulo);
                        g.SmoothingMode = suave;
                        break;
                    case OpBarras b:
                        // Barras sem suavização: cada módulo com as arestas nítidas que o leitor precisa.
                        var antes = g.SmoothingMode;
                        g.SmoothingMode = SmoothingMode.None;
                        for (var i = 0; i < b.Modulos.Count;)
                        {
                            if (!b.Modulos[i]) { i++; continue; }
                            var inicio = i;
                            while (i < b.Modulos.Count && b.Modulos[i]) i++;
                            g.FillRectangle(Brushes.Black, (float)(b.X + inicio * b.LarguraModulo), (float)b.Y, (float)((i - inicio) * b.LarguraModulo), (float)b.Altura);
                        }
                        g.SmoothingMode = antes;
                        break;
                    case OpTexto t:
                        var fonte = fontes.Fonte(t.Estilo);
                        var formato = new StringFormat(StringFormat.GenericTypographic)
                        {
                            Alignment = t.Alinhamento switch { Alinhamento.Centro => StringAlignment.Center, Alinhamento.Direita => StringAlignment.Far, _ => StringAlignment.Near },
                            FormatFlags = StringFormatFlags.NoWrap,
                        };
                        using (var tinta = new SolidBrush(C(Paleta.Texto(t.CorFinal))))
                            g.DrawString(t.Texto, fonte, tinta,
                                new RectangleF((float)t.X, (float)t.Y, (float)t.Largura, fonte.GetHeight(g) + 0.5f), formato);
                        break;
                }
            }
        }
    }
}
