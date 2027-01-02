using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary><see cref="LarguraPapelMm"/>: 58, 80 ou 210 (A4); null = o papel configurado na impressora.</summary>
public record ImprimirRelatorio(TipoDocumentoRelatorio Tipo, DateOnly? Desde, DateOnly? Ate, int? SessaoId, int ImpressoraId,
    int? ClienteId = null, int? LarguraPapelMm = null, int? DiaId = null, int? InventarioId = null, bool ComSaldo = false,
    OrdemFolhaContagem Ordem = OrdemFolhaContagem.Alfabetica, int[]? Categorias = null, bool PaginaPorGrupo = false, bool EsconderZero = false, int? ArmazemId = null, string? Grupos = null)
{
    public OpcoesFolhaContagem Folha => new(Ordem, ComSaldo, Categorias, PaginaPorGrupo, EsconderZero);
}
public record ImpressoraRelatorio(int Id, string Nome, FuncaoImpressora Funcao, int LarguraPapelMm, ModoImpressora Modo);

/// <summary>Fecho a imprimir: a sessão de caixa ou o dia; <see cref="TerminalId"/>: terminal deste posto (fecho do dia).</summary>
public record ImprimirFecho(int? SessaoId, int? DiaId, int? TerminalId);

/// <summary>
/// Resultado da impressão automática do fecho: <see cref="Automatico"/> falso = a opção está desligada; com <see cref="Impressora"/>
/// foi para essa impressora (<see cref="Pdf"/>: em modo PDF); sem impressora, <see cref="Documento"/> para imprimir pelo navegador.
/// </summary>
public record FechoAutomatico(bool Automatico, string? Impressora, bool Pdf, DocumentoImpressao? Documento);

[ApiController]
[Route("api")]
public class RelatoriosController(ServicoRelatorios relatorios, ServicoRelatoriosGestao gestao) : ControllerBase
{
    /// <summary>
    /// Relatório em formato de documento (linhas), para o posto imprimir pelo navegador em 80 mm, 58 mm ou A4.
    /// A permissão depende do tipo (verificada no serviço). Stock e fecho de caixa ignoram o período;
    /// o histórico e o extrato do cliente pedem o cliente.
    /// </summary>
    [HttpGet("relatorios/documento")]
    public Task<DocumentoImpressao> Documento(TipoDocumentoRelatorio tipo, DateOnly? desde, DateOnly? ate, int? sessaoId, int? clienteId, int? diaId, int? inventarioId, int? armazemId, bool comSaldo,
        OrdemFolhaContagem? ordem, [FromQuery] int[]? categorias, bool paginaPorGrupo, bool esconderZero, string? grupos,
        [FromServices] ServicoDocumentosRelatorio documentos, CancellationToken ct) =>
        documentos.GerarAsync(tipo, desde ?? Hoje(), ate ?? desde ?? Hoje(), sessaoId, ct, clienteId, diaId, inventarioId,
            new OpcoesFolhaContagem(ordem ?? OrdemFolhaContagem.Alfabetica, comSaldo, categorias, paginaPorGrupo, esconderZero), armazemId, grupos);

    /// <summary>Imprime o relatório numa impressora do servidor, no papel escolhido (ou no dessa impressora), em segundo plano.</summary>
    [HttpPost("relatorios/documento/imprimir")]
    public async Task<IActionResult> ImprimirDocumento(ImprimirRelatorio dados, [FromServices] ServicoDocumentosRelatorio documentos,
        [FromServices] IAppDbContext db, [FromServices] IFilaImpressao fila, CancellationToken ct)
    {
        if (dados.LarguraPapelMm is int largura && largura is not (Domain.Sistema.Impressora.Largura58 or Domain.Sistema.Impressora.Largura80 or Domain.Sistema.Impressora.LarguraA4))
            throw new RegraNegocioException("Papel inválido: escolha 58 mm, 80 mm ou A4.");
        var impressora = await db.Impressoras.AsNoTracking().FirstOrDefaultAsync(i => i.Id == dados.ImpressoraId && i.Activo, ct)
            ?? throw new RegraNegocioException("Impressora inexistente ou inactiva.");
        var documento = await documentos.GerarAsync(dados.Tipo, dados.Desde ?? Hoje(), dados.Ate ?? dados.Desde ?? Hoje(), dados.SessaoId, ct, dados.ClienteId, dados.DiaId, dados.InventarioId, dados.Folha, dados.ArmazemId, dados.Grupos);
        fila.Enfileirar(new Application.Impressao.ImprimirDocumento(impressora.Id, documento,
            dados.Tipo is TipoDocumentoRelatorio.FechoCaixa or TipoDocumentoRelatorio.FechoDia ? Domain.Sistema.ChavesConfiguracao.CopiasFecho : Domain.Sistema.ChavesConfiguracao.CopiasRelatorios,
            dados.LarguraPapelMm));
        return Accepted(new { impressora = impressora.Nome, pdf = impressora.Modo == ModoImpressora.Pdf, larguraPapelMm = dados.LarguraPapelMm ?? impressora.LarguraPapelMm });
    }

