using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Relatorios;

/// <summary><see cref="SemEntrada"/>: a conta ficou paga, mas não entrou dinheiro novo (factura a crédito, sinal de reserva, Cartão Evento).</summary>
public record TipoPagamentoVendas(int Id, string Nome, bool SemEntrada, int Pagamentos, decimal Total, decimal Media,
    IReadOnlyList<VendaDia> Dias, IReadOnlyList<LinhaValor> Postos);
public record PagamentoVenda(int Id, int PedidoId, string Pedido, DateTime DataUtc, string Posto, string Tipo, string? Referencia, decimal Valor);
/// <summary><see cref="Filtrado"/>: só os tipos escolhidos; <see cref="TotalGeral"/> é o recebido em todos, para os comparar.</summary>
public record RelatorioVendasPagamento(DateOnly Desde, DateOnly Ate, int Pagamentos, decimal Total, decimal Media, decimal SemEntrada,
    IReadOnlyList<TipoPagamentoVendas> Tipos, IReadOnlyList<OpcaoGrupo> Opcoes, bool Filtrado, decimal TotalGeral, Pagina<PagamentoVenda> Lista);

/// <summary>
/// Vendas por tipo de pagamento. As mesmas contas do resumo de vendas (pagas, pela data comercial em que fecharam), por isso o total bate com
/// o dele: uma conta paga de duas formas reparte-se pelos dois tipos. Gorjetas, pagamentos anulados e pedidos estornados ficam de fora.
/// </summary>
public class ServicoRelatorioVendasPagamento(IAppDbContext db, ConfiguracoesSistema config)
{
    private static readonly string[] CodigosSemEntrada =
        [Facturacao.ServicoDocumentos.CodigoFacturaCredito, Reservas.ServicoSinais.CodigoMetodo, Cartoes.ServicoCartoes.CodigoMetodo];

    public async Task<RelatorioVendasPagamento> ObterAsync(DateOnly desde, DateOnly ate, IReadOnlyCollection<int>? ids = null,
        int pagina = 1, int tamanho = 50, bool todas = false, CancellationToken ct = default)
    {
        ServicoRelatorios.ValidarPeriodo(desde, ate);
        var (inicio, fim) = await config.IntervaloUtcAsync(desde, ate);
        var diaComercial = await config.DiaComercialAsync();

        var todos = await db.Pagamentos.AsNoTracking()
            .Where(p => p.Estado == EstadoPagamento.Valido && p.Pedido.Estado == EstadoPedido.Pago && p.Pedido.FechadoEmUtc >= inicio && p.Pedido.FechadoEmUtc < fim)
            .Select(p => new { p.Id, p.PedidoId, Pedido = p.Pedido.Numero, p.DataUtc, Fechado = p.Pedido.FechadoEmUtc!.Value, Posto = p.SessaoCaixa.Terminal.Nome, p.MetodoPagamentoId, p.Referencia, p.Valor })
            .ToListAsync(ct);

        // Escolha: activos, com pagamentos no período ou já escolhidos. Ids desconhecidos não contam; sem nenhum válido, são todos.
        var usados = todos.Select(p => p.MetodoPagamentoId).Concat(ids ?? []).Distinct().ToList();
        var metodos = await db.MetodosPagamento.AsNoTracking().Where(m => m.Activo || usados.Contains(m.Id))
            .OrderBy(m => m.Ordem).ThenBy(m => m.Nome).Select(m => new { m.Id, m.Nome, m.Codigo }).ToListAsync(ct);
        var opcoes = metodos.Select(m => new OpcaoGrupo(m.Id, m.Nome, ids?.Contains(m.Id) == true)).ToList();
        var filtrado = opcoes.Any(o => o.Escolhido);
        var escolhidos = opcoes.Where(o => o.Escolhido || !filtrado).Select(o => o.Id).ToHashSet();
        var lista = todos.Where(p => escolhidos.Contains(p.MetodoPagamentoId)).OrderByDescending(p => p.DataUtc).ThenByDescending(p => p.Id).ToList();
        var porTipo = lista.ToLookup(p => p.MetodoPagamentoId);
        var nomes = metodos.ToDictionary(m => m.Id, m => m.Nome);

        static decimal Media(decimal total, int quantos) => quantos == 0 ? 0m : decimal.Round(total / quantos, 2, MidpointRounding.AwayFromZero);

        // Sem pagamentos só aparece o que foi escolhido, para se ver que não ficou esquecido.
        var tipos = metodos.Where(m => escolhidos.Contains(m.Id) && (filtrado || porTipo.Contains(m.Id)))
            .Select(m =>
            {
                var dele = porTipo[m.Id].ToList();
                var soma = dele.Sum(p => p.Valor);
                return new TipoPagamentoVendas(m.Id, m.Nome, CodigosSemEntrada.Contains(m.Codigo), dele.Count, soma, Media(soma, dele.Count),
                    [.. dele.GroupBy(p => diaComercial(p.Fechado)).OrderBy(d => d.Key).Select(d => new VendaDia(d.Key, d.Sum(p => p.Valor), d.Count()))],
                    ServicoRelatorios.PorGrupo(dele.Select(p => (p.Posto, p.Valor))));
            })
            .OrderByDescending(t => t.Total).ThenBy(t => t.Nome).ToList();

        var total = lista.Sum(p => p.Valor);
        var (pag, tam) = todas ? (1, Math.Max(1, lista.Count)) : Pagina<PagamentoVenda>.Normalizar(pagina, tamanho);
        return new RelatorioVendasPagamento(desde, ate, lista.Count, total, Media(total, lista.Count), tipos.Where(t => t.SemEntrada).Sum(t => t.Total),
            tipos, opcoes, filtrado, todos.Sum(p => p.Valor),
            new Pagina<PagamentoVenda>([.. lista.Skip((pag - 1) * tam).Take(tam)
                .Select(p => new PagamentoVenda(p.Id, p.PedidoId, p.Pedido, p.DataUtc, p.Posto, nomes[p.MetodoPagamentoId], p.Referencia, p.Valor))], lista.Count, pag, tam));
    }
}
