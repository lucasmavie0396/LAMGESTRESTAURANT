using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Vendas;

public partial class ServicoPedidos
{
    /// <summary>
    /// «Separar a conta» de uma mesa: os produtos escolhidos (toda a linha ou parte da quantidade) saem desta conta para
    /// <list type="bullet">
    /// <item>uma conta à parte, sem mesa (tipo Balcão, «Separada da mesa X»), para um cliente pagar já o que consumiu; ou</item>
    /// <item>outra mesa (exige transferir mesas): livre, abre-se lá uma conta nova; ocupada, os produtos entram na conta dela.</item>
    /// </list>
    /// Os produtos mantêm o preço, o estado na cozinha e os acompanhamentos; os totais das duas contas são recalculados aqui
    /// (promoções incluídas) e o desconto da conta divide-se na proporção do que sai. Não se separa tudo (use transferir ou
    /// juntar) nem o que deixe a conta com menos do que já foi pago. O stock só sai no pagamento, por isso não muda.
    /// Idempotente pelo cabeçalho Idempotency-Key quando cria uma conta; a RowVersion lida impede separar duas vezes.
    /// </summary>
    public async Task<(ResultadoSeparacao Resultado, bool Criada)> SepararAsync(int id, SepararConta dados, string? chaveIdempotencia)
    {
        var chave = ValidarChave(chaveIdempotencia);
        if (await db.Pedidos.Where(p => p.IdempotencyKey == chave).Select(p => (int?)p.Id).FirstOrDefaultAsync() is int existente)
            return (new ResultadoSeparacao(await ObterAsync(id), await ObterAsync(existente)), false);
        if (dados.MesaDestinoId is not null && !actual.TemPermissao(Permissoes.PosTransferirMesa))
            throw new AcessoNegadoException("Não tem permissão para passar produtos para outra mesa.");
        if (dados.Linhas.GroupBy(l => l.ItemId).Any(g => g.Count() > 1))
            throw new RegraNegocioException("O mesmo produto aparece duas vezes na separação.");
        if (dados.Linhas.Any(l => !CalculoPedido.QuantidadeValida(l.Quantidade)))
            throw new RegraNegocioException("A quantidade deve ser positiva, até 999 e com 3 casas decimais no máximo.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        var origem = await CarregarAbertoAsync(id, dados.RowVersion);
        if (origem.Tipo != TipoPedido.Mesa || origem.MesaId is not int mesaOrigemId)
            throw new RegraNegocioException("Só se separam contas de mesas.");
        if (dados.MesaDestinoId == mesaOrigemId)
            throw new RegraNegocioException("A mesa de destino é a mesma.");
        var mesaOrigem = await db.Mesas.FirstAsync(m => m.Id == mesaOrigemId);

        var activos = origem.Itens.Where(i => !i.Cancelado).ToList();
        var escolhidos = new List<(PedidoItem Item, decimal Quantidade)>();
        foreach (var linha in dados.Linhas)
        {
            var item = activos.FirstOrDefault(i => i.Id == linha.ItemId)
                       ?? throw new RegraNegocioException("Um dos produtos já não está nesta conta. Actualize a conta e tente de novo.");
            if (linha.Quantidade > item.Quantidade)
                throw new RegraNegocioException($"«{item.NomeProduto}»: só há {item.Quantidade:0.###} na conta.");
            escolhidos.Add((item, linha.Quantidade));
        }
        if (escolhidos.All(e => e.Quantidade == e.Item.Quantidade) && escolhidos.Count == activos.Count)
            throw new RegraNegocioException(dados.MesaDestinoId is null
                ? "Escolheu todos os produtos: receba a conta inteira em vez de a separar."
                : "Escolheu todos os produtos: use «Transferir» ou «Juntar» para mudar a conta inteira de mesa.");

        // Opções de acompanhamento das linhas que se dividem (a linha nova leva uma cópia).
        var aDividir = escolhidos.Where(e => e.Quantidade < e.Item.Quantidade).Select(e => e.Item.Id).ToList();
        var opcoes = aDividir.Count == 0 ? [] : await db.PedidoItensAcompanhamentos.Where(o => aDividir.Contains(o.PedidoItemId)).ToListAsync();

        var subtotalAntes = origem.Subtotal;
        var (destino, mesaDestino, criada) = await DestinoSeparacaoAsync(origem, mesaOrigem, dados, chave);

        var movidos = new List<string>();
        foreach (var (item, quantidade) in escolhidos)
        {
            // A linha inteira muda de conta no próprio produto (chave e navegação, como em «Juntar»): o EF vê a mudança de
            // conta, e não um produto órfão. Com parte da quantidade, a linha nova leva o que sai.
            var inteira = quantidade == item.Quantidade;
            if (!inteira) item.Quantidade -= quantidade;
            var paraDestino = inteira ? item : CopiarLinha(item, quantidade, opcoes.Where(o => o.PedidoItemId == item.Id));
            paraDestino.PedidoId = destino.Id;
            paraDestino.Pedido = destino;
            if (inteira) origem.Itens.Remove(item);
            destino.Itens.Add(paraDestino);
            movidos.Add($"{quantidade:0.###} × {item.NomeProduto}");
        }

        CalculoPedido.Recalcular(origem);
        // O desconto da conta acompanha os produtos, na proporção do valor que sai (o resto fica na origem).
        if (origem.Desconto > 0 && subtotalAntes > 0)
        {
            var parte = CalculoPedido.Arredondar(origem.Desconto * (subtotalAntes - origem.Subtotal) / subtotalAntes);
            parte = Math.Min(parte, origem.Desconto);
            origem.Desconto -= parte;
            destino.Desconto += parte;
            CalculoPedido.Recalcular(origem);
        }
        CalculoPedido.Recalcular(destino);
        if (origem.Total < origem.TotalPago)
            throw new RegraNegocioException(
                $"A conta da mesa {mesaOrigem.Nome} já tem {origem.TotalPago:N2} pagos: o que fica nela não pode valer menos do que isso.");

        var motivo = Limpar(dados.Motivo);
        var paraOnde = mesaDestino is null ? $"conta à parte {destino.Numero}" : $"mesa {mesaDestino.Nome} (conta {destino.Numero})";
        var lista = string.Join(", ", movidos);
        Historico(origem, "separar", mesaOrigem.Nome, mesaDestino?.Nome, $"Para a {paraOnde}: {lista}" + (motivo is null ? "" : $". Motivo: {motivo}"));
        await db.SaveChangesAsync();
        Historico(destino, criada ? "criar" : "separar", mesaOrigem.Nome, mesaDestino?.Nome,
            $"Da mesa {mesaOrigem.Nome} (conta {origem.Numero}): {lista}" + (motivo is null ? "" : $". Motivo: {motivo}"));
        auditoria.Registar("pedido.separar", "Pedido", origem.Id, new
        {
            De = origem.Numero, Mesa = mesaOrigem.Nome, Para = destino.Numero, MesaPara = mesaDestino?.Nome,
            Produtos = lista, ValorSeparado = destino.Total, FicaNaOrigem = origem.Total, Motivo = motivo,
        });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();

        await notificador.PedidoAlteradoAsync(origem.Id, true);
        await notificador.PedidoAlteradoAsync(destino.Id, true);
        await notificador.MesasAlteradasAsync();
        return (new ResultadoSeparacao(await ObterAsync(origem.Id), await ObterAsync(destino.Id)), criada);
    }

    /// <summary>Conta que recebe os produtos: à parte (sem mesa), nova noutra mesa livre, ou a aberta da mesa ocupada.</summary>
    private async Task<(Pedido Destino, Mesa? Mesa, bool Criada)> DestinoSeparacaoAsync(Pedido origem, Mesa mesaOrigem, SepararConta dados, string chave)
    {
        Mesa? mesa = null;
        if (dados.MesaDestinoId is int mesaId)
        {
            mesa = await db.Mesas.FirstOrDefaultAsync(m => m.Id == mesaId) ?? throw new RegraNegocioException("Mesa inexistente.");
            // Mesa ocupada: os produtos entram na conta aberta dela (lida agora, dentro da transacção; a origem é que traz versão).
            var aberta = await db.Pedidos.Where(p => p.MesaId == mesaId && p.Estado == EstadoPedido.Aberto)
                .Select(p => new { p.Id, p.RowVersion }).FirstOrDefaultAsync();
            if (aberta is not null)
                return (await CarregarAbertoAsync(aberta.Id, aberta.RowVersion), mesa, false);
            mesa = await PrepararMesaAsync(mesaId, confirmarReservada: true);
        }
        else
        {
            await Caixa.DiaVenda.VerificarAsync(db, config, relogio, dados.TerminalId ?? aparelhoActual.Aparelho?.TerminalId, utilizadores);
        }

        var nova = new Pedido
        {
            Tipo = mesa is null ? TipoPedido.Balcao : TipoPedido.Mesa,
            MesaId = mesa?.Id,
            ZonaId = mesa?.ZonaId ?? origem.ZonaId,
            TabelaPrecoId = mesa is null ? origem.TabelaPrecoId : await TabelaDaZonaAsync(mesa.ZonaId),
            NumeroPessoas = mesa is null ? 1 : 0,
            GarcomId = origem.GarcomId,
            UtilizadorResponsavelId = actual.Id,
            IdempotencyKey = chave,
            Observacoes = $"Separada da mesa {mesaOrigem.Nome} (conta {origem.Numero})",
            Numero = await numeracao.ProximoAsync(ServicoNumeracao.SeriePedidos),
        };
        db.Pedidos.Add(nova);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (mesa is not null && ex is not DbUpdateConcurrencyException)
        {
            throw new ConflitoException($"A mesa {mesa.Nome} já tem um pedido aberto.");
        }
        return (nova, mesa, true);
    }

    /// <summary>Linha nova com parte da quantidade: mesmo produto, preço, imposto, promoção, acompanhamentos e estado na cozinha.</summary>
    private static PedidoItem CopiarLinha(PedidoItem item, decimal quantidade, IEnumerable<PedidoItemAcompanhamento> opcoes) => new()
    {
        ProdutoId = item.ProdutoId,
        NomeProduto = item.NomeProduto,
        PrecoUnitario = item.PrecoUnitario,
        PrecoIndicado = item.PrecoIndicado,
        TaxaImpostoPercentagem = item.TaxaImpostoPercentagem,
        Unidade = item.Unidade,
        Quantidade = quantidade,
        Observacoes = item.Observacoes,
        PromocaoId = item.PromocaoId,
        PromocaoTipo = item.PromocaoTipo,
        PromocaoValor = item.PromocaoValor,
        PromocaoLeve = item.PromocaoLeve,
        PromocaoPague = item.PromocaoPague,
        Acompanhamentos = item.Acompanhamentos,
        OpcoesAcompanhamento = opcoes.Select(o => new PedidoItemAcompanhamento { OpcaoAcompanhamentoId = o.OpcaoAcompanhamentoId, Nome = o.Nome }).ToList(),
        EnviaCozinha = item.EnviaCozinha,
        EstadoCozinha = item.EstadoCozinha,
        EnviadoCozinhaEmUtc = item.EnviadoCozinhaEmUtc,
        ProntoEmUtc = item.ProntoEmUtc,
    };
}
