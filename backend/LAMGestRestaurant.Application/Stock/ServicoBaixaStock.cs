using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Facturacao;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Domain.Stock;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Stock;

/// <summary>
/// Baixa de stock das vendas, pela ficha técnica (receita activa) de cada produto, no armazém indicado por <see cref="ArmazensAbate"/>.
/// Garantias contra duplicação: o pedido é marcado com StockBaixado e cada movimento tem origem
/// (PedidoItem, id, artigo) com índice único na BD. Produtos sem receita não movimentam stock;
/// os acompanhamentos escolhidos gastam os artigos da opção (mesmo que o prato não tenha ficha).
/// Cada linha (da ficha ou do acompanhamento) pode indicar o armazém de onde sai; sem ele, o de <see cref="ArmazensAbate"/>.
/// Stock negativo é recusado, salvo se o artigo ou a configuração global o permitirem.
/// Tem de ser chamado dentro da transacção do fecho do pedido.
/// </summary>
public class ServicoBaixaStock(IAppDbContext db, ConfiguracoesSistema config, IUtilizadorActual actual, TimeProvider relogio, ArmazensAbate abate)
{
    public const string OrigemPedidoItem = "PedidoItem";
    /// <summary>Facturas emitidas fora do POS com «Dar baixa do stock».</summary>
    public const string OrigemDocumentoLinha = "DocumentoLinha";

    /// <summary>Produto que sai: a linha (do pedido ou da factura) fica como origem dos movimentos.</summary>
    private sealed record LinhaBaixa(int Id, int ProdutoId, decimal Quantidade);

    public Task BaixarVendaAsync(Pedido pedido) => BaixarAsync(pedido, TipoMovimentoStock.SaidaVenda, $"Venda {pedido.Numero}");

    /// <summary>Consumo interno: a mesma baixa pela ficha técnica, com movimentos do tipo ConsumoInterno. Devolve o custo por item.</summary>
    public Task<Dictionary<int, decimal>> BaixarConsumoInternoAsync(Pedido pedido) =>
        BaixarAsync(pedido, TipoMovimentoStock.ConsumoInterno, $"Consumo interno {pedido.Numero}");

    /// <summary>Baixa pela ficha técnica; devolve o custo dos artigos gastos por item (custo médio no momento).</summary>
    private async Task<Dictionary<int, decimal>> BaixarAsync(Pedido pedido, TipoMovimentoStock tipo, string motivo)
    {
        var custos = new Dictionary<int, decimal>();
        if (pedido.StockBaixado)
            return custos;

        var itens = pedido.Itens.Where(i => !i.Cancelado).Select(i => new LinhaBaixa(i.Id, i.ProdutoId, i.Quantidade)).ToList();
        custos = await BaixarLinhasAsync(itens, OrigemPedidoItem, tipo, motivo);
        pedido.StockBaixado = true;
        return custos;
    }

    /// <summary>Factura emitida fora do POS: a mesma baixa pela ficha técnica de cada produto (as linhas livres não mexem no stock).</summary>
    public async Task BaixarFacturaAsync(Documento factura)
    {
        if (factura.StockBaixado)
            return;
        await BaixarLinhasAsync([.. factura.Linhas.Where(l => l.ProdutoId is not null).Select(l => new LinhaBaixa(l.Id, l.ProdutoId!.Value, l.Quantidade))],
            OrigemDocumentoLinha, TipoMovimentoStock.SaidaVenda, $"Factura {factura.Numero}");
        factura.StockBaixado = true;
    }

