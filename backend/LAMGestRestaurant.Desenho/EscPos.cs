using System.Text;
using LAMGestRestaurant.Application.Impressao;

namespace LAMGestRestaurant.Infrastructure.Impressao;

/// <summary>Imagem a preto e branco em pontos da impressora (true = ponto preto).</summary>
public sealed class Raster(int largura, int altura)
{
    public int Largura { get; } = Math.Max(1, largura);
    public int Altura { get; } = Math.Max(1, altura);
    private readonly bool[] pontos = new bool[Math.Max(1, largura) * Math.Max(1, altura)];

    public bool this[int x, int y]
    {
        get => x >= 0 && y >= 0 && x < Largura && y < Altura && pontos[y * Largura + x];
        set { if (x >= 0 && y >= 0 && x < Largura && y < Altura) pontos[y * Largura + x] = value; }
    }

    /// <summary>Copia outra imagem para a posição (x, y), cortando o que sair.</summary>
    public void Colar(Raster outra, int x, int y)
    {
        for (var j = 0; j < outra.Altura; j++)
            for (var i = 0; i < outra.Largura; i++)
                if (outra[i, j]) this[x + i, y + j] = true;
    }
}

/// <summary>
/// Talões de 58/80 mm em ESC/POS directo (trabalho RAW no spooler), para as impressoras que só funcionam com o driver
/// «Generic / Text Only» ou em que o driver desenha mal. Duas formas:
/// imagem — o mesmo desenho da impressão pelo driver, enviado como imagem (GS v 0);
/// texto — a mesma disposição (<see cref="Disposicao"/>) medida em caracteres de largura fixa (fonte A: 12 pontos = 1,5 mm),
/// com negrito (ESC E), letra grande (GS ! dupla largura e altura), página de código PC850 (acentos do Português);
/// o logótipo e os QR de pagamento saem como imagem.
/// </summary>
public static class EscPos
{
    /// <summary>203 ppp: 8 pontos por milímetro.</summary>
    public const double PontosPorMm = 8;
    /// <summary>Largura de um carácter da fonte A (12 pontos).</summary>
    public const double LarguraCaracter = 1.5;
    /// <summary>Altura de uma linha de texto com o espaçamento padrão (1/6 de polegada).</summary>
    public const double AlturaLinha = 4.23;
    public const int ColunasMinimo = 24, ColunasMaximo = 64;
    /// <summary>Linhas por comando de imagem: as impressoras mais simples têm memória curta.</summary>
    private const int LinhasPorBanda = 240;

    public static readonly byte[] Iniciar = [0x1B, 0x40];
    /// <summary>ESC t 2: página de código PC850 (tem ã, õ, ç, á, é, ê, «, », º...).</summary>
    public static readonly byte[] PaginaCodigo850 = [0x1B, 0x74, 0x02];
    /// <summary>ESC p 0 25 250: impulso no pino 2 do conector da gaveta (o padrão das gavetas ligadas à impressora).</summary>
    public static readonly byte[] AbrirGaveta = [0x1B, 0x70, 0x00, 0x19, 0xFA];
    /// <summary>Avança o papel até à lâmina e corta (GS V 66 n: corte com avanço, aceite pelas térmicas compatíveis Epson).</summary>
    public static readonly byte[] Cortar = [0x1B, 0x64, 0x04, 0x1D, 0x56, 0x42, 0x00];
    /// <summary>Sem corte: avança 4 linhas, para o fim do talão passar a lâmina de rasgar.</summary>
    private static readonly byte[] Avancar = [0x1B, 0x64, 0x04];

    /// <summary>Caracteres por linha por omissão: 32 no rolo de 58 mm (48 mm impressos), 48 no de 80 mm (72 mm).</summary>
    public static int ColunasPadrao(int larguraPapelMm) => larguraPapelMm <= Disposicao.Largura58 ? 32 : 48;

    public static int Colunas(DocumentoImpressao documento, int larguraPapelMm) =>
        Math.Clamp(documento.Colunas ?? ColunasPadrao(larguraPapelMm), ColunasMinimo, ColunasMaximo);

