using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Vendas;

public partial class ServicoPagamentos
{
    /// <summary>
    /// Estorno parcial: o cliente devolve alguns produtos (a linha toda ou parte da quantidade) de um pedido pago.
    /// Os produtos devolvidos passam para um pedido novo, já «Estornado» e ligado a este (<see cref="Pedido.PedidoOrigemId"/>); este
    /// continua pago, com o que o cliente ficou. Assim as vendas, o IVA, os produtos e os estornos dos relatórios ficam certos com
    /// as mesmas regras do estorno total:
    /// - é emitida a nota de crédito dessas linhas da VD, e é ela que diz o valor a devolver (desconto do pedido incluído);
    /// - o valor sai com um movimento «Reembolso» na sessão de caixa aberta do operador;
    /// - a parte dos pagamentos que corresponde ao devolvido passa para o pedido novo, na sessão e no método em que foi paga:
    ///   os totais das sessões (mesmo fechadas) não mudam;
    /// - o stock é reposto, salvo se o produto já não se aproveita; os pontos de fidelização diminuem na proporção.
    /// Não serve para devolver tudo nem a taxa de entrega: para isso há o estorno total.
    /// </summary>
    public async Task<(ResultadoDevolucao Resultado, bool Criado)> DevolverAsync(int pedidoId, DevolverProdutos dados, string? chaveIdempotencia)
    {
        if (!actual.TemPermissao(Permissoes.PagamentosAnular))
            throw new AcessoNegadoException("Não tem permissão para estornar pedidos.");
        var chave = ServicoPedidos.ValidarChave(chaveIdempotencia);
        if (await db.Pedidos.AsNoTracking().Where(p => p.IdempotencyKey == chave).Select(p => new { p.Id, p.PedidoOrigemId }).FirstOrDefaultAsync() is { } existente)
            return existente.PedidoOrigemId == pedidoId
                ? (await ResultadoDevolucaoAsync(pedidoId, existente.Id), false)
                : throw new ConflitoException("Esta chave já foi usada noutro pedido.");
        if (dados.Linhas.GroupBy(l => l.ItemId).Any(g => g.Count() > 1))
            throw new RegraNegocioException("O mesmo produto aparece duas vezes na devolução.");
        if (dados.Linhas.Any(l => !CalculoPedido.QuantidadeValida(l.Quantidade)))
            throw new RegraNegocioException("A quantidade deve ser positiva, até 999 e com 3 casas decimais no máximo.");

        var motivo = dados.Motivo.Trim();
        int devolucaoId;
        await using (var transacao = await db.Database.BeginTransactionAsync())
        {
            var pedido = await db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == pedidoId)
                         ?? throw new NaoEncontradoException("Pedido não encontrado.");
            db.VerificarVersao(pedido, dados.RowVersion);
            if (pedido.Estado != EstadoPedido.Pago)
                throw new RegraNegocioException(pedido.Estado == EstadoPedido.Estornado ? "O pedido já foi estornado." : "Só se devolvem produtos de pedidos pagos.");
            var pagamentos = await db.Pagamentos.Include(p => p.MetodoPagamento)
                .Where(p => p.PedidoId == pedidoId && p.Estado == EstadoPagamento.Valido).OrderBy(p => p.Id).ToListAsync();
            if (pagamentos.Any(p => p.MetodoPagamento.Codigo == Facturacao.ServicoDocumentos.CodigoFacturaCredito))
                throw new RegraNegocioException("Este pedido foi facturado a crédito: corrija-o com uma nota de crédito em Facturação.");

            var activos = pedido.Itens.Where(i => !i.Cancelado).ToList();
            var escolhidos = new List<(PedidoItem Item, decimal Quantidade)>();
            foreach (var l in dados.Linhas)
            {
                var item = activos.FirstOrDefault(i => i.Id == l.ItemId)
                           ?? throw new RegraNegocioException("Um dos produtos já não está neste pedido. Actualize e tente de novo.");
                if (l.Quantidade > item.Quantidade)
                    throw new RegraNegocioException($"«{item.NomeProduto}»: só há {item.Quantidade:0.###} no pedido.");
                escolhidos.Add((item, l.Quantidade));
            }
            if (escolhidos.Count == activos.Count && escolhidos.All(e => e.Quantidade == e.Item.Quantidade))
                throw new RegraNegocioException("Escolheu todos os produtos: estorne o pedido todo.");

            var sessao = await db.SessoesCaixa.FirstOrDefaultAsync(s => s.Id == dados.SessaoCaixaId)
                         ?? throw new RegraNegocioException("Sessão de caixa inexistente.");
            await caixa.GarantirSessaoOperavelAsync(sessao);
            var metodo = await db.MetodosPagamento.FirstOrDefaultAsync(m => m.Id == dados.MetodoPagamentoId && m.Activo)
                         ?? throw new RegraNegocioException("Método de reembolso inexistente ou inactivo.");
            if (metodo.Codigo is Facturacao.ServicoDocumentos.CodigoFacturaCredito or Reservas.ServicoSinais.CodigoMetodo)
                throw new RegraNegocioException($"Não se reembolsa com {metodo.Nome}: escolha outro método.");

            // Nota de crédito: as linhas da VD seguem os produtos que o pedido tinha quando foi pago, pela ordem de lançamento
            // (os que já foram devolvidos inteiros estão nos pedidos de devolução).
            var agora = relogio.GetUtcNow().UtcDateTime;
            var daVenda = activos.Select(i => i.Id)
                .Concat(await db.PedidoItens.Where(i => i.Pedido.PedidoOrigemId == pedidoId && i.ItemOrigemId == null && !i.Cancelado).Select(i => i.Id).ToListAsync())
                .Order().ToList();
            var credito = await documentos.CreditarProdutosAsync(pedidoId,
                [.. escolhidos.Select(e => (daVenda.IndexOf(e.Item.Id) + 1, e.Item.ProdutoId, e.Item.Quantidade, e.Quantidade))], daVenda.Count, motivo, agora);
            var valor = credito.Nota.Total;
            if (valor <= 0)
                throw new RegraNegocioException("Os produtos escolhidos não têm valor a devolver.");
            if (valor >= pedido.TotalPago)
                throw new RegraNegocioException("O que fica no pedido não tem valor: estorne o pedido todo.");
            if (metodo.ContaNaGaveta && valor > await caixa.EsperadoNoMetodoAsync(sessao, metodo.Id))
                throw new RegraNegocioException($"Não há {metodo.Nome} suficiente na gaveta para reembolsar {valor:N2}.");

            var devolucao = new Pedido
            {
                Numero = await numeracao.ProximoAsync(ServicoNumeracao.SeriePedidos),
                IdempotencyKey = chave,
                PedidoOrigemId = pedido.Id,
                Tipo = pedido.Tipo, Estado = EstadoPedido.Estornado, EstadoEntrega = pedido.EstadoEntrega,
                MesaId = pedido.MesaId, ContaMesa = pedido.ContaMesa, ZonaId = pedido.ZonaId, TabelaPrecoId = pedido.TabelaPrecoId,
                ClienteId = pedido.ClienteId, GarcomId = pedido.GarcomId, EstafetaId = pedido.EstafetaId,
                UtilizadorResponsavelId = pedido.UtilizadorResponsavelId, SessaoCaixaId = pedido.SessaoCaixaId,
                NomeEntrega = pedido.NomeEntrega, ContactoEntrega = pedido.ContactoEntrega, EnderecoEntrega = pedido.EnderecoEntrega,
                FechadoEmUtc = pedido.FechadoEmUtc, CanceladoEmUtc = agora, CanceladoPorId = actual.Id, MotivoCancelamento = motivo,
                Impostos = credito.Nota.Iva, Total = valor, TotalPago = valor, StockBaixado = pedido.StockBaixado,
            };
            db.Pedidos.Add(devolucao);

            // Opções de acompanhamento das linhas que se dividem (a linha nova leva uma cópia).
            var aDividir = escolhidos.Where(e => e.Quantidade < e.Item.Quantidade).Select(e => e.Item.Id).ToList();
            var opcoes = aDividir.Count == 0 ? [] : await db.PedidoItensAcompanhamentos.Where(o => aDividir.Contains(o.PedidoItemId)).ToListAsync();
            foreach (var ((item, quantidade), n) in escolhidos.Select((e, n) => (e, n)))
            {
                var linhaNota = credito.Nota.Linhas[n].Total;
                // Desconto do pedido que cabe a esta linha (o que a VD tem a menos do que o produto).
                var descontoLinha = item.Total - credito.ValorAntes[n];
                if (quantidade == item.Quantidade)
                {
                    pedido.Itens.Remove(item);
                    item.PedidoId = devolucao.Id;
                    item.Pedido = devolucao;
                    devolucao.Itens.Add(item);
                    devolucao.Desconto += descontoLinha;
                    continue;
                }
                var parte = ServicoPedidos.CopiarLinha(item, quantidade, opcoes.Where(o => o.PedidoItemId == item.Id));
                var proporcao = quantidade / item.Quantidade;
                // O total da linha devolvida é o da nota de crédito mais a sua parte do desconto: as somas batem sempre certo.
                var desconto = Math.Clamp(CalculoPedido.Arredondar(item.Total * proporcao) - linhaNota, 0m, descontoLinha);
                parte.ItemOrigem = item;
                parte.Total = linhaNota + desconto;
                parte.Desconto = CalculoPedido.Arredondar(item.Desconto * proporcao);
                parte.ValorImposto = CalculoPedido.Arredondar(item.ValorImposto * proporcao);
                item.Quantidade -= quantidade;
                item.Total -= parte.Total;
                item.Desconto -= parte.Desconto;
                item.ValorImposto -= parte.ValorImposto;
                devolucao.Itens.Add(parte);
                devolucao.Desconto += desconto;
            }
            credito.Nota.Pedido = devolucao;
            devolucao.Subtotal = valor + devolucao.Desconto;
            var pagoAntes = pedido.TotalPago;
            pedido.Subtotal -= devolucao.Subtotal;
            pedido.Desconto -= devolucao.Desconto;
            pedido.Impostos = Math.Max(0m, pedido.Impostos - devolucao.Impostos);
            pedido.Total -= valor;
            pedido.TotalPago -= valor;
            pedido.AlteradoEmUtc = agora;
            await db.SaveChangesAsync();

            await PassarPagamentosAsync(pagamentos, devolucao, valor, metodo, $"Devolução {pedido.Numero}: {motivo}");
            db.MovimentosCaixa.Add(new MovimentoCaixa
            {
                SessaoCaixaId = sessao.Id, Tipo = TipoMovimentoCaixa.Reembolso, MetodoPagamentoId = metodo.Id, Valor = valor,
                Motivo = $"Devolução {pedido.Numero}: {motivo}", UtilizadorId = actual.Id!.Value, DataUtc = agora,
            });
            sessao.AlteradoEmUtc = agora;
            if (dados.ReporStock)
                await stock.EstornarVendaAsync(devolucao, motivo);
            await fidelizacao.EstornarParteAsync(pedido, pagoAntes);

            var lista = string.Join(", ", escolhidos.Select(e => $"{e.Quantidade:0.###} × {e.Item.NomeProduto}"));
            pedidos.Historico(pedido, "devolver", null, null, $"{lista}. {metodo.Nome} {valor:N2}, nota de crédito {credito.Nota.Numero}: {motivo}");
            pedidos.Historico(devolucao, "estornar", EstadoPedido.Pago.ToString(), EstadoPedido.Estornado.ToString(), $"Devolução do pedido {pedido.Numero}: {lista}");
            auditoria.Registar("pedido.devolver", "Pedido", pedido.Id, new
            {
                pedido.Numero, Devolucao = devolucao.Numero, Produtos = lista, Valor = valor, TotalAntes = pagoAntes, TotalDepois = pedido.TotalPago,
                Metodo = metodo.Codigo, SessaoCaixa = sessao.Id, NotaCredito = credito.Nota.Numero, StockReposto = dados.ReporStock, Motivo = motivo,
            });
            await db.SaveChangesAsync();
            await transacao.CommitAsync();
            devolucaoId = devolucao.Id;
        }
        await notificador.PedidoAlteradoAsync(pedidoId, true);
        return (await ResultadoDevolucaoAsync(pedidoId, devolucaoId), true);
    }

    /// <summary>
    /// Passa para a devolução a parte dos pagamentos que lhe corresponde: primeiro os do método de reembolso, depois os outros.
    /// Cada parte fica na mesma sessão, método e data. As gorjetas ficam no pedido. No Cartão Evento o saldo volta ao cartão que pagou.
    /// </summary>
    private async Task PassarPagamentosAsync(List<Pagamento> pagamentos, Pedido devolucao, decimal valor, MetodoPagamento metodo, string motivo)
    {
        var paraCartao = metodo.Codigo == Cartoes.ServicoCartoes.CodigoMetodo;
        var falta = valor;
        var creditos = new List<(Pagamento De, Pagamento Parte)>();
        foreach (var p in pagamentos.Where(p => !paraCartao || p.MetodoPagamentoId == metodo.Id)
                     .OrderByDescending(p => p.MetodoPagamentoId == metodo.Id).ThenBy(p => p.Gorjeta > 0).ThenBy(p => p.Id))
        {
            if (falta == 0) break;
            // Um pagamento com gorjeta nunca passa inteiro: a gorjeta continua no pedido pago.
            var parte = Math.Min(falta, p.Gorjeta > 0 ? p.Valor - 0.01m : p.Valor);
            if (parte <= 0) continue;
            falta -= parte;
            if (parte == p.Valor)
            {
                p.PedidoId = devolucao.Id;
                p.Pedido = devolucao;
                creditos.Add((p, p));
                continue;
            }
            p.Valor -= parte;
            p.ValorRecebido -= parte;
            var novo = new Pagamento
            {
                PedidoId = devolucao.Id, SessaoCaixaId = p.SessaoCaixaId, MetodoPagamentoId = p.MetodoPagamentoId, Valor = parte, ValorRecebido = parte,
                Referencia = p.Referencia, DataUtc = p.DataUtc, UtilizadorId = p.UtilizadorId, IdempotencyKey = $"{Guid.NewGuid():N}#dev",
            };
            db.Pagamentos.Add(novo);
            creditos.Add((p, novo));
        }
        if (falta > 0)
            throw new RegraNegocioException(paraCartao
                ? "O Cartão Evento não pagou esse valor neste pedido: escolha outro método de reembolso."
                : "Os pagamentos deste pedido não chegam para a devolução: estorne o pedido todo.");
        await db.SaveChangesAsync();
        foreach (var (de, parte) in creditos)
        {
            if (paraCartao)
                await cartoes.CreditarAsync(de, Domain.Cartoes.TipoMovimentoCartao.Estorno, motivo, parte);
            auditoria.Registar("pagamento.devolver", "Pagamento", de.Id, new { Para = devolucao.Numero, parte.Valor, Fica = ReferenceEquals(de, parte) ? 0m : de.Valor });
        }
    }

    private async Task<ResultadoDevolucao> ResultadoDevolucaoAsync(int pedidoId, int devolucaoId)
    {
        var devolucao = await db.Pedidos.AsNoTracking().Where(p => p.Id == devolucaoId).Select(p => new { p.Numero, p.Total }).FirstAsync();
        var nota = await db.Documentos.AsNoTracking().Where(d => d.PedidoId == devolucaoId && d.Tipo == Domain.Facturacao.TipoDocumento.NotaCredito)
            .Select(d => d.Numero).FirstOrDefaultAsync();
        return new ResultadoDevolucao(await pedidos.ObterAsync(pedidoId), devolucao.Numero, devolucao.Total, nota);
    }
}
