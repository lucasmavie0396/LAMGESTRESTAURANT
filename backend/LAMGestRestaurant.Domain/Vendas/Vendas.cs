using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Clientes;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Pessoal;
using LAMGestRestaurant.Domain.Sala;

namespace LAMGestRestaurant.Domain.Vendas;

public class Pedido : EntidadeAuditavel, IConcorrente
{
    /// <summary>Número sequencial legível (ex.: P2026-000123), atribuído pela série "PED".</summary>
    public string Numero { get; set; } = string.Empty;
    public TipoPedido Tipo { get; set; }
    public EstadoPedido Estado { get; set; } = EstadoPedido.Aberto;
    /// <summary>Só para Take Away / Delivery.</summary>
    public EstadoEntrega? EstadoEntrega { get; set; }

    public int? MesaId { get; set; }
    public Mesa? Mesa { get; set; }
    /// <summary>
    /// Conta dentro da mesa: 0 = a conta da mesa; 1, 2… = contas separadas dela, que ficam na mesa até serem pagas ou passadas
    /// para outra (a mesa só fica livre sem nenhuma conta aberta).
    /// </summary>
    public int ContaMesa { get; set; }
    /// <summary>Zona da mesa, gravada ao abrir e ao transferir (os relatórios por zona não mudam se a mesa mudar de zona).</summary>
    public int? ZonaId { get; set; }
    /// <summary>Tabela de preço com que os itens novos são lançados (da zona da mesa ou «Retalho» no balcão); vazio = preço normal.</summary>
    public int? TabelaPrecoId { get; set; }
    public Catalogo.TabelaPreco? TabelaPreco { get; set; }
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public int? GarcomId { get; set; }
    public Funcionario? Garcom { get; set; }
    /// <summary>
    /// Utilizador responsável pelo pedido (quem o abriu, ou a quem a mesa foi passada). Nas mesas, só ele ou quem tem
    /// pos.mesas-outros vê e lança no pedido.
    /// </summary>
    public int? UtilizadorResponsavelId { get; set; }
    public int? EstafetaId { get; set; }
    public Funcionario? Estafeta { get; set; }
    /// <summary>Sessão de caixa onde o pedido foi pago (preenchida no fecho).</summary>
    public int? SessaoCaixaId { get; set; }
    public SessaoCaixa? SessaoCaixa { get; set; }

    public int NumeroPessoas { get; set; }
    /// <summary>
    /// Nome do cliente escrito no pedido. Delivery: quem recebe (obrigatório; sem ele, o do cliente associado), sai no recibo.
    /// Take Away e Mesa: para identificar a conta (na mesa, pedido ao abrir conforme a configuração pos.nome-cliente-mesa).
    /// </summary>
    public string? NomeEntrega { get; set; }
    public string? ContactoEntrega { get; set; }
    public string? EnderecoEntrega { get; set; }
    public string? Observacoes { get; set; }

    // Totais calculados sempre no servidor a partir dos itens não cancelados.
    public decimal Subtotal { get; set; }
    public decimal Desconto { get; set; }
    public decimal Impostos { get; set; }
    public decimal TaxaEntrega { get; set; }
    public decimal Total { get; set; }
    public decimal TotalPago { get; set; }

    public DateTime? FechadoEmUtc { get; set; }
    public DateTime? CanceladoEmUtc { get; set; }
    public int? CanceladoPorId { get; set; }
    public string? MotivoCancelamento { get; set; }

    /// <summary>Verdadeiro depois de a baixa de stock da venda ter sido feita (garante uma única baixa).</summary>
    public bool StockBaixado { get; set; }

    // Consumo interno (Estado = ConsumoInterno; mantém-se se for anulado depois, para o histórico).
    public TipoConsumoInterno? TipoConsumo { get; set; }
    /// <summary>Funcionário que consumiu (obrigatório na refeição do pessoal).</summary>
    public int? ConsumoFuncionarioId { get; set; }
    public Funcionario? ConsumoFuncionario { get; set; }
    /// <summary>A quem se ofereceu ou quem consumiu, quando não é um funcionário (ex.: cliente, fornecedor, dono).</summary>
    public string? ConsumoBeneficiario { get; set; }
    public string? MotivoConsumo { get; set; }
    /// <summary>Custo no momento do registo: ingredientes pela ficha técnica (custo médio) ou o custo de referência do produto.</summary>
    public decimal? CustoConsumo { get; set; }
    public int? ConsumoRegistadoPorId { get; set; }
    /// <summary>Idempotency-Key da confirmação do consumo interno.</summary>
    public string? ChaveConsumo { get; set; }

    /// <summary>Estorno parcial: pedido pago de onde saíram estes produtos devolvidos (este fica logo «Estornado»).</summary>
    public int? PedidoOrigemId { get; set; }

