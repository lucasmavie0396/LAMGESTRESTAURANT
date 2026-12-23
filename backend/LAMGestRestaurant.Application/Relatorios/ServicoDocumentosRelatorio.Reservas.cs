using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Application.Relatorios;

public partial class ServicoDocumentosRelatorio
{
    private static string NomeSinal(TipoMovimentoSinal tipo) => tipo switch
    {
        TipoMovimentoSinal.Recebido => "Recebido",
        TipoMovimentoSinal.Descontado => "Descontado na conta",
        TipoMovimentoSinal.DescontoAnulado => "Desconto anulado",
        TipoMovimentoSinal.Devolvido => "Devolvido",
        _ => "Retido",
    };

    /// <summary>Sinais das reservas: recebidos, descontados, devolvidos e retidos no período; por usar hoje.</summary>
    private async Task<DocumentoImpressao> SinaisReservasAsync(DateOnly desde, DateOnly ate, CancellationToken ct)
    {
        var r = await reservas.SinaisAsync(desde, ate, ct);
        var l = await CabecalhoAsync("Sinais de reservas", Periodo(desde, ate));
        l.Add(LinhaImpressao.NovoCartao("Recebidos", Valor(r.Recebido)));
        l.Add(LinhaImpressao.NovoCartao("Descontados em contas", Valor(r.Descontado)));
        l.Add(LinhaImpressao.NovoCartao("Devolvidos", Valor(r.Devolvido)));
        l.Add(LinhaImpressao.NovoCartao("Retidos", Valor(r.Retido)));
        l.Add(LinhaImpressao.NovoCartao("Por usar (hoje)", Valor(r.PorUsar)));
        Grelha(l, "Recebidos por método", null, ["Método", "Sinais", "Valor"], r.PorMetodo.Select(m => Lin(m.Nome, Inteiro(m.Quantidade), Valor(m.Valor))),
            subtotal: ["Total", Inteiro(r.PorMetodo.Sum(m => m.Quantidade)), Valor(r.Recebido)], vazio: "Sem sinais recebidos.");
        Grelha(l, "Recebidos por operador", null, ["Operador", "Sinais", "Valor"], r.PorOperador.Select(m => Lin(m.Nome, Inteiro(m.Quantidade), Valor(m.Valor))),
            subtotal: ["Total", Inteiro(r.PorOperador.Sum(m => m.Quantidade)), Valor(r.Recebido)], vazio: "Sem sinais recebidos.");
        Grelha(l, "Por usar", "hoje", ["Reserva", "Cliente", "Para quando", "Por usar"],
            r.ReservasPorUsar.Select(x => Lin($"n.º {x.ReservaId} · {x.Local}", x.Cliente, DataHora(x.InicioUtc), Valor(x.Saldo))),
            subtotal: ["Total", "", "", Valor(r.PorUsar)], texto: 3, vazio: "Nenhuma reserva com sinal por usar.");
        Grelha(l, "Movimentos", null, ["Data", "Movimento", "Reserva", "Valor"],
            r.Linhas.Select(x => Lin(DataHora(x.DataUtc), $"{NomeSinal(x.Tipo)}{(x.Metodo ?? x.Pedido) switch { { } d => $" ({d})", _ => "" }}",
                $"n.º {x.ReservaId} · {x.Cliente}{(x.Numero is null ? "" : $" · {x.Numero}")}{(x.Motivo is null || x.Pedido is not null ? "" : $" · {x.Motivo}")} · {x.Operador}", Valor(x.Valor))),
            texto: 3, vazio: "Sem movimentos de sinais.");
        if (r.Cortado) l.Add(new($"Só os primeiros {ServicoRelatoriosOperacao.MaximoLinhas} movimentos: escolha um período mais curto.", Alerta: true));
        l.Add(new("Os sinais não são vendas: a venda conta-se quando a conta é paga."));
        Rodape(l);
        return new DocumentoImpressao("Sinais de reservas " + Periodo(desde, ate), l, cabecalho);
    }

    /// <summary>Agenda de reservas, dia a dia, para a sala e a cozinha se prepararem.</summary>
    private async Task<DocumentoImpressao> AgendaReservasAsync(DateOnly desde, DateOnly ate, CancellationToken ct)
    {
        var r = await reservas.AgendaAsync(desde, ate, ct);
        var l = await CabecalhoAsync("Agenda de reservas", Periodo(desde, ate));
        l.Add(LinhaImpressao.NovoCartao("Reservas", Inteiro(r.Reservas)));
        l.Add(LinhaImpressao.NovoCartao("Pessoas", Inteiro(r.Pessoas)));
        // Uma reserva que começou antes do período (ex.: um evento de vários dias) aparece no primeiro dia.
        DateOnly DiaDe(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, fuso)) is var d && d < desde ? desde : d;
        foreach (var dia in r.Linhas.GroupBy(x => DiaDe(x.InicioUtc)))
            Grelha(l, $"{ServicoRelatoriosOperacao.NomeDia(((int)dia.Key.DayOfWeek + 6) % 7)}, {dia.Key:dd/MM/yyyy}", Resumo(dia.Sum(x => x.Pessoas), "pessoa", null),
                ["Horário", "Reservado", "Cliente", "Pessoas"],
                dia.Select(x => Lin(
                    Hora(x.InicioUtc, DiaDe(x.InicioUtc) != DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(x.InicioUtc, fuso))) + "–"
                        + Hora(x.FimUtc, TimeZoneInfo.ConvertTimeFromUtc(x.InicioUtc, fuso).Date != TimeZoneInfo.ConvertTimeFromUtc(x.FimUtc, fuso).Date),
                    x.Local + (x.Evento is null ? "" : $" · {x.Evento}"),
                    x.Cliente + (x.Telefone is null ? "" : $" · {x.Telefone}") + (x.Estado == EstadoReserva.Pendente ? " · por confirmar" : "")
                        + (x.Observacoes is null ? "" : $" · Obs.: {x.Observacoes}"),
                    Inteiro(x.Pessoas))), texto: 3);
        if (r.Reservas == 0) l.Add(new("Sem reservas neste período."));
        Rodape(l);
        return new DocumentoImpressao("Agenda de reservas " + Periodo(desde, ate), l, cabecalho);
    }

    /// <summary>Secção dos sinais nos fechos: não são vendas; o dinheiro está nas entradas e saídas do caixa.</summary>
    private void SinaisNoFecho(List<LinhaImpressao> l, Reservas.ResumoSinais? s)
    {
        if (s is null) return;
        Grelha(l, "Sinais de reservas", "não são vendas", ["Descrição", "Valor"],
        [
            Lin($"Recebidos ({s.Recebidos})", Valor(s.ValorRecebido)),
            Lin("Devolvidos", (s.ValorDevolvido > 0 ? "-" : "") + Valor(s.ValorDevolvido)),
            Lin("Descontados em contas (já recebidos antes)", Valor(s.ValorDescontado)),
        ]);
    }
}