    /// <summary>
    /// Impressão automática do fecho de caixa (<see cref="ImprimirFecho.SessaoId"/>) ou do fecho do dia (<see cref="ImprimirFecho.DiaId"/>),
    /// chamada ao confirmar o fecho. Com «Imprimir o fecho automaticamente» desligado não imprime. Vai para a impressora de caixa do
    /// terminal (o da sessão; no dia, o indicado) no papel dela e com as cópias do fecho; sem impressora de caixa no servidor,
    /// devolve o documento para o posto imprimir pelo navegador.
    /// </summary>
    [HttpPost("relatorios/fecho/imprimir-automatico")]
    [ExigeAlgumaPermissao(Permissoes.CaixaOperar, Permissoes.CaixaVerTodas, Permissoes.CaixaDia)]
    public async Task<FechoAutomatico> ImprimirFechoAutomatico(ImprimirFecho dados, [FromServices] ServicoDocumentosRelatorio documentos,
        [FromServices] ServicoImpressao impressao, [FromServices] ConfiguracoesSistema config, [FromServices] IAppDbContext db,
        [FromServices] IFilaImpressao fila, CancellationToken ct)
    {
        if ((dados.SessaoId is null) == (dados.DiaId is null))
            throw new RegraNegocioException("Indique a sessão de caixa ou o dia.");
        if (!await config.BoolAsync(Domain.Sistema.ChavesConfiguracao.FechoAutomatico, padrao: true))
            return new FechoAutomatico(false, null, false, null);
        var tipo = dados.SessaoId is not null ? TipoDocumentoRelatorio.FechoCaixa : TipoDocumentoRelatorio.FechoDia;
        // A geração aplica as permissões do documento (dono da sessão ou caixa.ver-todas; caixa.dia no dia).
        var documento = await documentos.GerarAsync(tipo, Hoje(), Hoje(), dados.SessaoId, ct, null, dados.DiaId);
        var terminal = dados.SessaoId is int s
            ? await db.SessoesCaixa.AsNoTracking().Where(x => x.Id == s).Select(x => (int?)x.TerminalId).FirstOrDefaultAsync(ct)
            : dados.TerminalId;
        var (impressora, papel) = await impressao.DestinoAsync(Domain.Sistema.ChavesConfiguracao.CopiasFecho, terminal, ct: ct);
        if (impressora is null)
            return new FechoAutomatico(true, null, false, documento);
        fila.Enfileirar(new Application.Impressao.ImprimirDocumento(impressora.Id, documento, Domain.Sistema.ChavesConfiguracao.CopiasFecho, papel));
        return new FechoAutomatico(true, impressora.Nome, impressora.Modo == ModoImpressora.Pdf, null);
    }

    /// <summary>Impressoras activas para imprimir relatórios e documentos (qualquer função).</summary>
    [HttpGet("relatorios/impressoras")]
    [ExigeAlgumaPermissao(Permissoes.RelatoriosVendas, Permissoes.RelatoriosFinanceiros, Permissoes.RelatoriosStock, Permissoes.CaixaOperar, Permissoes.CaixaVerTodas, Permissoes.CaixaDia, Permissoes.FacturacaoVer, Permissoes.StockVer, Permissoes.ReservasGerir)]
    public async Task<IReadOnlyList<ImpressoraRelatorio>> Impressoras([FromServices] IAppDbContext db, CancellationToken ct) =>
        await db.Impressoras.AsNoTracking().Where(i => i.Activo && i.Funcao != FuncaoImpressora.Etiquetas).OrderBy(i => i.Nome)
            .Select(i => new ImpressoraRelatorio(i.Id, i.Nome, i.Funcao, i.LarguraPapelMm, i.Modo)).ToListAsync(ct);