    /// <summary>Chave enviada pelo cliente no cabeçalho Idempotency-Key ao criar o pedido.</summary>
    public string? IdempotencyKey { get; set; }

    public List<PedidoItem> Itens { get; set; } = [];
    public List<PedidoHistorico> Historico { get; set; } = [];
    public byte[] RowVersion { get; set; } = [];
}

public class PedidoItem : EntidadeAuditavel
{
    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;
    public int ProdutoId { get; set; }
    public Produto Produto { get; set; } = null!;

    // Nome, preço e taxa são copiados no momento da venda para preservar o histórico
    // mesmo que o produto seja alterado depois (redundância intencional).
    public string NomeProduto { get; set; } = string.Empty;
    public decimal PrecoUnitario { get; set; }
    /// <summary>Preço indicado ao lançar (produto de preço livre): não muda com o retalho nem leva promoções.</summary>
    public bool PrecoIndicado { get; set; }
    public decimal TaxaImpostoPercentagem { get; set; }
    /// <summary>Unidade de venda (código, ex.: «un», «kg») no momento da venda: o produto pode mudar de unidade depois.</summary>
    public string Unidade { get; set; } = "un";

    public decimal Quantidade { get; set; }
    /// <summary>Desconto da linha (hoje: o da promoção, recalculado por <see cref="CalculoPedido"/>).</summary>
    public decimal Desconto { get; set; }
    public decimal ValorImposto { get; set; }
    public decimal Total { get; set; }
    public string? Observacoes { get; set; }
    /// <summary>Estorno parcial: linha vendida de que esta é a parte devolvida (os movimentos de stock da venda ficam na original).</summary>
    public int? ItemOrigemId { get; set; }
    public PedidoItem? ItemOrigem { get; set; }

    // Promoção aplicada ao lançar (cópia das regras: a promoção pode mudar depois sem afectar o pedido).
    public int? PromocaoId { get; set; }
    public Promocao? Promocao { get; set; }
    public TipoPromocao? PromocaoTipo { get; set; }
    public decimal? PromocaoValor { get; set; }
    public int? PromocaoLeve { get; set; }
    public int? PromocaoPague { get; set; }

    /// <summary>Nomes dos acompanhamentos escolhidos («Arroz, Salada fria»), copiados no momento da venda.</summary>
    public string? Acompanhamentos { get; set; }
    public List<PedidoItemAcompanhamento> OpcoesAcompanhamento { get; set; } = [];

    public bool EnviaCozinha { get; set; }
    public EstadoItemCozinha EstadoCozinha { get; set; } = EstadoItemCozinha.NaoEnviado;
    public DateTime? EnviadoCozinhaEmUtc { get; set; }
    public DateTime? ProntoEmUtc { get; set; }

    public bool Cancelado { get; set; }
    public DateTime? CanceladoEmUtc { get; set; }
    public int? CanceladoPorId { get; set; }
    public string? MotivoCancelamento { get; set; }
}

/// <summary>Acompanhamento escolhido para um item (não tem preço; gasta o stock dos artigos da opção no fecho).</summary>
public class PedidoItemAcompanhamento : Entidade
{
    public int PedidoItemId { get; set; }
    public PedidoItem PedidoItem { get; set; } = null!;
    public int OpcaoAcompanhamentoId { get; set; }
    public OpcaoAcompanhamento OpcaoAcompanhamento { get; set; } = null!;
    public string Nome { get; set; } = string.Empty;
}

/// <summary>Registo de mudanças de estado do pedido e dos itens (inclui cozinha e transferências).</summary>
public class PedidoHistorico : Entidade
{
    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;
    public int? PedidoItemId { get; set; }
    public string Accao { get; set; } = string.Empty;
    public string? EstadoAnterior { get; set; }
    public string? EstadoNovo { get; set; }
    public string? Detalhes { get; set; }
    public int? UtilizadorId { get; set; }
    public DateTime DataUtc { get; set; }
}

/// <summary>Pedido anotado num tablet sem servidor e já junto a uma conta: a chave única impede que entre duas vezes. Só por inserção.</summary>
public class LancamentoEspera : Entidade
{
    public string Chave { get; set; } = string.Empty;
    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;
    public int? UtilizadorId { get; set; }
    public DateTime DataUtc { get; set; }
}

public class TransferenciaMesa : Entidade
{
    public int PedidoId { get; set; }
    public Pedido Pedido { get; set; } = null!;
    public int MesaOrigemId { get; set; }
    public Mesa MesaOrigem { get; set; } = null!;
    public int MesaDestinoId { get; set; }
    public Mesa MesaDestino { get; set; } = null!;
    public string? Motivo { get; set; }
    public int UtilizadorId { get; set; }
    public DateTime DataUtc { get; set; }
}
