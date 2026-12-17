using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Application.Catalogo;

public record CategoriaDto(
    int Id,
    string Nome,
    string? Descricao,
    int? CategoriaPaiId,
    string? CategoriaPaiNome,
    int? EstacaoPreparacaoId,
    string? EstacaoPreparacaoNome,
    string? Cor,
    int Ordem,
    bool Activo,
    int NumeroProdutosActivos,
    int? ImpressoraId,
    string? ImpressoraNome,
    /// <summary>Só para o stock: não aparece no POS (as subcategorias de uma categoria oculta também não aparecem).</summary>
    bool OcultaNoPos = false,
    /// <summary>Postos onde a categoria aparece no POS (vazio = todos).</summary>
    IReadOnlyList<int>? Postos = null,
    /// <summary>Todos os produtos da categoria (activos e inactivos): ao apagá-la passam para outra.</summary>
    int NumeroProdutos = 0);

public record GuardarCategoria(
    [Required(ErrorMessage = "Indique o nome da categoria.")]
    [StringLength(100, ErrorMessage = "O nome não pode exceder 100 caracteres.")]
    string Nome,
    [StringLength(1000)] string? Descricao,
    int? CategoriaPaiId,
    int? EstacaoPreparacaoId,
    [RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "Cor inválida (use o formato #RRGGBB).")] string? Cor,
    [Range(0, 9999, ErrorMessage = "Ordem inválida.")] int Ordem,
    /// <summary>Impressora dos talões (Bar/Cozinha). Vazio = herda da categoria principal.</summary>
    int? ImpressoraId = null,
    /// <summary>Só para o stock (matérias-primas): não aparece no POS.</summary>
    bool OcultaNoPos = false,
    /// <summary>Postos onde a categoria aparece no POS (vazio = todos). Null na edição mantém os actuais.</summary>
    IReadOnlyList<int>? Postos = null);

/// <summary>Impressoras que podem receber talões (para escolher na categoria e no produto).</summary>
public record ImpressoraTalao(int Id, string Nome, FuncaoImpressora Funcao, bool Activo);

/// <summary>
/// Primeiro stock de um produto de revenda (ex.: cerveja): cria o artigo de stock em unidades com o mesmo código,
/// a ficha técnica 1 produto = 1 unidade e a entrada inicial com o custo indicado.
/// </summary>
public record StockInicialProduto(
    [Range(typeof(decimal), "0", "99999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A quantidade inicial tem de ser zero ou positiva.")] decimal Quantidade,
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O custo unitário tem de ser zero ou positivo.")] decimal CustoUnitario,
    [Range(typeof(decimal), "0", "99999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "O stock mínimo tem de ser zero ou positivo.")] decimal StockMinimo,
    int? ArmazemId);

public record ProdutoDto(
    int Id,
    string Codigo,
    string? CodigoBarras,
    string Nome,
    string? Descricao,
    int CategoriaId,
    string CategoriaNome,
    TipoProduto Tipo,
    decimal PrecoVenda,
    decimal Custo,
    int? TaxaImpostoId,
    string? TaxaImpostoNome,
    decimal? TaxaImpostoPercentagem,
    string? ImagemUrl,
    bool EnviaCozinha,
    bool Disponivel,
    bool Activo,
    byte[] RowVersion,
    int? ImpressoraId,
    string? ImpressoraNome,
    bool ControlaStock,
    /// <summary>Artigo de stock do produto (o da ficha técnica 1:1), se existir.</summary>
    int? ArtigoId,
    int? UnidadeMedidaId = null,
    string Unidade = "un",
    int? ArmazemId = null,
    string? Armazem = null,
    bool PedeQuantidade = false,
    int? CodigoBalanca = null,
    /// <summary>Ao lançar no POS, pede a escolha dos acompanhamentos.</summary>
    bool TemAcompanhamentos = false,
    /// <summary>Preços nas tabelas de preço activas (as que faltam usam o preço normal).</summary>
    IReadOnlyList<PrecoTabelaDto>? Precos = null,
    /// <summary>Ao lançar no POS, pede o preço (preço livre; só com a permissão pos.preco-livre).</summary>
    bool PedePreco = false);

public record GuardarProduto(
    [Required(ErrorMessage = "Indique o código interno.")]
    [StringLength(30, ErrorMessage = "O código não pode exceder 30 caracteres.")]
    [RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "O código só pode ter letras, algarismos e . _ -")]
    string Codigo,
    [StringLength(50, ErrorMessage = "O código de barras não pode exceder 50 caracteres.")]
    [RegularExpression(@"^[0-9A-Za-z-]*$", ErrorMessage = "Código de barras inválido.")]
    string? CodigoBarras,
    [Required(ErrorMessage = "Indique o nome do produto.")]
    [StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")]
    string Nome,
    [StringLength(1000)] string? Descricao,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione a categoria.")] int CategoriaId,
    TipoProduto Tipo,
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "O preço tem de ser zero ou positivo.")] decimal PrecoVenda,
    [Range(typeof(decimal), "0", "999999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "O custo tem de ser zero ou positivo.")] decimal Custo,
    int? TaxaImpostoId,
    [StringLength(500)] string? ImagemUrl,
    bool EnviaCozinha,
    bool Disponivel,
    /// <summary>Obrigatória na edição (concorrência optimista).</summary>
    byte[]? RowVersion,
    /// <summary>Impressora dos talões; vazio = a da categoria.</summary>
    int? ImpressoraId = null,
    /// <summary>Só na criação.</summary>
    StockInicialProduto? StockInicial = null,
    bool ControlaStock = true,
    /// <summary>Vazio = mantém a actual; num produto novo, «un».</summary>
    int? UnidadeMedidaId = null,
    /// <summary>Usado na baixa quando o centro de produção não define armazém.</summary>
    int? ArmazemId = null,
    bool PedeQuantidade = false,
    /// <summary>Código do produto na balança (PLU) das etiquetas com peso ou preço.</summary>
    [Range(1, 999999, ErrorMessage = "O código na balança é um número de 1 a 999999.")] int? CodigoBalanca = null,
    /// <summary>Preços nas tabelas de preço (vazio = preço normal). Null = não mexe nos preços por tabela.</summary>
    IReadOnlyList<PrecoTabelaProduto>? Precos = null,
    /// <summary>Mudança de unidade (edição): quanto vale 1 unidade antiga na nova (ex.: 1 un = 0,25 kg). Só entre tipos diferentes e quando há stock ou fichas a converter.</summary>
    [Range(typeof(decimal), "0.000001", "1000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "A conversão tem de ser um número positivo.")] decimal? FactorUnidade = null,
    /// <summary>Ao lançar no POS, pede o preço (preço livre). O preço da ficha fica como sugestão.</summary>
    bool PedePreco = false);

public record FiltroProdutos(
    string? Pesquisa,
    int? CategoriaId,
    TipoProduto? Tipo,
    bool? Activo,
    bool? Disponivel,
    string? Ordenar,
    bool Descendente = false,
    int Pagina = 1,
    int Tamanho = 25,
    /// <summary>Só os produtos que se vendem no POS (sem os das categorias só de stock).</summary>
    bool Pos = false,
    /// <summary>Com <see cref="Pos"/>: o posto que pede; só os produtos das categorias que aparecem nesse posto.</summary>
    int? TerminalId = null);

public record TaxaImpostoDto(int Id, string Nome, decimal Percentagem, bool Activo);

public record EstacaoPreparacaoDto(int Id, string Nome, bool Activo, int? ArmazemId = null, string? Armazem = null);

public record DefinirArmazemEstacao(int? ArmazemId);
