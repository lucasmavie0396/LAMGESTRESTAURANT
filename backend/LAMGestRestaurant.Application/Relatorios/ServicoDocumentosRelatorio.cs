using System.Globalization;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

/// <summary>Ordem dos artigos na folha de contagem.</summary>
public enum OrdemFolhaContagem { Alfabetica, Codigo, Categoria, Tipo, Localizacao }

/// <summary>Opções da folha de contagem: ordem, saldo do sistema, só algumas categorias, uma página por grupo (A4), sem os de saldo zero.</summary>
public sealed record OpcoesFolhaContagem(OrdemFolhaContagem Ordem = OrdemFolhaContagem.Alfabetica, bool ComSaldo = false, IReadOnlyList<int>? Categorias = null,
    bool PaginaPorGrupo = false, bool EsconderZero = false);

public enum TipoDocumentoRelatorio
{
    Pagamentos, Vendas, Produtos, Despesas, Financeiro, Stock, FechoCaixa, ListaVendas, Clientes, Impostos, Anulacoes, CartoesEvento,
    FacturasCredito, HistoricoCliente, ExtratoCliente, DescargasCartoes, FechoDia, FolhaContagem,
    Acompanhamentos, Existencias, Transferencias, Adiantamentos, ExtratoAdiantamentos,
    ContasPagar, VendasPorHora, Cotacoes, Cozinha, Delivery, Mesas, Pontos, Reservas, Gorjetas, ConsumoInterno,
    EngenhariaMenu, ComparacaoPeriodo, ComparacaoAno, CustoReal, Descontos, Marcacoes, Inventario,
    SinaisReservas, AgendaReservas, RelatorioPeriodico, RelatorioPeriodicoDetalhado, VendasPorPosto, VendasPorZona, VendasPorPagamento, VendasPorPagamentoDetalhado,
}