    private async Task<Dictionary<int, decimal>> BaixarLinhasAsync(List<LinhaBaixa> itens, string origem, TipoMovimentoStock tipo, string motivo)
    {
        var custos = new Dictionary<int, decimal>();
        var produtoIds = itens.Select(i => i.ProdutoId).Distinct().ToList();
        // Produtos marcados «não controla stock» (ex.: serviços) não mexem no stock, mesmo que tenham ficha técnica.
        var receitas = await db.Receitas.AsNoTracking()
            .Where(r => r.Activa && produtoIds.Contains(r.ProdutoId) && r.Produto.ControlaStock)
            .Include(r => r.Itens).ThenInclude(i => i.UnidadeMedida)
            .Include(r => r.Itens).ThenInclude(i => i.Artigo).ThenInclude(a => a.UnidadeMedida)
            .ToDictionaryAsync(r => r.ProdutoId);
        // Acompanhamentos escolhidos (ex.: arroz, salada): gastam os artigos da opção, por cada unidade do prato.
        var itemIds = origem == OrigemPedidoItem ? itens.Select(i => i.Id).ToList() : [];
        var acompanhamentos = (await db.PedidoItensAcompanhamentos.AsNoTracking()
                .Where(a => itemIds.Contains(a.PedidoItemId))
                .Include(a => a.OpcaoAcompanhamento).ThenInclude(o => o.Itens).ThenInclude(i => i.UnidadeMedida)
                .Include(a => a.OpcaoAcompanhamento).ThenInclude(o => o.Itens).ThenInclude(i => i.Artigo).ThenInclude(a => a.UnidadeMedida)
                .AsSplitQuery()
                .ToListAsync())
            .GroupBy(a => a.PedidoItemId)
            .ToDictionary(g => g.Key, g => g.SelectMany(a => a.OpcaoAcompanhamento.Itens).ToList());

        var comConsumo = itens.Where(i => receitas.ContainsKey(i.ProdutoId) || acompanhamentos.ContainsKey(i.Id)).ToList();
        if (comConsumo.Count > 0)
        {
            var armazens = await abate.ResolverAsync([.. comConsumo.Select(i => i.ProdutoId).Distinct()]);
            var todosArmazens = await db.Armazens.AsNoTracking().ToDictionaryAsync(a => a.Id);
            var nomesArmazens = todosArmazens.ToDictionary(a => a.Key, a => a.Value.Nome);
            var permitirNegativoGlobal = await config.BoolAsync(ChavesConfiguracao.PermitirStockNegativo);
            var agora = relogio.GetUtcNow().UtcDateTime;
            var saldos = new Dictionary<(int Artigo, int Armazem), StockSaldo>();

            foreach (var item in comConsumo)
            {
                var automatico = armazens[item.ProdutoId];
                // Armazém escolhido na linha (ficha técnica ou acompanhamento); vazio ou inactivo = o automático do produto.
                int Armazem(int? escolhido) => escolhido is int a && todosArmazens.TryGetValue(a, out var x) && x.Activo ? a : automatico;
                var linhas = new List<(Artigo Artigo, int Armazem, decimal Quantidade)>();
                if (receitas.TryGetValue(item.ProdutoId, out var receita))
                    linhas.AddRange(receita.Itens.Select(ri => (ri.Artigo, Armazem(ri.ArmazemId), Converter(ri.Quantidade, ri.UnidadeMedida, ri.Artigo))));
                if (acompanhamentos.TryGetValue(item.Id, out var opcoes))
                    linhas.AddRange(opcoes.Select(oi => (oi.Artigo, Armazem(oi.ArmazemId), Converter(oi.Quantidade, oi.UnidadeMedida, oi.Artigo))));

                // Agrega por artigo e armazém (a ficha e os acompanhamentos podem usar o mesmo artigo; um movimento por artigo, armazém e item).
                // (Agrupa-se pelo Id: sem tracking, cada linha tem a sua instância de Artigo.)
                var consumos = linhas
                    .GroupBy(l => (l.Artigo.Id, l.Armazem))
                    .Select(g => (Artigo: g.First().Artigo, ArmazemId: g.Key.Armazem,
                        Quantidade: decimal.Round(g.Sum(l => item.Quantidade * l.Quantidade), 3, MidpointRounding.AwayFromZero)));

                foreach (var (artigo, armazemId, quantidade) in consumos)
                {
                    if (quantidade <= 0) continue;
                    if (!saldos.TryGetValue((artigo.Id, armazemId), out var saldo))
                    {
                        saldo = await db.StockSaldos.FirstOrDefaultAsync(s => s.ArtigoId == artigo.Id && s.ArmazemId == armazemId)
                                ?? db.StockSaldos.Add(new StockSaldo { ArtigoId = artigo.Id, ArmazemId = armazemId, Quantidade = 0 }).Entity;
                        saldos[(artigo.Id, armazemId)] = saldo;
                    }
                    var restante = saldo.Quantidade - quantidade;
                    if (restante < 0 && !artigo.PermiteStockNegativo && !permitirNegativoGlobal)
                        throw new RegraNegocioException(
                            $"Stock insuficiente de {artigo.Nome} em {nomesArmazens[armazemId]}: disponível {saldo.Quantidade:0.###} {artigo.UnidadeMedida.Codigo}, " +
                            $"necessário {quantidade:0.###} {artigo.UnidadeMedida.Codigo}. Registe a entrada de stock ou peça autorização.");
                    saldo.Quantidade = restante;
                    custos[item.Id] = custos.GetValueOrDefault(item.Id) + quantidade * artigo.CustoMedio;
                    db.MovimentosStock.Add(new MovimentoStock
                    {
                        ArtigoId = artigo.Id,
                        ArmazemId = armazemId,
                        Tipo = tipo,
                        Quantidade = -quantidade,
                        CustoUnitario = artigo.CustoMedio,
                        OrigemTipo = origem,
                        OrigemId = item.Id,
                        Motivo = motivo,
                        UtilizadorId = actual.Id,
                        DataUtc = agora,
                    });
                }
            }
        }
        return custos;
    }

