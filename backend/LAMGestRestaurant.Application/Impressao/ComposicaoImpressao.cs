using System.Globalization;
using LAMGestRestaurant.Application.Facturacao;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Application.Impressao;

public sealed record ItemTalao(decimal Quantidade, string Produto, string? Observacoes, string? Acompanhamentos = null);

public sealed record DadosEstabelecimento(string Nome, string? Endereco, string? Telefone, string? Nuit, string Moeda);

public sealed record DadosTalao(
    string Destino,
    string PedidoNumero,
    TipoPedido Tipo,
    string? Mesa,
    string? Garcom,
    string? Operador,
    DateTime EnviadoLocal,
    string? ObservacoesPedido,
    IReadOnlyList<ItemTalao> Itens,
    TipoTalao Talao = TipoTalao.Pedido,
    string? Motivo = null,
    /// <summary>Nome do cliente escrito no pedido (mesa, take away ou delivery).</summary>
    string? Cliente = null);

/// <summary>Conteúdo dos documentos impressos (recibo, talão de preparação, teste). Sem dependências de impressora.</summary>
public static class ComposicaoImpressao
{
    // Vírgula decimal e espaço nos milhares, como na interface (independente da cultura do servidor).
    private static readonly NumberFormatInfo Numeros = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = " ", NumberGroupSizes = [3] };

    public static string Valor(decimal v, string moeda) => $"{v.ToString("N2", Numeros)} {moeda}";
    public static string Quantidade(decimal q) => q.ToString("0.###", Numeros);
    /// <summary>Valor sem moeda, para as colunas das tabelas (a moeda vai no título da coluna).</summary>
    public static string Numero(decimal v) => v.ToString("N2", Numeros);

    /// <summary>Identificação do estabelecimento no topo dos documentos (o dispositivo dispõe-na ao lado ou por baixo do logótipo).</summary>
    public static IReadOnlyList<LinhaImpressao> Estabelecimento(string nome, string? endereco, string? telefone, string? nuit)
    {
        var l = new List<LinhaImpressao> { new(nome, Negrito: true, Grande: true) };
        if (endereco is not null) l.Add(new(endereco));
        if (telefone is not null) l.Add(new(telefone));
        if (nuit is not null) l.Add(new($"NUIT {nuit}"));
        return l;
    }

    /// <summary>Tabela de artigos (descrição, quantidade, preço unitário, total), com títulos.</summary>
    internal static IEnumerable<LinhaImpressao> TabelaArtigos(string moeda, IEnumerable<(string Descricao, decimal Quantidade, decimal Preco, decimal Total, string? Acompanhamentos)> itens)
    {
        yield return LinhaImpressao.Tabela(["Descrição", "Qtd.", "Preço", $"Total ({moeda})"], cabecalho: true);
        foreach (var i in itens)
        {
            yield return LinhaImpressao.Tabela([i.Descricao, Quantidade(i.Quantidade), Numero(i.Preco), Numero(i.Total)]);
            // Acompanhamentos (sem valor) por baixo do prato.
            if (!string.IsNullOrWhiteSpace(i.Acompanhamentos))
                yield return new($"   + {i.Acompanhamentos}");
        }
    }

    /// <summary>
    /// Produtos do pedido para o cliente (conta e recibo): o mesmo produto, lançado em vários envios, sai numa só linha.
    /// Junta-se só com o mesmo preço, promoção e acompanhamentos, e se quantidade × preço continuar a dar o total (produtos a peso).
    /// </summary>
    public static IReadOnlyList<ReciboLinha> JuntarIguais(IEnumerable<PedidoItemDto> itens)
    {
        var linhas = new List<(PedidoItemDto Item, decimal Quantidade, decimal Desconto, decimal Total)>();
        foreach (var i in itens.Where(i => !i.Cancelado))
        {
            var n = linhas.FindIndex(l => l.Item.ProdutoId == i.ProdutoId && l.Item.NomeProduto == i.NomeProduto && l.Item.PrecoUnitario == i.PrecoUnitario
                && l.Item.Unidade == i.Unidade && l.Item.Acompanhamentos == i.Acompanhamentos && l.Item.Promocao == i.Promocao
                && BateCerto(i.PrecoUnitario, l.Quantidade + i.Quantidade, l.Total + l.Desconto + i.Total + i.Desconto));
            if (n < 0)
                linhas.Add((i, i.Quantidade, i.Desconto, i.Total));
            else
                linhas[n] = (linhas[n].Item, linhas[n].Quantidade + i.Quantidade, linhas[n].Desconto + i.Desconto, linhas[n].Total + i.Total);
        }
        return [.. linhas.Select(l => new ReciboLinha(l.Item.NomeProduto, l.Quantidade, l.Item.PrecoUnitario, l.Total, l.Item.Acompanhamentos))];
    }

    /// <summary>O mesmo nas linhas de um documento de um pedido (VD): as guardadas não mudam, porque a devolução parcial conta com elas.</summary>
    internal static IReadOnlyList<DocumentoLinhaDto> JuntarIguais(IEnumerable<DocumentoLinhaDto> documento)
    {
        var linhas = new List<DocumentoLinhaDto>();
        foreach (var i in documento)
        {
            var n = i.ProdutoId is null ? -1 : linhas.FindIndex(l => l.ProdutoId == i.ProdutoId && l.Descricao == i.Descricao && l.PrecoUnitario == i.PrecoUnitario
                && l.PercentagemIva == i.PercentagemIva && l.MotivoIsencao == i.MotivoIsencao
                && BateCerto(i.PrecoUnitario, l.Quantidade + i.Quantidade, l.Total + l.Desconto + i.Total + i.Desconto));
            if (n < 0)
                linhas.Add(i);
            else
                linhas[n] = linhas[n] with
                {
                    Quantidade = linhas[n].Quantidade + i.Quantidade, Desconto = linhas[n].Desconto + i.Desconto, Base = linhas[n].Base + i.Base,
                    Iva = linhas[n].Iva + i.Iva, Total = linhas[n].Total + i.Total, QuantidadeCreditavel = linhas[n].QuantidadeCreditavel + i.QuantidadeCreditavel,
                };
        }
        return linhas;
    }

    private static bool BateCerto(decimal preco, decimal quantidade, decimal semDesconto) => Domain.Vendas.CalculoPedido.Arredondar(preco * quantidade) == semDesconto;

    /// <summary>Linhas do provedor do sistema no fim da conta e do recibo: só nos talões de 58 e 80 mm (não saem em A4).</summary>
    public static IEnumerable<LinhaImpressao> LinhasProvedor() =>
    [
        new("", Separador: true, SoTalao: true),
        new($"Provedor do sistema: {Comum.Provedor.Nome}", Alinhamento: Alinhamento.Centro, SoTalao: true),
        new(Comum.Provedor.Contactos, Alinhamento: Alinhamento.Centro, SoTalao: true),
    ];

    public static DocumentoImpressao Recibo(ReciboDto r, TimeZoneInfo fuso, bool provedor = false)
    {
        var l = new List<LinhaImpressao> { new($"Recibo {r.Numero}", Negrito: true) };
        l.Add(new($"Pedido {r.PedidoNumero} · {DescreverTipo(r.Tipo, r.Mesa)}"));
        l.Add(new(TimeZoneInfo.ConvertTimeFromUtc(r.EmitidoEmUtc, fuso).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)));
        if (r.Operador is not null) l.Add(new($"Operador: {r.Operador}"));
        l.Add(LinhaImpressao.Traco);
        l.AddRange(TabelaArtigos(r.Moeda, r.Linhas.Select(i => (i.Produto, i.Quantidade, i.PrecoUnitario, i.Total, i.Acompanhamentos))));
        l.Add(LinhaImpressao.Traco);
        l.Add(new("Subtotal", Valor(r.Subtotal, r.Moeda)));
        if (r.Desconto > 0) l.Add(new("Desconto", "-" + Valor(r.Desconto, r.Moeda)));
        if (r.TaxaEntrega > 0) l.Add(new("Taxa de entrega", Valor(r.TaxaEntrega, r.Moeda)));
        l.Add(new("TOTAL", Valor(r.Total, r.Moeda), Negrito: true, Grande: true));
        l.Add(new("Impostos incluídos", Valor(r.Impostos, r.Moeda)));
        l.Add(LinhaImpressao.Traco);
        foreach (var p in r.Pagamentos)
        {
            l.Add(new(p.Referencia is null ? p.Metodo : $"{p.Metodo} ({p.Referencia})", Valor(p.Valor, r.Moeda)));
            if (p.Gorjeta > 0)
                l.Add(new("   Gorjeta", Valor(p.Gorjeta, r.Moeda)));
            if (p.Troco > 0 || p.Gorjeta > 0)
                l.Add(new($"   Recebido {Valor(p.ValorRecebido, r.Moeda)}", $"Troco {Valor(p.Troco, r.Moeda)}"));
        }
        if (r.Rodape is not null)
        {
            l.Add(LinhaImpressao.Traco);
            l.Add(new(r.Rodape, Alinhamento: Alinhamento.Centro));
        }
        if (provedor) l.AddRange(LinhasProvedor());
        return new DocumentoImpressao($"Recibo {r.Numero}", l, Estabelecimento(r.Estabelecimento, r.Endereco, r.Telefone, r.Nuit));
    }

    /// <summary>
    /// Conta (consulta antes do pagamento): itens e total do pedido aberto, o que já foi pago e o valor por pessoa.
    /// Não é recibo: o recibo só é emitido quando o pedido fica pago.
    /// </summary>
    public static DocumentoImpressao Conta(PedidoDto p, DadosEstabelecimento e, DateTime agoraLocal, bool dadosFactura = true, bool provedor = false)
    {
        var l = new List<LinhaImpressao>();
        l.Add(new("CONTA", Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true));
        l.Add(new($"Pedido {p.Numero} · {DescreverTipo(p.Tipo, p.MesaNome)}"));
        if (p.ContaMesa > 0) l.Add(new("Conta separada", Negrito: true));
        if ((p.NomeEntrega ?? p.ClienteNome) is { Length: > 0 } cliente) l.Add(new($"Cliente: {cliente}"));
        l.Add(new(agoraLocal.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)));
        if (p.GarcomNome is not null) l.Add(new($"Garçom: {p.GarcomNome}"));
        if (p.NumeroPessoas > 0) l.Add(new($"Pessoas: {p.NumeroPessoas}"));
        l.Add(LinhaImpressao.Traco);
        l.AddRange(TabelaArtigos(e.Moeda, JuntarIguais(p.Itens).Select(i => (i.Produto, i.Quantidade, i.PrecoUnitario, i.Total, i.Acompanhamentos))));
        l.Add(LinhaImpressao.Traco);
        l.Add(new("Subtotal", Valor(p.Subtotal, e.Moeda)));
        if (p.Desconto > 0) l.Add(new("Desconto", "-" + Valor(p.Desconto, e.Moeda)));
        if (p.TaxaEntrega > 0) l.Add(new("Taxa de entrega", Valor(p.TaxaEntrega, e.Moeda)));
        l.Add(new("TOTAL", Valor(p.Total, e.Moeda), Negrito: true, Grande: true));
        l.Add(new("Impostos incluídos", Valor(p.Impostos, e.Moeda)));
        if (p.TotalPago > 0)
        {
            l.Add(new("Já pago", Valor(p.TotalPago, e.Moeda)));
            l.Add(new("A PAGAR", Valor(p.EmDivida, e.Moeda), Negrito: true, Grande: true));
        }
        if (p.NumeroPessoas > 1)
            l.Add(new($"Por pessoa ({p.NumeroPessoas})", Valor(Math.Round(p.EmDivida / p.NumeroPessoas, 2, MidpointRounding.AwayFromZero), e.Moeda)));
        l.Add(LinhaImpressao.Traco);
        l.Add(new("Documento de consulta — não serve de recibo.", Alinhamento: Alinhamento.Centro));
        // Para o cliente preencher à mão, se quiser a factura em nome da empresa (opção nas Configurações → Documentos e POS).
        if (dadosFactura)
        {
            l.Add(LinhaImpressao.Traco);
            l.Add(new("DADOS PARA FACTURA", Alinhamento: Alinhamento.Centro, Negrito: true));
            l.Add(new("Preencha se pretender factura.", Alinhamento: Alinhamento.Centro));
            // Cada designação com a linha à frente, para escrever na mesma linha (o nome comercial tem mais uma linha, se for comprido).
            l.Add(new("Nome comercial:", Campo: true));
            l.Add(new("", Campo: true));
            l.Add(new("NUIT:", Campo: true));
        }
        if (provedor) l.AddRange(LinhasProvedor());
        return new DocumentoImpressao($"Conta {p.Numero}", l, Estabelecimento(e.Nome, e.Endereco, e.Telefone, e.Nuit));
    }

    /// <summary>Talão do centro de produção: pedido novo, anulação (itens a não preparar) ou reimpressão.</summary>
    public static DocumentoImpressao Talao(DadosTalao t)
    {
        var anulacao = t.Talao == TipoTalao.Anulacao;
        var l = new List<LinhaImpressao>();
        if (anulacao)
            l.Add(new("*** ANULAÇÃO ***", Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true));
        l.Add(new(t.Destino.ToUpperInvariant(), Alinhamento: Alinhamento.Centro, Negrito: true, Grande: !anulacao));
        if (t.Talao == TipoTalao.Reimpressao)
            l.Add(new("(REIMPRESSÃO)", Alinhamento: Alinhamento.Centro, Negrito: true));
        if (t.Talao == TipoTalao.Alteracao)
            l.Add(new("*** ALTERAÇÃO ***", Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true));
        if (t.Talao == TipoTalao.MudancaMesa)
        {
            l.Add(new("*** MUDOU DE MESA ***", Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true));
            l.Add(new("(já pedido: não repetir)", Alinhamento: Alinhamento.Centro, Negrito: true));
            if (!string.IsNullOrWhiteSpace(t.Motivo)) l.Add(new(t.Motivo, Alinhamento: Alinhamento.Centro, Negrito: true));
        }
        l.Add(new(DescreverTipo(t.Tipo, t.Mesa), Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true));
        if (!string.IsNullOrWhiteSpace(t.Cliente))
            l.Add(new($"Cliente: {t.Cliente}", Alinhamento: Alinhamento.Centro, Negrito: true));
        l.Add(new($"{t.PedidoNumero} · {t.EnviadoLocal.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)}", Alinhamento: Alinhamento.Centro));
        if (t.Garcom is not null) l.Add(new($"Garçom: {t.Garcom}", Alinhamento: Alinhamento.Centro));
        else if (t.Operador is not null) l.Add(new($"Por: {t.Operador}", Alinhamento: Alinhamento.Centro));
        l.Add(LinhaImpressao.Traco);
        foreach (var i in t.Itens)
        {
            l.Add(new($"{(anulacao ? "NÃO FAZER " : "")}{Quantidade(i.Quantidade)} x {i.Produto}", Negrito: true, Grande: true));
            if (!string.IsNullOrWhiteSpace(i.Acompanhamentos))
                l.Add(new($"   + {i.Acompanhamentos}", Negrito: true));
            if (!string.IsNullOrWhiteSpace(i.Observacoes))
                l.Add(new($"   >> {i.Observacoes}", Negrito: true));
            else if (t.Talao == TipoTalao.Alteracao)
                l.Add(new("   >> sem comentário (retirado)", Negrito: true));
        }
        if (anulacao && !string.IsNullOrWhiteSpace(t.Motivo))
        {
            l.Add(LinhaImpressao.Traco);
            l.Add(new($"Motivo: {t.Motivo}", Negrito: true));
        }
        if (!anulacao && !string.IsNullOrWhiteSpace(t.ObservacoesPedido))
        {
            l.Add(LinhaImpressao.Traco);
            l.Add(new($"Obs.: {t.ObservacoesPedido}"));
        }
        l.Add(LinhaImpressao.Traco);
        var prefixo = t.Talao switch { TipoTalao.Anulacao => "Anulação ", TipoTalao.Reimpressao => "Reimpressão ", TipoTalao.Alteracao => "Alteração ", TipoTalao.MudancaMesa => "Mudança de mesa ", _ => "" };
        return new DocumentoImpressao($"{prefixo}{t.Destino} {t.PedidoNumero}", l);
    }

    /// <summary>Página de teste; os extremos «|<» e «>|» e os traços mostram onde ficam as margens esquerda e direita.</summary>
    public static DocumentoImpressao Teste(string impressora, string nomeWindows, int larguraMm, DateTime agoraLocal,
        decimal? margemEsquerdaMm = null, decimal? margemDireitaMm = null, EnvioImpressora envio = EnvioImpressora.Driver, int? colunas = null) => new(
        "Teste LAMGest",
        [
            new("LAMGest Restaurant", Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true),
            new("Impressão de teste", Alinhamento: Alinhamento.Centro),
            LinhaImpressao.Traco,
            new("Impressora", impressora),
            new("Windows", nomeWindows),
            new("Papel", DescreverPapel(larguraMm)),
            new("Data", agoraLocal.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)),
            new("Margens", margemEsquerdaMm is null && margemDireitaMm is null ? "as do sistema"
                : $"esq. {DescreverMargem(margemEsquerdaMm)} / dir. {DescreverMargem(margemDireitaMm)}"),
            new("Envio", DescreverEnvio(envio, colunas, larguraMm)),
            LinhaImpressao.Traco,
            new("|< esquerda", "direita >|"),
            LinhaImpressao.Traco,
            new("1 x Produto com um nome bastante comprido para testar a quebra de linha", Valor(1234.5m, "MT")),
            new("TOTAL", Valor(1234.5m, "MT"), Negrito: true, Grande: true),
            LinhaImpressao.Traco,
            new("Se lê este texto, a impressora está bem configurada.", Alinhamento: Alinhamento.Centro),
        ]);

    private static string DescreverMargem(decimal? mm) =>
        mm is decimal v ? v.ToString("0.#", CultureInfo.GetCultureInfo("pt-PT")) + " mm" : "sistema";

    /// <summary>Como o talão chega à impressora (página de teste).</summary>
    public static string DescreverEnvio(EnvioImpressora envio, int? colunas, int larguraMm) => envio switch
    {
        _ when larguraMm >= Domain.Sistema.Impressora.LarguraA4 || envio == EnvioImpressora.Driver => "driver do Windows",
        EnvioImpressora.EscPosImagem => $"ESC/POS imagem, {colunas ?? Infrastructure.Impressao.EscPos.ColunasPadrao(larguraMm)} car.",
        _ => $"ESC/POS texto, {colunas ?? Infrastructure.Impressao.EscPos.ColunasPadrao(larguraMm)} car.",
    };

    public static string DescreverPapel(int larguraMm) => larguraMm >= Domain.Sistema.Impressora.LarguraA4 ? "A4" : $"{larguraMm} mm";

    internal static string DescreverTipo(TipoPedido tipo, string? mesa) => tipo switch
    {
        TipoPedido.Mesa => $"Mesa {mesa}",
        TipoPedido.TakeAway => "Take Away",
        TipoPedido.Balcao => "Balcão",
        _ => "Delivery",
    };
}
