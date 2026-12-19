using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Vendas;

/// <summary>Fechar o pedido como consumo interno. Refeição do pessoal exige o funcionário; oferta e «Outro» exigem o motivo.</summary>
public record RegistarConsumoInterno(
    [EnumDataType(typeof(TipoConsumoInterno), ErrorMessage = "Tipo de consumo interno inválido.")] TipoConsumoInterno Tipo,
    int? FuncionarioId,
    [StringLength(150, ErrorMessage = "O nome tem no máximo 150 caracteres.")] string? Beneficiario,
    [StringLength(300, ErrorMessage = "O motivo tem no máximo 300 caracteres.")] string? Motivo,
    byte[]? RowVersion);

/// <summary>Consumo interno de um pedido (no PedidoDto).</summary>
public record ConsumoInternoDto(TipoConsumoInterno Tipo, int? FuncionarioId, string? Funcionario, string? Beneficiario, string? Motivo, decimal Custo, string? RegistadoPor);

/// <summary>
/// Consumo interno: o pedido fecha sem pagamento (refeição do pessoal, oferta a cliente, gerência, degustação…).
/// Gasta o stock pela ficha técnica (movimentos ConsumoInterno) e sai na cozinha como uma venda, mas não é venda:
/// não entra no caixa, nas vendas, no IVA nem na facturação. Fica com o valor de venda (Total) e o custo do momento.
/// Anular repõe o stock e passa o pedido a Cancelado, só no dia comercial em que foi registado.
/// </summary>
public class ServicoConsumoInterno(
    IAppDbContext db,
    IUtilizadorActual actual,
    IAuditoria auditoria,
    INotificador notificador,
    ServicoPedidos pedidos,
    ServicoBaixaStock stock,
    ConfiguracoesSistema config,
    Impressao.IFilaImpressao impressao,
    TimeProvider relogio)
{
    public static string Descrever(TipoConsumoInterno tipo) => tipo switch
    {
        TipoConsumoInterno.RefeicaoPessoal => "Refeição do pessoal",
        TipoConsumoInterno.OfertaCliente => "Oferta a cliente",
        TipoConsumoInterno.Gerencia => "Consumo da gerência",
        TipoConsumoInterno.Degustacao => "Degustação / prova",
        _ => "Outro",
    };

    public async Task<(PedidoDto Pedido, bool Criado)> RegistarAsync(int pedidoId, RegistarConsumoInterno dados, string? chaveIdempotencia)
    {
        if (!actual.TemPermissao(Permissoes.PosConsumoInterno))
            throw new AcessoNegadoException("Não tem permissão para registar consumo interno.");
        var chave = ServicoPedidos.ValidarChave(chaveIdempotencia);
        if (await db.Pedidos.AsNoTracking().Where(p => p.ChaveConsumo == chave).Select(p => (int?)p.Id).FirstOrDefaultAsync() is int existente)
            return existente == pedidoId
                ? (await pedidos.ObterAsync(pedidoId), false)
                : throw new ConflitoException("Esta chave de consumo interno já foi usada noutro pedido.");

        var beneficiario = string.IsNullOrWhiteSpace(dados.Beneficiario) ? null : dados.Beneficiario.Trim();
        var motivo = string.IsNullOrWhiteSpace(dados.Motivo) ? null : dados.Motivo.Trim();
        if (dados.Tipo == TipoConsumoInterno.RefeicaoPessoal && dados.FuncionarioId is null)
            throw new RegraNegocioException("Escolha o funcionário da refeição.");
        if (dados.Tipo is TipoConsumoInterno.OfertaCliente or TipoConsumoInterno.Outro && (motivo is null || motivo.Length < 3))
            throw new RegraNegocioException("Indique o motivo (pelo menos 3 caracteres).");

        var agora = relogio.GetUtcNow().UtcDateTime;
        List<int> enviadosAoFechar = [];
        await using (var transacao = await db.Database.BeginTransactionAsync())
        {
            var pedido = await pedidos.CarregarAbertoAsync(pedidoId, dados.RowVersion);
            var itens = pedido.Itens.Where(i => !i.Cancelado).ToList();
            if (itens.Count == 0)
                throw new RegraNegocioException("O pedido não tem itens.");
            if (await db.Pagamentos.AnyAsync(p => p.PedidoId == pedidoId && p.Estado == EstadoPagamento.Valido))
                throw new RegraNegocioException("O pedido tem pagamentos registados. Anule-os antes de o passar a consumo interno.");

            string? funcionario = null;
            if (dados.FuncionarioId is int fid)
            {
                funcionario = await db.Funcionarios.Where(f => f.Id == fid && f.Activo).Select(f => f.Nome).FirstOrDefaultAsync()
                              ?? throw new RegraNegocioException("Funcionário inexistente ou inactivo.");
                var limite = await config.DecimalAsync(ChavesConfiguracao.ConsumoLimiteFuncionarioDia);
                if (dados.Tipo == TipoConsumoInterno.RefeicaoPessoal && limite > 0)
                {
                    var hoje = await config.HojeComercialAsync(relogio);
                    var (inicio, fim) = await config.IntervaloUtcAsync(hoje, hoje);
                    var jaConsumido = await db.Pedidos.Where(p => p.Estado == EstadoPedido.ConsumoInterno && p.TipoConsumo == TipoConsumoInterno.RefeicaoPessoal
                            && p.ConsumoFuncionarioId == fid && p.FechadoEmUtc >= inicio && p.FechadoEmUtc < fim)
                        .SumAsync(p => (decimal?)p.Total) ?? 0m;
                    if (jaConsumido + pedido.Total > limite)
                        throw new RegraNegocioException($"{funcionario} passa o limite diário da refeição do pessoal ({limite:N2}): " +
                                                        $"já consumiu {jaConsumido:N2} hoje e este pedido vale {pedido.Total:N2}.");
                }
            }

            pedido.Estado = EstadoPedido.ConsumoInterno;
            pedido.FechadoEmUtc = agora;
            pedido.TipoConsumo = dados.Tipo;
            pedido.ConsumoFuncionarioId = dados.FuncionarioId;
            pedido.ConsumoBeneficiario = beneficiario;
            pedido.MotivoConsumo = motivo;
            pedido.ConsumoRegistadoPorId = actual.Id;
            pedido.ChaveConsumo = chave;
            await pedidos.LibertarMesaAsync(pedido);
            // Ao balcão os talões da cozinha/bar saem ao fechar, como numa venda paga.
            if (pedido.Tipo == TipoPedido.Balcao || pedido.ContaMesa > 0) // conta separada paga logo: o que faltava enviar também segue
                enviadosAoFechar = [.. pedidos.MarcarEnviados(pedido).Select(i => i.Id)];
            pedidos.FinalizarCozinha(pedido);
            var custos = await stock.BaixarConsumoInternoAsync(pedido);
            // Itens sem ficha técnica: o custo de referência do produto.
            var produtoIds = itens.Where(i => !custos.ContainsKey(i.Id)).Select(i => i.ProdutoId).Distinct().ToList();
            var custosProduto = await db.Produtos.AsNoTracking().Where(p => produtoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Custo);
            pedido.CustoConsumo = CalculoPedido.Arredondar(itens.Sum(i =>
                custos.TryGetValue(i.Id, out var c) ? c : i.Quantidade * custosProduto.GetValueOrDefault(i.ProdutoId)));

            var quem = funcionario ?? beneficiario;
            var descricao = Descrever(dados.Tipo) + (quem is null ? "" : $": {quem}") + (motivo is null ? "" : $" ({motivo})");
            pedidos.Historico(pedido, "consumo-interno", EstadoPedido.Aberto.ToString(), EstadoPedido.ConsumoInterno.ToString(), descricao);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
            {
                await transacao.RollbackAsync();
                if (await db.Pedidos.AsNoTracking().AnyAsync(p => p.Id == pedidoId && p.ChaveConsumo == chave))
                    return (await pedidos.ObterAsync(pedidoId), false);
                throw;
            }
            auditoria.Registar("pedido.consumo-interno", "Pedido", pedido.Id, new
            {
                pedido.Numero, Tipo = dados.Tipo.ToString(), Funcionario = funcionario, Beneficiario = beneficiario, Motivo = motivo,
                Valor = pedido.Total, Custo = pedido.CustoConsumo,
            });
            await db.SaveChangesAsync();
            await transacao.CommitAsync();
        }

        await notificador.PedidoAlteradoAsync(pedidoId, true);
        await notificador.MesasAlteradasAsync();
        if (enviadosAoFechar.Count > 0)
            impressao.Enfileirar(new Impressao.ImprimirTaloes(pedidoId, enviadosAoFechar));
        return (await pedidos.ObterAsync(pedidoId), true);
    }

    /// <summary>Anula um consumo interno do dia comercial de hoje: repõe o stock e o pedido fica Cancelado (com o histórico do consumo).</summary>
    public async Task<PedidoDto> AnularAsync(int pedidoId, ComMotivo dados)
    {
        if (!actual.TemPermissao(Permissoes.PosConsumoInterno))
            throw new AcessoNegadoException("Não tem permissão para anular consumo interno.");
        var motivo = dados.Motivo.Trim();
        var agora = relogio.GetUtcNow().UtcDateTime;
        await using var transacao = await db.Database.BeginTransactionAsync();
        var pedido = await db.Pedidos.Include(p => p.Itens).FirstOrDefaultAsync(p => p.Id == pedidoId)
                     ?? throw new NaoEncontradoException("Pedido não encontrado.");
        db.VerificarVersao(pedido, dados.RowVersion);
        if (pedido.Estado != EstadoPedido.ConsumoInterno)
            throw new RegraNegocioException($"O pedido {pedido.Numero} não é um consumo interno.");
        var diaComercial = await config.DiaComercialAsync();
        if (diaComercial(pedido.FechadoEmUtc!.Value) != diaComercial(agora))
            throw new RegraNegocioException("Só se anula um consumo interno no próprio dia comercial.");

        foreach (var item in pedido.Itens.Where(i => !i.Cancelado))
        {
            item.Cancelado = true;
            item.CanceladoEmUtc = agora;
            item.CanceladoPorId = actual.Id;
            item.MotivoCancelamento = motivo;
        }
        await stock.EstornarVendaAsync(pedido, motivo);
        pedido.Estado = EstadoPedido.Cancelado;
        pedido.CanceladoEmUtc = agora;
        pedido.CanceladoPorId = actual.Id;
        pedido.MotivoCancelamento = $"Consumo interno anulado: {motivo}";
        pedido.AlteradoEmUtc = agora;
        pedidos.Historico(pedido, "anular-consumo-interno", EstadoPedido.ConsumoInterno.ToString(), EstadoPedido.Cancelado.ToString(), motivo);
        auditoria.Registar("pedido.anular-consumo-interno", "Pedido", pedido.Id, new { pedido.Numero, Motivo = motivo, Valor = pedido.Total, Custo = pedido.CustoConsumo });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.PedidoAlteradoAsync(pedidoId, false);
        return await pedidos.ObterAsync(pedidoId);
    }
}
