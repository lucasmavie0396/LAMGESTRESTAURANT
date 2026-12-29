using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Vendas;

/// <summary>Produto de uma conta aberta, na cópia que o tablet guarda para consultar sem servidor.</summary>
public record ItemContaCopia(string NomeProduto, decimal Quantidade, decimal Total, string? Observacoes, string? Acompanhamentos, bool Enviado);

/// <summary>Conta de mesa aberta, na cópia que o tablet guarda para consultar sem servidor.</summary>
public record ContaCopia(int Id, string Numero, int MesaId, string MesaNome, int ContaMesa, string? NomeEntrega, decimal Total, decimal EmDivida,
    IReadOnlyList<ItemContaCopia> Itens);

public record CopiaPos(DateTime GeradaEmUtc, IReadOnlyList<ContaCopia> Contas);

/// <summary>Pedido anotado no tablet enquanto o servidor não respondia, já revisto pelo utilizador.</summary>
public record LancarEspera(
    int MesaId,
    /// <summary>Conta aberta a que se juntam os produtos; vazio = abrir a mesa.</summary>
    int? PedidoId,
    [Required(ErrorMessage = "Indique os produtos."), MinLength(1, ErrorMessage = "Indique os produtos."), MaxLength(200, ErrorMessage = "Demasiados produtos num só pedido.")]
    IReadOnlyList<NovoItem> Itens,
    [StringLength(150, ErrorMessage = "O nome não pode exceder 150 caracteres.")] string? NomeEntrega = null,
    /// <summary>Confirma o uso de uma mesa reservada.</summary>
    bool ConfirmarMesaReservada = false,
    /// <summary>Quando e por quem foi anotado (só para a auditoria).</summary>
    DateTime? AnotadoEmUtc = null,
    int? AnotadoPorId = null,
    int? TerminalId = null);

/// <summary>Pedido em espera lançado. Aviso: ficou lançado, mas não seguiu para a cozinha/bar.</summary>
public record EsperaLancada(PedidoDto Pedido, string? Aviso);

public partial class ServicoPedidos
{
    /// <summary>Contas de mesa abertas que este utilizador pode ver, com os produtos.</summary>
    public async Task<CopiaPos> CopiaAsync(CancellationToken ct)
    {
        var q = db.Pedidos.AsNoTracking().Where(p => p.Estado == EstadoPedido.Aberto && p.Tipo == TipoPedido.Mesa && p.MesaId != null);
        if (!VeMesasDeOutros)
            q = q.Where(p => p.UtilizadorResponsavelId == null || p.UtilizadorResponsavelId == actual.Id);
        var contas = await q.OrderBy(p => p.MesaId).ThenBy(p => p.ContaMesa)
            .Select(p => new ContaCopia(p.Id, p.Numero, p.MesaId!.Value, p.Mesa!.Nome, p.ContaMesa, p.NomeEntrega ?? (p.Cliente != null ? p.Cliente.Nome : null),
                p.Total, p.Total - p.TotalPago,
                p.Itens.Where(i => !i.Cancelado).OrderBy(i => i.Id)
                    .Select(i => new ItemContaCopia(i.NomeProduto, i.Quantidade, i.Total, i.Observacoes, i.Acompanhamentos, i.EstadoCozinha != EstadoItemCozinha.NaoEnviado)).ToList()))
            .ToListAsync(ct);
        return new CopiaPos(Agora, contas);
    }