    /// <summary>Largura impressa (mm) com estes caracteres por linha.</summary>
    public static double LarguraImpressa(int colunas) => colunas * LarguraCaracter;

    /// <summary>Usa ESC/POS directo? Só talões (58/80 mm) com conteúdo; A4 e etiquetas vão sempre pelo driver.</summary>
    public static bool Directo(DocumentoImpressao documento, int larguraPapelMm) =>
        documento.Envio != EnvioTalao.Driver && larguraPapelMm < Disposicao.LarguraA4 && documento.Etiquetas is null && !documento.SoComandos;

    /// <summary>Depois do talão: gaveta, bip e corte (ou avanço do papel).</summary>
    public static byte[] Fim(DocumentoImpressao documento) =>
        [.. documento.AbrirGaveta ? AbrirGaveta : [], .. documento.Bip?.Comandos() ?? [], .. documento.Cortar ? Cortar : Avancar];

    /// <summary>GS v 0: imagem em bandas de até 240 linhas, 1 bit por ponto (o bit mais alto é o ponto da esquerda).</summary>
    public static byte[] Imagem(Raster imagem)
    {
        var porLinha = (imagem.Largura + 7) / 8;
        var saida = new List<byte>();
        for (var inicio = 0; inicio < imagem.Altura; inicio += LinhasPorBanda)
        {
            var linhas = Math.Min(LinhasPorBanda, imagem.Altura - inicio);
            saida.AddRange([0x1D, 0x76, 0x30, 0x00, (byte)(porLinha & 0xFF), (byte)(porLinha >> 8), (byte)(linhas & 0xFF), (byte)(linhas >> 8)]);
            for (var y = inicio; y < inicio + linhas; y++)
                for (var b = 0; b < porLinha; b++)
                {
                    byte valor = 0;
                    for (var k = 0; k < 8; k++)
                        if (imagem[b * 8 + k, y]) valor |= (byte)(0x80 >> k);
                    saida.Add(valor);
                }
        }
        return [.. saida];
    }

    /// <summary>Talão completo em imagem: iniciar, imagem, gaveta/bip/corte.</summary>
    public static byte[] TalaoImagem(DocumentoImpressao documento, Raster imagem) => [.. Iniciar, .. Imagem(imagem), .. Fim(documento)];

    /// <summary>Medição em caracteres de largura fixa (a letra grande ocupa dois).</summary>
    private sealed class MedidorFixo : IMedidorTexto
    {
        public double Largura(string texto, EstiloTexto estilo) => texto.Length * LarguraCaracter * (estilo == EstiloTexto.Grande ? 2 : 1);
        public double Altura(EstiloTexto estilo) => estilo == EstiloTexto.Grande ? 2 * AlturaLinha : AlturaLinha;
    }

