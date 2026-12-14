using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Domain.Catalogo;

/// <summary>Estação de preparação (ex.: Cozinha quente, Bar, Pastelaria) usada para filtrar o KDS.</summary>
public class EstacaoPreparacao : Entidade, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Armazém de onde sai o stock do que este centro de produção vende (vazio = o armazém do produto).</summary>
    public int? ArmazemId { get; set; }
    public Stock.Armazem? Armazem { get; set; }
    public bool Activo { get; set; } = true;
}

public class Categoria : EntidadeAuditavel, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public int? CategoriaPaiId { get; set; }
    public Categoria? CategoriaPai { get; set; }
    public List<Categoria> Subcategorias { get; set; } = [];
    public int? EstacaoPreparacaoId { get; set; }
    public EstacaoPreparacao? EstacaoPreparacao { get; set; }
    /// <summary>Impressora dos talões dos produtos desta categoria (vazio = a da categoria principal ou as regras automáticas).</summary>
    public int? ImpressoraId { get; set; }
    public Sistema.Impressora? Impressora { get; set; }
    /// <summary>Cor hexadecimal do botão no POS (ex.: #2563EB).</summary>
    public string? Cor { get; set; }
    public int Ordem { get; set; }
    /// <summary>Só para o stock (ex.: matérias-primas): não aparece no POS, nem ela nem as subcategorias e os produtos dela.</summary>
    public bool OcultaNoPos { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>Postos onde a categoria aparece no POS (sem postos = em todos). As subcategorias também respeitam os da categoria principal.</summary>
    public List<CategoriaPosto> Postos { get; set; } = [];
}

/// <summary>Posto (terminal) onde uma categoria aparece no POS.</summary>
public class CategoriaPosto : Entidade
{
    public int CategoriaId { get; set; }
    public int TerminalId { get; set; }
}

/// <summary>Imagem de produto guardada na base (entra nas cópias de segurança; os postos não precisam de internet).</summary>
public class ImagemProduto
{
    public Guid Id { get; set; }
    public string TipoConteudo { get; set; } = "image/jpeg";
    public byte[] Dados { get; set; } = [];
    public int Largura { get; set; }
    public int Altura { get; set; }
    /// <summary>Endereço de onde foi importada (ou «ficheiro»).</summary>
    public string? Origem { get; set; }
    public string? Autor { get; set; }
    public string? Licenca { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public int? CriadoPorId { get; set; }
}

public class TaxaImposto : Entidade, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Percentagem (ex.: 16.0000 para 16%).</summary>
    public decimal Percentagem { get; set; }
    public bool Activo { get; set; } = true;
}