    /// <summary>
    /// Estorno de uma venda: cada saída de venda dos itens do pedido gera uma entrada de sinal contrário
    /// (EstornoVenda, mesma origem) e repõe o saldo. Os movimentos originais nunca são alterados.
    /// Com estornos parciais, a saída está toda na linha vendida: cada linha devolvida (ItemOrigemId) repõe a sua parte e a
    /// vendida só o que ainda lhe resta. Os itens têm de estar gravados.
    /// </summary>
    public async Task EstornarVendaAsync(Pedido pedido, string motivo)
    {
        if (!pedido.StockBaixado)
            return;
        // Linha onde está a saída: a própria ou, na parte devolvida, a linha vendida.
        var itens = pedido.Itens.Select(i => (int?)(i.ItemOrigemId ?? i.Id)).Distinct().ToList();
        var partes = (await db.PedidoItens.AsNoTracking().Where(i => itens.Contains(i.ItemOrigemId))
                .Select(i => new { Origem = i.ItemOrigemId!.Value, i.Quantidade }).ToListAsync())
            .GroupBy(x => x.Origem).ToDictionary(g => g.Key, g => g.Select(x => x.Quantidade).ToList());
        var emVigor = partes.Count == 0 ? [] : await db.PedidoItens.AsNoTracking().Where(i => itens.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Quantidade);
        var saidas = await db.MovimentosStock.AsNoTracking()
            .Where(m => (m.Tipo == TipoMovimentoStock.SaidaVenda || m.Tipo == TipoMovimentoStock.ConsumoInterno)
                        && m.OrigemTipo == OrigemPedidoItem && itens.Contains(m.OrigemId))
            .ToListAsync();
        var agora = relogio.GetUtcNow().UtcDateTime;
        foreach (var (saida, item) in pedido.Itens.SelectMany(i => saidas.Where(s => s.OrigemId == (i.ItemOrigemId ?? i.Id)).Select(s => (s, i))))
        {
            var quantidade = -saida.Quantidade; // a saída é negativa
            if (partes.TryGetValue(saida.OrigemId!.Value, out var devolvidas))
            {
                var total = emVigor[saida.OrigemId.Value] + devolvidas.Sum();
                quantidade = item.ItemOrigemId is null
                    ? quantidade - devolvidas.Sum(q => Parte(quantidade, q, total))
                    : Parte(quantidade, item.Quantidade, total);
            }
            if (quantidade <= 0) continue;
            var saldo = await db.StockSaldos.FirstAsync(s => s.ArtigoId == saida.ArtigoId && s.ArmazemId == saida.ArmazemId);
            saldo.Quantidade += quantidade;
            db.MovimentosStock.Add(new MovimentoStock
            {
                ArtigoId = saida.ArtigoId,
                ArmazemId = saida.ArmazemId,
                Tipo = saida.Tipo == TipoMovimentoStock.ConsumoInterno ? TipoMovimentoStock.EstornoConsumo : TipoMovimentoStock.EstornoVenda,
                Quantidade = quantidade,
                CustoUnitario = saida.CustoUnitario,
                OrigemTipo = OrigemPedidoItem,
                OrigemId = item.Id,
                Motivo = saida.Tipo == TipoMovimentoStock.ConsumoInterno ? $"Consumo interno anulado {pedido.Numero}: {motivo}" : $"Estorno {pedido.Numero}: {motivo}",
                UtilizadorId = actual.Id,
                DataUtc = agora,
            });
        }
        pedido.StockBaixado = false;
    }