    /// <summary>
    /// Talão em texto ESC/POS. <paramref name="proporcaoLogotipo"/> e <paramref name="logotipo"/> (largura e altura em pontos → imagem):
    /// o logótipo, se houver; sem eles o talão sai sem logótipo.
    /// </summary>
    public static byte[] TalaoTexto(DocumentoImpressao documento, int larguraPapelMm, double? proporcaoLogotipo = null, Func<int, int, Raster?>? logotipo = null)
    {
        var colunas = Colunas(documento, larguraPapelMm);
        var origem = Disposicao.MargemImpressora;
        // A grelha de caracteres começa na margem mínima da disposição: sem margens afinadas, a largura útil é exactamente a das colunas.
        var pagina = Disposicao.Dispor(documento, larguraPapelMm, logotipo is null ? null : proporcaoLogotipo, new MedidorFixo(),
            LarguraImpressa(colunas) + 2 * origem)[0];

        var saida = new List<byte>();
        saida.AddRange(Iniciar);
        saida.AddRange(PaginaCodigo850);
        var linha = new List<OpTexto>();
        var imagens = new List<Operacao>();
        double yLinha = 0, yImagens = 0;

        void FecharLinha()
        {
            if (linha.Count > 0) saida.AddRange(LinhaTexto(linha, colunas, origem));
            linha.Clear();
        }
        void FecharImagens()
        {
            if (imagens.Count > 0) saida.AddRange(Imagem(Banda(imagens, colunas, origem, logotipo)));
            imagens.Clear();
        }

        foreach (var op in pagina.Operacoes.OrderBy(Topo))
        {
            switch (op)
            {
                case OpTexto t:
                    FecharImagens();
                    if (linha.Count > 0 && Math.Abs(t.Y - yLinha) >= AlturaLinha / 2)
                        FecharLinha();
                    if (linha.Count == 0) yLinha = t.Y;
                    linha.Add(t);
                    break;
                case OpLinha l:
                    FecharLinha();
                    FecharImagens();
                    saida.AddRange(Traco(l, colunas, origem));
                    break;
                case OpLogotipo or OpMatriz:
                    FecharLinha();
                    if (imagens.Count > 0 && Math.Abs(Topo(op) - yImagens) > 1)
                        FecharImagens();
                    if (imagens.Count == 0) yImagens = Topo(op);
                    imagens.Add(op);
                    break;
            }
        }
        FecharLinha();
        FecharImagens();
        saida.AddRange(Fim(documento));
        return [.. saida];
    }

    private static double Topo(Operacao op) => op switch
    {
        OpTexto t => t.Y,
        OpLinha l => l.Y,
        OpLogotipo i => i.Y,
        OpMatriz q => q.Y,
        OpFundo f => f.Y,
        OpCaixa c => c.Y,
        OpBarras b => b.Y,
        _ => 0,
    };

    private static int Coluna(double x, double origem) => (int)Math.Round((x - origem) / LarguraCaracter);

    /// <summary>Traço: «-» (tracejado ou fino) ou «=» (forte), da coluna inicial à final.</summary>
    private static byte[] Traco(OpLinha l, int colunas, double origem)
    {
        var inicio = Math.Clamp(Coluna(l.X1, origem), 0, colunas);
        var fim = Math.Clamp(Coluna(l.X2, origem), inicio, colunas);
        return [.. Codificar(new string(' ', inicio) + new string(l.Forte ? '=' : '-', fim - inicio)), 0x0A];
    }

    /// <summary>Uma linha de texto: cada carácter na sua coluna, com negrito e letra grande ligados e desligados onde mudam.</summary>
    private static byte[] LinhaTexto(IReadOnlyList<OpTexto> textos, int colunas, double origem)
    {
        var letras = new char[colunas];
        var negrito = new bool[colunas];
        var grande = new bool[colunas];
        var continua = new bool[colunas];
        Array.Fill(letras, ' ');
        foreach (var t in textos)
        {
            var fator = t.Estilo == EstiloTexto.Grande ? 2 : 1;
            var texto = Normalizar(t.Texto);
            var inicioCaixa = Math.Max(0, Coluna(t.X, origem));
            var largura = Math.Min(colunas - inicioCaixa, (int)Math.Floor(t.Largura / LarguraCaracter + 0.01));
            if (largura <= 0) continue;
            if (texto.Length * fator > largura)
                texto = texto[..(largura / fator)];
            var ocupa = texto.Length * fator;
            var inicio = inicioCaixa + t.Alinhamento switch
            {
                Alinhamento.Centro => (largura - ocupa) / 2,
                Alinhamento.Direita => largura - ocupa,
                _ => 0,
            };
            for (var k = 0; k < texto.Length; k++)
            {
                var p = inicio + k * fator;
                if (p < 0 || p + fator > colunas) break;
                letras[p] = texto[k];
                negrito[p] = t.Estilo != EstiloTexto.Normal;
                grande[p] = fator == 2;
                continua[p] = false;
                if (fator == 2) { continua[p + 1] = true; letras[p + 1] = ' '; }
            }
        }

        var fim = colunas;
        while (fim > 0 && letras[fim - 1] == ' ' && !continua[fim - 1]) fim--;
        var saida = new List<byte>();
        bool emNegrito = false, emGrande = false;
        var texto850 = new StringBuilder();
        void Escrever()
        {
            if (texto850.Length == 0) return;
            saida.AddRange(Codificar(texto850.ToString()));
            texto850.Clear();
        }
        for (var p = 0; p < fim; p++)
        {
            if (continua[p]) continue;
            // Nos espaços mantém o negrito como está (não liga e desliga entre palavras).
            var querNegrito = letras[p] == ' ' ? emNegrito && negrito[p] : negrito[p];
            var querGrande = grande[p];
            if (querNegrito != emNegrito)
            {
                Escrever();
                saida.AddRange([0x1B, 0x45, (byte)(querNegrito ? 1 : 0)]);
                emNegrito = querNegrito;
            }
            if (querGrande != emGrande)
            {
                Escrever();
                saida.AddRange([0x1D, 0x21, (byte)(querGrande ? 0x11 : 0x00)]);
                emGrande = querGrande;
            }
            texto850.Append(letras[p]);
        }
        Escrever();
        if (emNegrito) saida.AddRange([0x1B, 0x45, 0x00]);
        if (emGrande) saida.AddRange([0x1D, 0x21, 0x00]);
        saida.Add(0x0A);
        return [.. saida];
    }