    /// <summary>
    /// Lança um pedido em espera: abre a mesa ou junta os produtos à conta indicada, tudo ou nada, e envia para a cozinha/bar.
    /// Preços, stock e permissões são os de agora. A mesma chave nunca lança duas vezes: devolve a conta onde ficou.
    /// Uma recusa significa sempre que nada foi lançado; uma falha só no envio vem no aviso.
    /// </summary>
    public async Task<EsperaLancada> LancarEsperaAsync(LancarEspera dados, string? chaveIdempotencia)
    {
        var chave = ValidarChave(chaveIdempotencia);
        var lancado = await db.LancamentosEspera.Where(l => l.Chave == chave).Select(l => (int?)l.PedidoId).FirstOrDefaultAsync()
                      ?? await db.Pedidos.Where(p => p.IdempotencyKey == chave).Select(p => (int?)p.Id).FirstOrDefaultAsync();
        if (lancado is int existente)
            return await EnviarEsperaAsync(await ObterAsync(existente));

        if (dados.PedidoId is not int pedidoId)
        {
            var (novo, _) = await CriarAsync(new NovoPedido(TipoPedido.Mesa, dados.MesaId, null, null, 0, null, null, null,
                dados.ConfirmarMesaReservada, dados.Itens, dados.NomeEntrega, TerminalId: dados.TerminalId), chave);
            AuditarEspera(novo.Id, novo.Numero, dados);
            await db.SaveChangesAsync();
            return await EnviarEsperaAsync(novo);
        }

        var terminalId = dados.TerminalId ?? aparelhoActual.Aparelho?.TerminalId;
        await Caixa.DiaVenda.VerificarAsync(db, config, relogio, terminalId, utilizadores);
        await using (var transacao = await db.Database.BeginTransactionAsync())
        {
            var versao = await db.Pedidos.AsNoTracking().Where(p => p.Id == pedidoId).Select(p => p.RowVersion).FirstOrDefaultAsync()
                         ?? throw new NaoEncontradoException("Pedido não encontrado.");
            var pedido = await CarregarAbertoAsync(pedidoId, versao);
            if (pedido.MesaId != dados.MesaId)
                throw new RegraNegocioException($"A conta {pedido.Numero} já não está nesta mesa. Reveja o pedido em espera.");
            var novos = await AdicionarItensInterno(pedido, dados.Itens, terminalId);
            CalculoPedido.Recalcular(pedido);
            db.LancamentosEspera.Add(new LancamentoEspera { Chave = chave, PedidoId = pedidoId, UtilizadorId = actual.Id, DataUtc = Agora });
            AuditarEspera(pedidoId, pedido.Numero, dados);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
            {
                // O mesmo pedido em espera chegou duas vezes ao mesmo tempo: a repetição encontra-o já lançado.
                throw new ConflitoException("Este pedido em espera já está a ser lançado. Tente de novo.");
            }
            foreach (var i in novos)
                Historico(pedido, "item.adicionar", null, null, $"{i.Quantidade:0.###} × {i.NomeProduto}{(i.Acompanhamentos is null ? "" : $" ({i.Acompanhamentos})")} · anotado sem servidor", i.Id);
            await db.SaveChangesAsync();
            await transacao.CommitAsync();
        }
        await notificador.PedidoAlteradoAsync(pedidoId, false);
        await notificador.MesasAlteradasAsync();
        return await EnviarEsperaAsync(await ObterAsync(pedidoId));
    }

    private void AuditarEspera(int pedidoId, string numero, LancarEspera dados) =>
        auditoria.Registar("pedido.espera", "Pedido", pedidoId, new { Numero = numero, dados.AnotadoEmUtc, dados.AnotadoPorId, Produtos = dados.Itens.Count });

    private async Task<EsperaLancada> EnviarEsperaAsync(PedidoDto pedido)
    {
        if (pedido.Estado != EstadoPedido.Aberto || !pedido.Itens.Any(i => !i.Cancelado && i.EstadoCozinha == EstadoItemCozinha.NaoEnviado))
            return new EsperaLancada(pedido, null);
        try
        {
            return new EsperaLancada(await EnviarCozinhaAsync(pedido.Id, pedido.RowVersion), null);
        }
        catch (Exception ex) when (ex is RegraNegocioException or ConflitoException or DbUpdateException)
        {
            // Já está lançado: não pode parecer uma recusa (o tablet voltaria a pô-lo em espera).
            return new EsperaLancada(pedido, $"O pedido {pedido.Numero} ficou lançado, mas não foi enviado para a cozinha/bar. Abra a conta e envie-o.");
        }
    }
}
