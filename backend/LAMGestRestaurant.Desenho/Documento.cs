namespace LAMGestRestaurant.Application.Impressao;

public enum Alinhamento { Esquerda, Centro, Direita }

/// <summary>
/// Linha de um documento a imprimir. <see cref="Direita"/> é texto alinhado à direita na mesma linha (ex.: valores).
/// Com <see cref="Celulas"/> é uma linha de tabela: a 1.ª célula é a descrição (à esquerda) e as restantes são valores (à direita).
/// Em A4 as células ficam em colunas; nos talões a descrição ocupa uma linha e os valores vão em colunas por baixo.
/// Linhas de tabela seguidas formam uma tabela (as colunas alinham entre si). <see cref="Cabecalho"/> marca os títulos das colunas.
/// </summary>
public sealed record LinhaImpressao(
    string Texto,
    string? Direita = null,
    Alinhamento Alinhamento = Alinhamento.Esquerda,
    bool Negrito = false,
    bool Grande = false,
    bool Separador = false,
    IReadOnlyList<string>? Celulas = null,
    bool Cabecalho = false,
    /// <summary>Em A4, começa uma página nova antes desta linha (nos talões não tem efeito).</summary>
    bool QuebraPagina = false,
    /// <summary>Só nos talões de 58 e 80 mm (em A4 não sai): ex.: a linha do provedor do sistema.</summary>
    bool SoTalao = false,
    /// <summary>Faixa no topo de uma grelha: título (<see cref="Texto"/>) e resumo (<see cref="Direita"/>). Em A4 é uma faixa escura; nos talões, negrito sublinhado.</summary>
    bool Faixa = false,
    /// <summary>Linha de tabela a destacar (ex.: abaixo do mínimo): a vermelho em A4; nos talões, negrito com «(!)».</summary>
    bool Alerta = false,
    /// <summary>Linha de tabela com o total da grelha (fundo e traço por cima em A4).</summary>
    bool Subtotal = false,
    /// <summary>Linhas de tabela: quantas células iniciais são texto (à esquerda); as restantes são valores (à direita).</summary>
    int ColunasTexto = 1,
    /// <summary>Quadro de resumo (<see cref="Texto"/> = rótulo, <see cref="Direita"/> = valor). Seguidos ficam lado a lado em A4; nos talões são linhas.</summary>
    bool Cartao = false,
    /// <summary>Título do relatório (<see cref="Direita"/> = período). Em A4 à esquerda com o período à direita; nos talões centrados em duas linhas.</summary>
    bool Titulo = false,
    /// <summary>Total do documento: em A4 num quadro com o valor em destaque.</summary>
    bool Total = false,
    /// <summary>Só em A4 (nos talões não sai): ex.: a legenda das cores.</summary>
    bool SoA4 = false,
    /// <summary>Campo a preencher à mão: o rótulo (<see cref="Texto"/>, pode ser vazio) e uma linha à frente até à margem direita.</summary>
    bool Campo = false)
{
    public static LinhaImpressao Traco { get; } = new("", Separador: true);

    public static LinhaImpressao Tabela(IReadOnlyList<string> celulas, bool cabecalho = false, bool negrito = false, bool alerta = false,
        bool subtotal = false, int colunasTexto = 1) =>
        new(celulas[0], Celulas: celulas, Negrito: negrito || cabecalho || alerta || subtotal, Cabecalho: cabecalho, Alerta: alerta, Subtotal: subtotal,
            ColunasTexto: Math.Clamp(colunasTexto, 1, celulas.Count));

    public static LinhaImpressao NovaFaixa(string titulo, string? resumo = null) => new(titulo, resumo, Negrito: true, Faixa: true);

    public static LinhaImpressao NovoCartao(string rotulo, string valor, bool alerta = false) => new(rotulo, valor, Negrito: alerta, Cartao: true, Alerta: alerta);
}

