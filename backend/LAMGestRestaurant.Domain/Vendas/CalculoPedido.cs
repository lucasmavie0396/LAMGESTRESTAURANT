using LAMGestRestaurant.Domain.Catalogo;

namespace LAMGestRestaurant.Domain.Vendas;

/// <summary>
/// Regras de cálculo dos totais do pedido. Os preços de venda incluem impostos;
/// o imposto é a parte incluída: total × taxa / (100 + taxa). Arredondamento a 2 casas, meio para cima.
/// O desconto do pedido reduz proporcionalmente o imposto incluído. A taxa de entrega não leva imposto.
/// </summary>
public static class CalculoPedido
{
    public const decimal QuantidadeMaxima = 999m;

    public static decimal Arredondar(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);

    public static decimal ImpostoIncluido(decimal total, decimal percentagem) =>
        percentagem <= 0 ? 0m : Arredondar(total * percentagem / (100m + percentagem));

    public static void CalcularItem(PedidoItem item)
    {
        item.Total = Arredondar(item.PrecoUnitario * item.Quantidade) - item.Desconto;
        item.ValorImposto = ImpostoIncluido(item.Total, item.TaxaImpostoPercentagem);
    }

    public static void Recalcular(Pedido pedido)
    {
        var activos = pedido.Itens.Where(i => !i.Cancelado).ToList();
        AplicarPromocoes(activos);
        foreach (var item in activos)
            CalcularItem(item);

        pedido.Subtotal = activos.Sum(i => i.Total);
        if (pedido.Desconto > pedido.Subtotal)
            pedido.Desconto = pedido.Subtotal;
        var factor = pedido.Subtotal == 0 ? 0m : (pedido.Subtotal - pedido.Desconto) / pedido.Subtotal;
        pedido.Impostos = Arredondar(activos.Sum(i => i.ValorImposto) * factor);
        pedido.Total = pedido.Subtotal - pedido.Desconto + pedido.TaxaEntrega;
    }

    /// <summary>
    /// Desconto das promoções em cada linha, a partir das regras copiadas para o item: preço especial, percentagem e valor por
    /// unidade; «leve X pague Y» pelas quantidades do mesmo produto e promoção no pedido (as unidades oferecidas vão para as
    /// primeiras linhas). Recalcula-se sempre que o pedido muda (quantidades, preços da tabela, cancelamentos).
    /// </summary>
    public static void AplicarPromocoes(IReadOnlyList<PedidoItem> activos)
    {
        foreach (var i in activos.Where(i => i.PromocaoTipo is not null and not TipoPromocao.LeveXPagueY))
        {
            var valor = i.PromocaoValor ?? 0m;
            var porUnidade = i.PromocaoTipo switch
            {
                TipoPromocao.PrecoEspecial => Math.Max(0m, i.PrecoUnitario - valor),
                TipoPromocao.DescontoPercentagem => i.PrecoUnitario * Math.Clamp(valor, 0m, 100m) / 100m,
                _ => Math.Clamp(valor, 0m, i.PrecoUnitario),
            };
            i.Desconto = Arredondar(porUnidade * i.Quantidade);
        }
        foreach (var grupo in activos.Where(i => i.PromocaoTipo == TipoPromocao.LeveXPagueY && i.PromocaoLeve > 0 && i.PromocaoPague >= 0)
                     .GroupBy(i => (i.ProdutoId, i.PromocaoId)))
        {
            var linhas = grupo.OrderBy(i => i.Id == 0 ? int.MaxValue : i.Id).ToList();
            var leve = linhas[0].PromocaoLeve!.Value;
            var pague = Math.Min(linhas[0].PromocaoPague!.Value, leve);
            var gratis = Math.Floor(linhas.Sum(i => i.Quantidade) / leve) * (leve - pague);
            foreach (var linha in linhas)
            {
                var aqui = Math.Min(gratis, linha.Quantidade);
                linha.Desconto = Arredondar(aqui * linha.PrecoUnitario);
                gratis -= aqui;
            }
        }
    }

    public static decimal EmDivida(Pedido pedido) => Math.Max(0m, pedido.Total - pedido.TotalPago);

    /// <summary>Quantidade válida: positiva, até 999 e no máximo 3 casas decimais.</summary>
    public static bool QuantidadeValida(decimal quantidade) =>
        quantidade > 0 && quantidade <= QuantidadeMaxima && decimal.Round(quantidade, 3) == quantidade;
}