    /// <summary>Dia comercial de hoje (período por omissão dos relatórios), no fuso e com a hora de fim do dia configurados.</summary>
    private DateOnly Hoje() => HttpContext.RequestServices.GetRequiredService<ConfiguracoesSistema>().HojeComercialAsync(HttpContext.RequestServices.GetRequiredService<TimeProvider>()).GetAwaiter().GetResult();

    /// <summary>Vendas entre duas datas locais (inclusive), no fuso configurado.</summary>
    [HttpGet("relatorios/vendas")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioVendas> Vendas(DateOnly desde, DateOnly ate, CancellationToken ct) => relatorios.VendasAsync(desde, ate, ct);

    /// <summary>Vendas pedido a pedido, com filtros e totais de tudo o que foi filtrado (não só da página).</summary>
    [HttpGet("relatorios/lista-vendas")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<ListaVendas> ListaVendas([FromQuery] FiltroListaVendas filtro, [FromServices] ServicoRelatoriosDetalhe detalhe, CancellationToken ct) =>
        detalhe.ListaVendasAsync(filtro, ct);

    /// <summary>Vendas por cliente associado no POS.</summary>
    [HttpGet("relatorios/clientes")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioClientes> Clientes(DateOnly desde, DateOnly ate, string? pesquisa, [FromServices] ServicoRelatoriosDetalhe detalhe, CancellationToken ct) =>
        detalhe.ClientesAsync(desde, ate, pesquisa, ct);

    /// <summary>IVA incluído por taxa e por dia/mês, com descontos e taxas de entrega.</summary>
    [HttpGet("relatorios/impostos")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioImpostos> Impostos(DateOnly desde, DateOnly ate, string? agrupar, [FromServices] ServicoRelatoriosDetalhe detalhe, CancellationToken ct) =>
        detalhe.ImpostosAsync(desde, ate, agrupar, ct);

    /// <summary>Relatório Periódico: documentos emitidos dia a dia, com o IVA e a soma do período.</summary>
    [HttpGet("relatorios/periodico")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioPeriodico> Periodico(DateOnly desde, DateOnly ate, bool detalhado, [FromServices] ServicoRelatorioPeriodico servico, CancellationToken ct) =>
        servico.ObterAsync(desde, ate, detalhado, ct);

    /// <summary>Vendas por posto (caixa onde a conta foi paga) ou por zona da mesa; <paramref name="grupos"/>: só estes ids, separados por vírgulas (0 = sem mesa).</summary>
    [HttpGet("relatorios/vendas-grupo")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioVendasGrupo> VendasGrupo(DateOnly desde, DateOnly ate, AgrupamentoVendas agrupamento, string? grupos, [FromServices] ServicoRelatorioVendasGrupo servico, CancellationToken ct) =>
        servico.ObterAsync(desde, ate, agrupamento, ServicoRelatorioVendasGrupo.LerIds(grupos), ct);

    /// <summary>Vendas por tipo de pagamento; <paramref name="tipos"/>: só estes ids, separados por vírgulas. A lista vem por páginas (ou toda, para exportar).</summary>
    [HttpGet("relatorios/vendas-pagamento")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioVendasPagamento> VendasPagamento(DateOnly desde, DateOnly ate, string? tipos, [FromServices] ServicoRelatorioVendasPagamento servico, CancellationToken ct,
        int pagina = 1, int tamanho = 50, bool todas = false) =>
        servico.ObterAsync(desde, ate, ServicoRelatorioVendasGrupo.LerIds(tipos), pagina, tamanho, todas, ct);

    /// <summary>Pedidos cancelados, estornos, itens cancelados após envio e pagamentos anulados.</summary>
    [HttpGet("relatorios/anulacoes")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioAnulacoes> Anulacoes(DateOnly desde, DateOnly ate, [FromServices] ServicoRelatoriosDetalhe detalhe, CancellationToken ct) =>
        detalhe.AnulacoesAsync(desde, ate, ct);

    /// <summary>Gorjetas do período: por empregado, por método, por dia e pagamento a pagamento.</summary>
    /// <summary>Consumo interno do período (refeições do pessoal, ofertas…): por tipo, pessoa, produto, dia e pedido a pedido.</summary>
    [HttpGet("relatorios/consumo-interno")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioConsumoInterno> ConsumoInterno(DateOnly desde, DateOnly ate, [FromServices] ServicoRelatoriosConsumo consumo, CancellationToken ct) =>
        consumo.ConsumoInternoAsync(desde, ate, ct);

    /// <summary>Descontos dados no POS: total, por quem os deu e pedido a pedido; à parte, o das promoções.</summary>
    [HttpGet("relatorios/descontos")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioDescontos> Descontos(DateOnly desde, DateOnly ate, [FromServices] ServicoRelatoriosDetalhe detalhe, CancellationToken ct) =>
        detalhe.DescontosAsync(desde, ate, ct);

    [HttpGet("relatorios/gorjetas")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioGorjetas> Gorjetas(DateOnly desde, DateOnly ate, [FromServices] ServicoRelatoriosDetalhe detalhe, CancellationToken ct) =>
        detalhe.GorjetasAsync(desde, ate, ct);

    /// <summary>Resultado estimado, despesas e fechos de caixa do período.</summary>
    [HttpGet("relatorios/financeiro")]
    [ExigePermissao(Permissoes.RelatoriosFinanceiros)]
    public Task<RelatorioFinanceiro> Financeiro(DateOnly desde, DateOnly ate, CancellationToken ct) => gestao.FinanceiroAsync(desde, ate, ct);

    /// <summary>Cartões Evento por datas ou, com <paramref name="sessaoCaixaId"/>, por caixa.</summary>
    [HttpGet("relatorios/cartoes")]
    [ExigePermissao(Permissoes.RelatoriosFinanceiros)]
    public Task<Application.Cartoes.RelatorioCartoes> Cartoes(DateOnly? desde, DateOnly? ate, int? sessaoCaixaId, [FromServices] Application.Cartoes.ServicoRelatoriosCartoes servico, CancellationToken ct) =>
        servico.GerarAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct, sessaoCaixaId);

    /// <summary>Descargas de saldo dos cartões, por datas ou por caixa.</summary>
    [HttpGet("relatorios/cartoes/descargas")]
    [ExigePermissao(Permissoes.RelatoriosFinanceiros)]
    public Task<Application.Cartoes.RelatorioDescargas> DescargasCartoes(DateOnly? desde, DateOnly? ate, int? sessaoCaixaId, [FromServices] Application.Cartoes.ServicoRelatoriosCartoes servico, CancellationToken ct) =>
        servico.DescargasAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), sessaoCaixaId, ct);

    /// <summary>Caixas com movimentos de cartões no período (para o relatório por caixa).</summary>
    [HttpGet("relatorios/cartoes/sessoes")]
    [ExigePermissao(Permissoes.RelatoriosFinanceiros)]
    public Task<IReadOnlyList<Application.Cartoes.SessaoCartoesDto>> SessoesCartoes(DateOnly? desde, DateOnly? ate, [FromServices] Application.Cartoes.ServicoRelatoriosCartoes servico, CancellationToken ct) =>
        servico.SessoesAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    /// <summary>Adiantamentos dos clientes (cartões associados) no período: por cliente e recargas por método e operador.</summary>
    [HttpGet("relatorios/adiantamentos")]
    [ExigePermissao(Permissoes.RelatoriosFinanceiros)]
    public Task<Application.Cartoes.RelatorioAdiantamentos> Adiantamentos(DateOnly? desde, DateOnly? ate, [FromServices] Application.Cartoes.ServicoAdiantamentos servico, CancellationToken ct) =>
        servico.RelatorioAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    // ---------- Operação: contas a pagar, horas, cotações, cozinha, delivery, mesas, pontos e reservas ----------

    [HttpGet("relatorios/contas-pagar")]
    [ExigeAlgumaPermissao(Permissoes.RelatoriosFinanceiros, Permissoes.ComprasVer)]
    public Task<Application.Relatorios.RelatorioContasPagar> ContasPagar(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.ContasPagarAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    [HttpGet("relatorios/horas")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioHoras> VendasPorHora(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.VendasPorHoraAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    [HttpGet("relatorios/cotacoes")]
    [ExigeAlgumaPermissao(Permissoes.FacturacaoVer, Permissoes.RelatoriosVendas, Permissoes.RelatoriosFinanceiros)]
    public Task<Application.Relatorios.RelatorioCotacoes> Cotacoes(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.CotacoesAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    [HttpGet("relatorios/cozinha")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioCozinha> Cozinha(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct, int limiteMinutos = 20) =>
        servico.CozinhaAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), limiteMinutos, ct);

    [HttpGet("relatorios/delivery")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioDelivery> Delivery(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.DeliveryAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    [HttpGet("relatorios/mesas")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioMesas> Mesas(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.MesasAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    [HttpGet("relatorios/pontos")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioPontos> Pontos(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.PontosAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    /// <summary>Sinais das reservas: recebidos, descontados, devolvidos, retidos e por usar.</summary>
    [HttpGet("relatorios/sinais-reservas")]
    [ExigePermissao(Permissoes.RelatoriosFinanceiros)]
    public Task<Application.Relatorios.RelatorioSinais> SinaisReservas(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosReservas servico, CancellationToken ct) =>
        servico.SinaisAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    [HttpGet("relatorios/reservas")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioReservas> Reservas(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatoriosOperacao servico, CancellationToken ct) =>
        servico.ReservasAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), ct);

    /// <param name="diasAusencia">Clientes que não voltam há mais de tantos dias (por omissão 60).</param>
    [HttpGet("relatorios/marcacoes")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<Application.Relatorios.RelatorioMarcacoes> Marcacoes(DateOnly? desde, DateOnly? ate, [FromServices] Application.Relatorios.ServicoRelatorioMarcacoes servico, CancellationToken ct,
        int diasAusencia = Application.Relatorios.ServicoRelatorioMarcacoes.DiasAusenciaPadrao) =>
        servico.ObterAsync(desde ?? Hoje(), ate ?? desde ?? Hoje(), diasAusencia, ct);

    [HttpGet("relatorios/stock")]
    [ExigePermissao(Permissoes.RelatoriosStock)]
    public Task<RelatorioStock> Stock(DateOnly desde, DateOnly ate, int? armazemId, CancellationToken ct) => gestao.StockAsync(desde, ate, ct, armazemId);

    /// <summary>Existências de cada artigo em cada armazém (ou num só), com filtro por categoria.</summary>
    [HttpGet("relatorios/existencias")]
    [ExigePermissao(Permissoes.RelatoriosStock)]
    public Task<RelatorioExistencias> Existencias(int? armazemId, int? categoriaId, CancellationToken ct) => gestao.ExistenciasAsync(armazemId, categoriaId, ct);

    /// <summary>Transferências entre armazéns no período (com armazém: as que saem ou entram nele).</summary>
    [HttpGet("relatorios/transferencias")]
    [ExigePermissao(Permissoes.RelatoriosStock)]
    public Task<RelatorioTransferencias> Transferencias(DateOnly desde, DateOnly ate, int? armazemId, CancellationToken ct) => gestao.TransferenciasAsync(desde, ate, armazemId, ct);

    /// <summary>Acompanhamentos escolhidos nas vendas do período.</summary>
    [HttpGet("relatorios/acompanhamentos")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioAcompanhamentos> Acompanhamentos(DateOnly desde, DateOnly ate, CancellationToken ct) => relatorios.AcompanhamentosAsync(desde, ate, ct);

    /// <summary>Engenharia do menu: cada prato vendido classificado pela popularidade e pela margem, dentro da sua categoria.</summary>
    [HttpGet("relatorios/engenharia-menu")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioEngenhariaMenu> EngenhariaMenu(DateOnly desde, DateOnly ate, [FromServices] ServicoRelatoriosAnalise analise, CancellationToken ct) =>
        analise.EngenhariaMenuAsync(desde, ate, ct);

    /// <summary>Vendas do período comparadas com o período anterior (mesmo número de dias) ou com as mesmas datas do ano anterior.</summary>
    [HttpGet("relatorios/comparacao")]
    [ExigePermissao(Permissoes.RelatoriosVendas)]
    public Task<RelatorioComparacao> Comparacao(DateOnly desde, DateOnly ate, [FromServices] ServicoRelatoriosAnalise analise, CancellationToken ct,
        [FromQuery(Name = "base")] BaseComparacao base_ = BaseComparacao.PeriodoAnterior) =>
        analise.ComparacaoAsync(desde, ate, base_, ct);

    /// <summary>Custo teórico (fichas técnicas) e custo real (com perdas, inventários e ajustes) por artigo; opcionalmente de um armazém.</summary>
    [HttpGet("relatorios/custo-real")]
    [ExigePermissao(Permissoes.RelatoriosStock)]
    public Task<RelatorioCustoReal> CustoReal(DateOnly desde, DateOnly ate, int? armazemId, [FromServices] ServicoRelatoriosAnalise analise, CancellationToken ct) =>
        analise.CustoRealAsync(desde, ate, armazemId, ct);

    /// <summary>Indicadores do dia; as secções de caixa e stock dependem das permissões do utilizador.</summary>
    [HttpGet("dashboard")]
    [ExigePermissao(Permissoes.DashboardVer)]
    public Task<Dashboard> Dashboard(CancellationToken ct) => relatorios.DashboardAsync(ct);
}