/// <summary>
/// Documento independente da impressora: o dispositivo decide a disposição conforme a largura do papel.
/// <see cref="Cabecalho"/>: identificação do estabelecimento (nome, endereço, contactos, NUIT). Em A4 fica à direita do logótipo;
/// nos talões fica centrada por baixo dele. O logótipo carregado nas configurações sai em todos os documentos e papéis.
/// <see cref="Cortar"/>: cortar o papel no fim (comando ESC/POS das térmicas). <see cref="AbrirGaveta"/>: abrir a gaveta do dinheiro ligada à impressora.
/// Sem linhas nem etiquetas só se envia o comando (ex.: abrir a gaveta).
/// </summary>
/// <see cref="Qr"/>: QR codes de pagamento (M-Pesa, e-Mola) no rodapé, antes das linhas finais só de talão (provedor do sistema).
/// <see cref="Bip"/>: apitar depois de imprimir (talões de pedido na cozinha/bar), ou null.
/// <see cref="LadoQr"/>: lado de cada QR nos talões de 58/80 mm, em mm (Configurações → Documentos e POS); null = o padrão.
/// <see cref="MargemEsquerdaMm"/>/<see cref="MargemDireitaMm"/>: margens afinadas na impressora (mm); null = as do sistema.
/// Nos talões contam a partir da área que a impressora imprime; no A4, a partir da borda da folha.
/// <see cref="Envio"/>: talões de 58/80 mm pelo driver do Windows (padrão) ou em ESC/POS directo (imagem ou texto), para impressoras
/// que só funcionam com o driver «Generic / Text Only». <see cref="Colunas"/>: caracteres por linha no ESC/POS directo (null = o padrão do papel).
public sealed record DocumentoImpressao(string Titulo, IReadOnlyList<LinhaImpressao> Linhas, IReadOnlyList<LinhaImpressao>? Cabecalho = null,
    IReadOnlyList<EtiquetaImpressao>? Etiquetas = null, FormatoEtiqueta? Formato = null, bool Cortar = false, bool AbrirGaveta = false,
    IReadOnlyList<QrPagamento>? Qr = null, double? LadoQr = null, SinalBip? Bip = null, double? MargemEsquerdaMm = null, double? MargemDireitaMm = null,
    EnvioTalao Envio = EnvioTalao.Driver, int? Colunas = null)
{
    /// <summary>Lado dos QR de pagamento nos talões: por omissão e limites (mm).</summary>
    public const double LadoQrPadrao = 22, LadoQrMinimo = 15, LadoQrMaximo = 32;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool SoComandos => Linhas.Count == 0 && Etiquetas is null && Cabecalho is null;

    /// <summary>Onde entram os QR codes: antes das linhas finais só de talão (o provedor do sistema), ou no fim.</summary>
    public static int PosicaoRodape(IReadOnlyList<LinhaImpressao> linhas)
    {
        var i = linhas.Count;
        while (i > 0 && linhas[i - 1].SoTalao) i--;
        return i;
    }
}

/// <summary>QR code de pagamento: <see cref="Nome"/> (ex.: M-Pesa), o conteúdo lido da foto do QR e uma legenda opcional (número, titular).</summary>
public sealed record QrPagamento(string Nome, string Conteudo, string? Legenda = null);

/// <summary>Tamanho de cada etiqueta, em mm (uma etiqueta por página do rolo).</summary>
public sealed record FormatoEtiqueta(double LarguraMm, double AlturaMm);

/// <summary>Uma etiqueta: linhas de texto (centradas) e, opcionalmente, o código de barras em baixo com o número legível.</summary>
/// <summary>Com <see cref="QrCode"/>, o QR code fica à esquerda e o texto e o código de barras à direita.</summary>
public sealed record EtiquetaImpressao(IReadOnlyList<LinhaImpressao> Linhas, string? CodigoBarras = null, string? QrCode = null);

/// <summary>
/// Como o talão chega à impressora. Driver: desenhado pelo driver do Windows. EscPosImagem: o mesmo desenho, enviado como imagem
/// ESC/POS (GS v 0) em bruto. EscPosTexto: texto em colunas fixas com os comandos da impressora (negrito, letra grande, corte).
/// </summary>
public enum EnvioTalao { Driver, EscPosImagem, EscPosTexto }

/// <summary>Como apita a impressora: buzzer interno (ESC B), campainha na ficha da gaveta (ESC p) ou Star (BEL).</summary>
public enum ModoBip { Interno, Gaveta, Star }

/// <summary>Bip depois do documento: <see cref="Vezes"/> de 1 a 9.</summary>
public sealed record SinalBip(ModoBip Modo, int Vezes)
{
    /// <summary>Comandos ESC/POS do bip (enviados tal e qual, como o corte e a gaveta).</summary>
    public byte[] Comandos()
    {
        var n = (byte)Math.Clamp(Vezes, 1, 9);
        return Modo switch
        {
            // ESC B n t: n bips de t × 50 ms.
            ModoBip.Interno => [0x1B, 0x42, n, 0x03],
            // ESC p 0 t1 t2: impulso de 100 ms no pino 2 e 200 ms de pausa, uma vez por bip.
            ModoBip.Gaveta => [.. Enumerable.Repeat<byte[]>([0x1B, 0x70, 0x00, 0x32, 0x64], n).SelectMany(b => b)],
            // BEL: um toque por byte.
            _ => [.. Enumerable.Repeat((byte)0x07, n)],
        };
    }
}