    /// <summary>
    /// Nota de crédito com reposição: volta a entrar a parte creditada de cada saída da factura; quando a linha fica toda creditada,
    /// entra o que resta (sem diferenças de arredondamento). As linhas da nota têm de estar gravadas.
    /// </summary>
    public async Task ReporNotaCreditoAsync(Documento factura, Documento nota)
    {
        var origens = nota.Linhas.Select(l => l.LinhaOrigemId).ToList();
        var saidas = await db.MovimentosStock.AsNoTracking()
            .Where(m => m.Tipo == TipoMovimentoStock.SaidaVenda && m.OrigemTipo == OrigemDocumentoLinha && origens.Contains(m.OrigemId)).ToListAsync();
        var anteriores = await db.DocumentoLinhas.AsNoTracking().Where(l => origens.Contains(l.LinhaOrigemId) && l.DocumentoId != nota.Id && l.Documento.Estado == EstadoDocumento.Emitido)
            .Select(l => new { l.LinhaOrigemId, l.Quantidade }).ToListAsync();
        var agora = relogio.GetUtcNow().UtcDateTime;
        foreach (var (linha, saida) in nota.Linhas.SelectMany(l => saidas.Where(s => s.OrigemId == l.LinhaOrigemId).Select(s => (l, s))))
        {
            var total = factura.Linhas.First(l => l.Id == linha.LinhaOrigemId).Quantidade;
            var ja = anteriores.Where(a => a.LinhaOrigemId == linha.LinhaOrigemId).Select(a => a.Quantidade).ToList();
            var quantidade = ja.Sum() + linha.Quantidade == total
                ? -saida.Quantidade - ja.Sum(q => Parte(-saida.Quantidade, q, total))
                : Parte(-saida.Quantidade, linha.Quantidade, total);
            if (quantidade <= 0) continue;
            var saldo = await db.StockSaldos.FirstAsync(s => s.ArtigoId == saida.ArtigoId && s.ArmazemId == saida.ArmazemId);
            saldo.Quantidade += quantidade;
            db.MovimentosStock.Add(new MovimentoStock
            {
                ArtigoId = saida.ArtigoId, ArmazemId = saida.ArmazemId, Tipo = TipoMovimentoStock.EstornoVenda, Quantidade = quantidade,
                CustoUnitario = saida.CustoUnitario, OrigemTipo = OrigemDocumentoLinha, OrigemId = linha.Id,
                Motivo = $"Nota de crédito {nota.Numero} da factura {factura.Numero}", UtilizadorId = actual.Id, DataUtc = agora,
            });
        }
    }

    private static decimal Parte(decimal saida, decimal quantidade, decimal total) => decimal.Round(saida * quantidade / total, 3, MidpointRounding.AwayFromZero);

    /// <summary>Quantidade da linha da receita convertida para a unidade de stock do artigo.</summary>
    private static decimal Converter(decimal quantidade, UnidadeMedida unidade, Artigo artigo)
    {
        if (unidade.Dimensao != artigo.UnidadeMedida.Dimensao)
            throw new RegraNegocioException(
                $"A ficha técnica usa {unidade.Codigo} para {artigo.Nome}, que é gerido em {artigo.UnidadeMedida.Codigo}: unidades incompatíveis.");
        return quantidade * unidade.FactorParaBase / artigo.UnidadeMedida.FactorParaBase;
    }
}