/// <summary>
/// Relatórios em formato de documento imprimível (talão 80/58 mm ou A4), com os mesmos números dos ecrãs.
/// O mesmo documento serve a impressão pelo servidor e pela janela do navegador.
/// </summary>
public partial class ServicoDocumentosRelatorio(
    IAppDbContext db,
    IUtilizadorActual actual,
    ConfiguracoesSistema config,
    ServicoRelatorios relatorios,
    ServicoRelatoriosGestao gestao,
    ServicoCaixa caixa,
    ServicoRelatoriosDetalhe detalhe,
    Cartoes.ServicoRelatoriosCartoes cartoes,
    Facturacao.ServicoContaCorrente contas,
    ServicoDia dias,
    Stock.ServicoStock stock,
    Cartoes.ServicoAdiantamentos adiantamentos,
    TimeProvider relogio,
    ServicoRelatoriosOperacao operacao,
    ServicoRelatoriosConsumo consumo,
    ServicoRelatoriosAnalise analise,
    ServicoRelatorioMarcacoes marcacoes,
    ServicoRelatoriosReservas reservas,
    ServicoRelatorioPeriodico periodico,
    ServicoRelatorioVendasGrupo vendasGrupo,
    ServicoRelatorioVendasPagamento vendasPagamento)
{
    // Dependências em campos: o serviço está dividido em ficheiros parciais (ServicoDocumentosRelatorio.*.cs) por assunto.
    private readonly IAppDbContext db = db;
    private readonly IUtilizadorActual actual = actual;
    private readonly ConfiguracoesSistema config = config;
    private readonly ServicoRelatorios relatorios = relatorios;
    private readonly ServicoRelatoriosGestao gestao = gestao;
    private readonly ServicoCaixa caixa = caixa;
    private readonly ServicoRelatoriosDetalhe detalhe = detalhe;
    private readonly Cartoes.ServicoRelatoriosCartoes cartoes = cartoes;
    private readonly Facturacao.ServicoContaCorrente contas = contas;
    private readonly ServicoDia dias = dias;
    private readonly Stock.ServicoStock stock = stock;
    private readonly Cartoes.ServicoAdiantamentos adiantamentos = adiantamentos;
    private readonly TimeProvider relogio = relogio;
    private readonly ServicoRelatoriosOperacao operacao = operacao;
    private readonly ServicoRelatoriosAnalise analise = analise;
    private readonly ServicoRelatorioMarcacoes marcacoes = marcacoes;
    private readonly ServicoRelatoriosReservas reservas = reservas;
    private readonly ServicoRelatorioPeriodico periodico = periodico;
    private readonly ServicoRelatorioVendasGrupo vendasGrupo = vendasGrupo;
    private readonly ServicoRelatorioVendasPagamento vendasPagamento = vendasPagamento;

    private string moeda = "MT";
    private TimeZoneInfo fuso = TimeZoneInfo.Utc;
    private IReadOnlyList<LinhaImpressao>? cabecalho;

    /// <summary>Contas correntes dos clientes: quem consulta a facturação ou os relatórios de vendas/financeiros.</summary>
    public static readonly string[] PermissoesContas = [Permissoes.FacturacaoVer, Permissoes.RelatoriosVendas, Permissoes.RelatoriosFinanceiros];

    public static string Permissao(TipoDocumentoRelatorio tipo) => tipo switch
    {
        TipoDocumentoRelatorio.Pagamentos or TipoDocumentoRelatorio.Vendas or TipoDocumentoRelatorio.Produtos or TipoDocumentoRelatorio.ListaVendas
            or TipoDocumentoRelatorio.Clientes or TipoDocumentoRelatorio.Impostos or TipoDocumentoRelatorio.Anulacoes or TipoDocumentoRelatorio.Acompanhamentos
            or TipoDocumentoRelatorio.VendasPorHora or TipoDocumentoRelatorio.Cozinha or TipoDocumentoRelatorio.Delivery or TipoDocumentoRelatorio.Mesas
            or TipoDocumentoRelatorio.Pontos or TipoDocumentoRelatorio.Reservas or TipoDocumentoRelatorio.Marcacoes or TipoDocumentoRelatorio.Gorjetas or TipoDocumentoRelatorio.Descontos
            or TipoDocumentoRelatorio.ConsumoInterno or TipoDocumentoRelatorio.EngenhariaMenu or TipoDocumentoRelatorio.ComparacaoPeriodo
            or TipoDocumentoRelatorio.ComparacaoAno or TipoDocumentoRelatorio.RelatorioPeriodico
            or TipoDocumentoRelatorio.RelatorioPeriodicoDetalhado or TipoDocumentoRelatorio.VendasPorPosto or TipoDocumentoRelatorio.VendasPorZona
            or TipoDocumentoRelatorio.VendasPorPagamento or TipoDocumentoRelatorio.VendasPorPagamentoDetalhado => Permissoes.RelatoriosVendas,
        TipoDocumentoRelatorio.ContasPagar => Permissoes.RelatoriosFinanceiros,
        TipoDocumentoRelatorio.Cotacoes => Permissoes.FacturacaoVer,
        TipoDocumentoRelatorio.Despesas or TipoDocumentoRelatorio.Financeiro or TipoDocumentoRelatorio.CartoesEvento or TipoDocumentoRelatorio.DescargasCartoes
            or TipoDocumentoRelatorio.Adiantamentos or TipoDocumentoRelatorio.SinaisReservas => Permissoes.RelatoriosFinanceiros,
        TipoDocumentoRelatorio.AgendaReservas => Permissoes.ReservasGerir,
        TipoDocumentoRelatorio.ExtratoAdiantamentos => Permissoes.CartoesVer,
        TipoDocumentoRelatorio.Stock or TipoDocumentoRelatorio.Existencias or TipoDocumentoRelatorio.Transferencias
            or TipoDocumentoRelatorio.CustoReal => Permissoes.RelatoriosStock,
        TipoDocumentoRelatorio.FacturasCredito or TipoDocumentoRelatorio.HistoricoCliente or TipoDocumentoRelatorio.ExtratoCliente => Permissoes.FacturacaoVer,
        TipoDocumentoRelatorio.FechoDia => Permissoes.CaixaDia,
        TipoDocumentoRelatorio.FolhaContagem or TipoDocumentoRelatorio.Inventario => Permissoes.StockVer,
        _ => Permissoes.CaixaOperar,
    };

    private static bool DeCliente(TipoDocumentoRelatorio tipo) => tipo is TipoDocumentoRelatorio.HistoricoCliente or TipoDocumentoRelatorio.ExtratoCliente or TipoDocumentoRelatorio.ExtratoAdiantamentos;

    public async Task<DocumentoImpressao> GerarAsync(TipoDocumentoRelatorio tipo, DateOnly desde, DateOnly ate, int? sessaoId, CancellationToken ct = default,
        int? clienteId = null, int? diaId = null, int? inventarioId = null, OpcoesFolhaContagem? folha = null, int? armazemId = null, string? grupos = null)
    {
        var autorizado = tipo switch
        {
            TipoDocumentoRelatorio.FechoCaixa => actual.TemPermissao(Permissoes.CaixaOperar) || actual.TemPermissao(Permissoes.CaixaVerTodas),
            TipoDocumentoRelatorio.FechoDia => actual.TemPermissao(Permissoes.CaixaDia) || actual.TemPermissao(Permissoes.CaixaVerTodas),
            TipoDocumentoRelatorio.FacturasCredito or TipoDocumentoRelatorio.HistoricoCliente or TipoDocumentoRelatorio.ExtratoCliente =>
                PermissoesContas.Any(actual.TemPermissao),
            // Extrato de adiantamentos: quem consulta os cartões (ficha do cliente) ou os relatórios financeiros.
            TipoDocumentoRelatorio.ExtratoAdiantamentos => actual.TemPermissao(Permissoes.CartoesVer) || actual.TemPermissao(Permissoes.RelatoriosFinanceiros),
            TipoDocumentoRelatorio.ContasPagar => actual.TemPermissao(Permissoes.RelatoriosFinanceiros) || actual.TemPermissao(Permissoes.ComprasVer),
            TipoDocumentoRelatorio.Cotacoes => PermissoesContas.Any(actual.TemPermissao),
            TipoDocumentoRelatorio.AgendaReservas => actual.TemPermissao(Permissoes.ReservasGerir) || actual.TemPermissao(Permissoes.RelatoriosVendas),
            _ => actual.TemPermissao(Permissao(tipo)),
        };
        if (!autorizado)
            throw new AcessoNegadoException("Não tem permissão para este relatório.");
        // O histórico e o extrato do cliente podem abranger vários anos (validados no serviço das contas).
        if (tipo is not (TipoDocumentoRelatorio.FechoCaixa or TipoDocumentoRelatorio.FechoDia or TipoDocumentoRelatorio.FolhaContagem or TipoDocumentoRelatorio.Inventario or TipoDocumentoRelatorio.Existencias) && !DeCliente(tipo))
            ServicoRelatorios.ValidarPeriodo(desde, ate);
        if (DeCliente(tipo) && clienteId is null)
            throw new RegraNegocioException("Escolha o cliente.");
        moeda = await config.TextoAsync(ChavesConfiguracao.SimboloMoeda, "MT");
        fuso = await config.FusoAsync();

        var documento = tipo switch
        {
            TipoDocumentoRelatorio.Pagamentos => await PagamentosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Vendas => await VendasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Produtos => await ProdutosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Despesas => await DespesasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Financeiro => await FinanceiroAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Stock => await StockAsync(ct),
            TipoDocumentoRelatorio.Acompanhamentos => await AcompanhamentosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Existencias => await ExistenciasAsync(armazemId, folha?.Categorias is [var categoria] ? categoria : null, ct),
            TipoDocumentoRelatorio.Transferencias => await TransferenciasAsync(desde, ate, armazemId, ct),
            TipoDocumentoRelatorio.ListaVendas => await ListaVendasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Clientes => await ClientesAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Impostos => await ImpostosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Anulacoes => await AnulacoesAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Gorjetas => await GorjetasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Descontos => await DescontosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.ConsumoInterno => await ConsumoInternoAsync(desde, ate, ct),
            TipoDocumentoRelatorio.EngenhariaMenu => await EngenhariaMenuAsync(desde, ate, ct),
            TipoDocumentoRelatorio.ComparacaoPeriodo => await ComparacaoAsync(desde, ate, BaseComparacao.PeriodoAnterior, ct),
            TipoDocumentoRelatorio.ComparacaoAno => await ComparacaoAsync(desde, ate, BaseComparacao.AnoAnterior, ct),
            TipoDocumentoRelatorio.CustoReal => await CustoRealAsync(desde, ate, armazemId, ct),
            TipoDocumentoRelatorio.CartoesEvento => await CartoesEventoAsync(desde, ate, sessaoId, ct),
            TipoDocumentoRelatorio.DescargasCartoes => await DescargasCartoesAsync(desde, ate, sessaoId, ct),
            TipoDocumentoRelatorio.FacturasCredito => await FacturasCreditoAsync(desde, ate, clienteId, ct),
            TipoDocumentoRelatorio.HistoricoCliente => await HistoricoClienteAsync(clienteId!.Value, desde, ate, ct),
            TipoDocumentoRelatorio.ExtratoCliente => await ExtratoClienteAsync(clienteId!.Value, desde, ate, ct),
            TipoDocumentoRelatorio.Adiantamentos => await AdiantamentosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.ContasPagar => await ContasPagarAsync(desde, ate, ct),
            TipoDocumentoRelatorio.VendasPorHora => await VendasPorHoraAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Cotacoes => await CotacoesAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Cozinha => await CozinhaAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Delivery => await DeliveryAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Mesas => await MesasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Pontos => await PontosAsync(desde, ate, ct),
            TipoDocumentoRelatorio.Reservas => await ReservasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.SinaisReservas => await SinaisReservasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.AgendaReservas => await AgendaReservasAsync(desde, ate, ct),
            TipoDocumentoRelatorio.RelatorioPeriodico => await RelatorioPeriodicoAsync(desde, ate, false, ct),
            TipoDocumentoRelatorio.RelatorioPeriodicoDetalhado => await RelatorioPeriodicoAsync(desde, ate, true, ct),
            TipoDocumentoRelatorio.VendasPorPosto => await VendasGrupoAsync(desde, ate, AgrupamentoVendas.Posto, ServicoRelatorioVendasGrupo.LerIds(grupos), ct),
            TipoDocumentoRelatorio.VendasPorZona => await VendasGrupoAsync(desde, ate, AgrupamentoVendas.Zona, ServicoRelatorioVendasGrupo.LerIds(grupos), ct),
            TipoDocumentoRelatorio.VendasPorPagamento => await VendasPagamentoAsync(desde, ate, false, ServicoRelatorioVendasGrupo.LerIds(grupos), ct),
            TipoDocumentoRelatorio.VendasPorPagamentoDetalhado => await VendasPagamentoAsync(desde, ate, true, ServicoRelatorioVendasGrupo.LerIds(grupos), ct),
            TipoDocumentoRelatorio.Marcacoes => await MarcacoesAsync(desde, ate, ct),
            TipoDocumentoRelatorio.ExtratoAdiantamentos => await ExtratoAdiantamentosAsync(clienteId!.Value, desde, ate, ct),
            TipoDocumentoRelatorio.FechoDia => await FechoDiaAsync(diaId ?? throw new RegraNegocioException("Indique o dia."), ct),
            TipoDocumentoRelatorio.FolhaContagem => await FolhaContagemAsync(inventarioId ?? throw new RegraNegocioException("Indique o inventário."), folha ?? new OpcoesFolhaContagem()),
            TipoDocumentoRelatorio.Inventario => await InventarioAsync(inventarioId ?? throw new RegraNegocioException("Indique o inventário.")),
            _ => await FechoCaixaAsync(sessaoId ?? throw new RegraNegocioException("Indique a sessão de caixa."), ct),
        };
        // Totais grandes («texto … valor») saem num quadro em A4.
        return documento with
        {
            Linhas = [.. documento.Linhas.Select(x => x.Grande && x.Direita is not null && x.Celulas is null ? x with { Total = true } : x)],
        };
    }

    // ---------------- Documentos ----------------

    private static string Num(decimal v) => ComposicaoImpressao.Valor(v, "").Trim();

    private static string Pct(decimal parte, decimal total) =>
        total == 0 ? "—" : decimal.Round(parte * 100m / total, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.GetCultureInfo("pt-PT"));

    // ---------------- Contas correntes dos clientes ----------------

    private string Dia(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, fuso).ToString("dd/MM/yy", CultureInfo.InvariantCulture);

    // ---------------- Auxiliares ----------------

    private async Task<List<LinhaImpressao>> CabecalhoAsync(string titulo, string periodo)
    {
        var nome = await config.TextoAsync(ChavesConfiguracao.NomeEstabelecimento, "LAMGest Restaurant");
        var nuit = await config.TextoAsync(ChavesConfiguracao.Nuit);
        cabecalho = ComposicaoImpressao.Estabelecimento(string.IsNullOrWhiteSpace(nome) ? "LAMGest Restaurant" : nome, null, null, string.IsNullOrWhiteSpace(nuit) ? null : nuit);
        // Título (A4: grande à esquerda com o período à direita; talões: centrados em duas linhas).
        return [new(titulo.ToUpperInvariant(), periodo, Alinhamento.Centro, Negrito: true, Titulo: true), LinhaImpressao.Traco with { SoTalao = true }];
    }

    private void Rodape(List<LinhaImpressao> l)
    {
        l.Add(LinhaImpressao.Traco);
        l.Add(new($"Emitido em {DataHora(DateTime.UtcNow)}{(actual.Nome is { } n ? $" por {n}" : "")}", Alinhamento: Alinhamento.Centro));
        l.Add(new("Documento interno", Alinhamento: Alinhamento.Centro));
    }

    /// <summary>
    /// Grelha: faixa com o título e o resumo no topo, títulos das colunas, linhas e (opcional) linha de subtotal.
    /// <paramref name="texto"/>: quantas colunas iniciais são texto. Sem linhas, só a faixa e a mensagem <paramref name="vazio"/>.
    /// Grelhas de 2 colunas («descrição → valor»): nos talões não levam a linha de títulos (só a faixa).
    /// </summary>
    private static void Grelha(List<LinhaImpressao> l, string titulo, string? resumo, string[] colunas, IEnumerable<LinhaImpressao> linhas,
        string[]? subtotal = null, int texto = 1, string vazio = "—")
    {
        l.Add(LinhaImpressao.NovaFaixa(titulo, resumo));
        var lista = linhas.ToList();
        if (lista.Count == 0)
        {
            l.Add(new(vazio));
            return;
        }
        l.Add(LinhaImpressao.Tabela(colunas, cabecalho: true, colunasTexto: texto) with { SoA4 = colunas.Length == 2 });
        l.AddRange(lista.Select(x => x with { ColunasTexto = texto }));
        if (subtotal is not null) l.Add(LinhaImpressao.Tabela(subtotal, subtotal: true, colunasTexto: texto));
    }

    private static LinhaImpressao Lin(params string[] celulas) => LinhaImpressao.Tabela(celulas);

    private static LinhaImpressao Lin(bool alerta, params string[] celulas) => LinhaImpressao.Tabela(celulas, alerta: alerta);

    /// <summary>Resumo da faixa: «3 artigos · 1 234,00 MT».</summary>
    private string Resumo(int quantidade, string nome, decimal? valor)
    {
        var plural = quantidade == 1 ? nome : nome.EndsWith('m') ? nome[..^1] + "ns" : nome + "s";
        return $"{quantidade} {plural}{(valor is decimal v ? $" · {Valor(v)}" : "")}";
    }

    /// <summary>Legenda dos alertas: em A4 as linhas a vermelho; nos talões o «(!)».</summary>
    private static void Legenda(List<LinhaImpressao> l, string significado)
    {
        l.Add(new($"Linhas a vermelho: {significado}.", SoA4: true));
        l.Add(new($"(!) {significado}.", SoTalao: true));
    }

    private static void Assinaturas(List<LinhaImpressao> l, params string[] quem)
    {
        foreach (var q in quem)
        {
            l.Add(new(""));
            l.Add(new($"{q}: {new string('_', Math.Max(10, 30 - q.Length))}"));
        }
    }

    private static string Inteiro(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Inteiro(decimal n) => ComposicaoImpressao.Quantidade(n);

    private string Valor(decimal v) => ComposicaoImpressao.Valor(v, moeda);

    private string DataHora(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, fuso).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private string Hora(DateTime utc, bool comDia) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, fuso).ToString(comDia ? "dd/MM HH:mm" : "HH:mm", CultureInfo.InvariantCulture);

    private static string Periodo(DateOnly desde, DateOnly ate) =>
        desde == ate ? $"{desde:dd/MM/yyyy}" : $"{desde:dd/MM/yyyy} a {ate:dd/MM/yyyy}";
}