    /// <summary>Imagens na mesma altura (logótipo, QR lado a lado) numa só banda com a largura das colunas.</summary>
    private static Raster Banda(IReadOnlyList<Operacao> imagens, int colunas, double origem, Func<int, int, Raster?>? logotipo)
    {
        static int Pontos(double mm) => (int)Math.Round(mm * PontosPorMm);
        var topo = imagens.Min(Topo);
        var fundo = imagens.Max(op => op switch
        {
            OpLogotipo i => i.Y + i.Altura,
            OpMatriz q => q.Y + q.LadoModulo * q.Modulos.Count,
            _ => Topo(op),
        });
        var banda = new Raster((int)Math.Round(LarguraImpressa(colunas) * PontosPorMm), Pontos(fundo - topo) + 1);
        foreach (var op in imagens)
        {
            switch (op)
            {
                case OpLogotipo i when logotipo?.Invoke(Pontos(i.Largura), Pontos(i.Altura)) is { } logo:
                    banda.Colar(logo, Pontos(i.X - origem), Pontos(i.Y - topo));
                    break;
                case OpMatriz q:
                    var lado = Math.Max(1, Pontos(q.LadoModulo));
                    var x0 = Pontos(q.X - origem);
                    var y0 = Pontos(q.Y - topo);
                    for (var l = 0; l < q.Modulos.Count; l++)
                        for (var c = 0; c < q.Modulos[l].Count; c++)
                            if (q.Modulos[l][c])
                                for (var dy = 0; dy < lado; dy++)
                                    for (var dx = 0; dx < lado; dx++)
                                        banda[x0 + c * lado + dx, y0 + l * lado + dy] = true;
                    break;
            }
        }
        return banda;
    }

    /// <summary>Caracteres tipográficos que não existem no PC850 passam aos equivalentes simples (um carácter por um, para não mexer nas colunas).</summary>
    public static string Normalizar(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
            sb.Append(c switch
            {
                '…' => '.',
                '—' or '–' or '‒' or '−' => '-',
                '‘' or '’' or '‚' or '′' => '\'',
                '“' or '”' or '„' or '″' => '"',
                '•' or '●' => '*',
                '€' => 'E',
                ' ' or ' ' or '\t' => ' ',
                _ => c,
            });
        return sb.ToString();
    }

    private static readonly Encoding Pc850 = CodePagesEncodingProvider.Instance.GetEncoding(850, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback)!;

    /// <summary>Texto em PC850 (o que não existe na página de código sai como «?»).</summary>
    public static byte[] Codificar(string texto) => Pc850.GetBytes(Normalizar(texto));
}