public class Produto : EntidadeAuditavel, IDesactivavel, IConcorrente
{
    public string Codigo { get; set; } = string.Empty;
    public string? CodigoBarras { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public int CategoriaId { get; set; }
    public Categoria Categoria { get; set; } = null!;
    public TipoProduto Tipo { get; set; }
    /// <summary>Preço de venda ao público, com impostos incluídos.</summary>
    public decimal PrecoVenda { get; set; }
    /// <summary>Custo de referência manual; o custo por receita é calculado a partir dos ingredientes.</summary>
    public decimal Custo { get; set; }
    public int? TaxaImpostoId { get; set; }
    public TaxaImposto? TaxaImposto { get; set; }
    public string? ImagemUrl { get; set; }
    /// <summary>Impressora dos talões deste produto; vazio = a da categoria.</summary>
    public int? ImpressoraId { get; set; }
    public Sistema.Impressora? Impressora { get; set; }
    /// <summary>
    /// Controla stock (por omissão): o produto tem um artigo de stock (ficha técnica 1:1, criada automaticamente) ou a sua
    /// ficha técnica de ingredientes, e a venda baixa-o. Falso: a venda não mexe no stock (ex.: serviços, taxas).
    /// </summary>
    public bool ControlaStock { get; set; } = true;
    /// <summary>Unidade em que o produto é vendido (vazio = unidade «un»).</summary>
    public int? UnidadeMedidaId { get; set; }
    public Stock.UnidadeMedida? UnidadeMedida { get; set; }
    /// <summary>Armazém do produto: usado na baixa quando o centro de produção não define armazém (vazio = armazém principal).</summary>
    public int? ArmazemId { get; set; }
    public Stock.Armazem? Armazem { get; set; }
    /// <summary>No POS: pede a quantidade ao lançar, em vez de lançar logo uma unidade.</summary>
    public bool PedeQuantidade { get; set; }
    /// <summary>No POS: pede o preço ao lançar (preço livre); só quem tem a permissão pos.preco-livre o pode indicar.</summary>
    public bool PedePreco { get; set; }
    /// <summary>Código do produto na balança (PLU), lido das etiquetas com peso ou preço. Único quando preenchido.</summary>
    public int? CodigoBalanca { get; set; }
    /// <summary>Se falso, os itens não aparecem no KDS (ex.: bebidas servidas no balcão).</summary>
    public bool EnviaCozinha { get; set; } = true;
    public bool Disponivel { get; set; } = true;
    public bool Activo { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// Tabela de preço (ex.: Esplanada, VIP, Retalho): preços próprios para alguns produtos. Associada a uma zona (as mesas
/// dessa zona vendem com ela) ou escolhida no balcão («Retalho»). Produto sem preço na tabela vende ao preço normal.
/// Não se apaga: desactiva-se (os pedidos guardam a tabela que usaram).
/// </summary>
public class TabelaPreco : Entidade, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>Preço de um produto numa tabela de preço (decimal(18,2)).</summary>
public class PrecoProduto : Entidade
{
    public int TabelaPrecoId { get; set; }
    public TabelaPreco TabelaPreco { get; set; } = null!;
    public int ProdutoId { get; set; }
    public Produto Produto { get; set; } = null!;
    public decimal Preco { get; set; }
}

/// <summary>Tipo de promoção. <see cref="LeveXPagueY"/>: em cada X unidades do produto no pedido, só se pagam Y.</summary>
public enum TipoPromocao { PrecoEspecial, DescontoPercentagem, DescontoValor, LeveXPagueY }

/// <summary>
/// Promoção num intervalo de datas e num horário (pode passar a meia-noite: 22:00 → 02:00), opcionalmente em certos dias da
/// semana, tipos de venda e zonas. Aplica-se sozinha aos produtos (ou categorias) quando são lançados dentro do período. Não
/// se apaga depois de usada: desactiva-se.
/// </summary>
public class Promocao : EntidadeAuditavel, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    public TipoPromocao Tipo { get; set; }
    /// <summary>Preço especial (MT), percentagem (0–100) ou valor do desconto (MT); em «leve X pague Y» não se usa.</summary>
    public decimal Valor { get; set; }
    public int? Leve { get; set; }
    public int? Pague { get; set; }
    public DateOnly DataInicio { get; set; }
    public DateOnly DataFim { get; set; }
    public TimeOnly HoraInicio { get; set; }
    public TimeOnly HoraFim { get; set; }
    /// <summary>Dias da semana (bit 0 = segunda … bit 6 = domingo); 0 = todos.</summary>
    public int DiasSemana { get; set; }
    /// <summary>Tipos de venda (bit 0 = mesa, 1 = balcão, 2 = take away, 3 = delivery); 0 = todos.</summary>
    public int Modos { get; set; }
    public bool Activo { get; set; } = true;
    public List<PromocaoAlvo> Alvos { get; set; } = [];
    public List<PromocaoZona> Zonas { get; set; } = [];
}

/// <summary>Produto ou categoria (com as subcategorias) abrangidos pela promoção.</summary>
public class PromocaoAlvo : Entidade
{
    public int PromocaoId { get; set; }
    public int? ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public int? CategoriaId { get; set; }
    public Categoria? Categoria { get; set; }
}

/// <summary>Zonas onde a promoção vale nas mesas (sem zonas = todas).</summary>
public class PromocaoZona : Entidade
{
    public int PromocaoId { get; set; }
    public int ZonaId { get; set; }
}
