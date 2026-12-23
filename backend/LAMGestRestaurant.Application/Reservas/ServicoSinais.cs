using System.ComponentModel.DataAnnotations;
using System.Globalization;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using LAMGestRestaurant.Domain.Sistema;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Reservas;

/// <summary>O que se faz ao sinal que sobra quando a reserva é cancelada ou concluída.</summary>
public enum DestinoSinal { Devolver, Reter }

public record ReceberSinal(
    [Range(typeof(decimal), "0.01", "100000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Indique o valor do sinal.")]
    decimal Valor,
    int? MetodoPagamentoId,
    [StringLength(100)] string? Referencia = null,
    int? TerminalId = null);

/// <summary>Devolver: método por onde sai o dinheiro. Reter: não mexe no caixa.</summary>
public record AcertarSinal(
    DestinoSinal Destino,
    [Required(ErrorMessage = "Indique o motivo."), StringLength(200, MinimumLength = 3, ErrorMessage = "Indique o motivo (3 a 200 caracteres).")] string Motivo,
    int? MetodoPagamentoId = null,
    [StringLength(100)] string? Referencia = null,
    int? TerminalId = null);

public record MovimentoSinalDto(int Id, DateTime DataUtc, TipoMovimentoSinal Tipo, decimal Valor, decimal SaldoApos, string? Numero, string? Metodo, string? Referencia,
    string? Pedido, string? Motivo, string? Utilizador);

/// <summary>Reserva com sinal por usar, para descontar na conta.</summary>
public record ReservaComSinal(int Id, string NomeCliente, string? Evento, AmbitoReserva Ambito, string? Local, DateTime InicioUtc, decimal Saldo, int? MesaId);

/// <summary>Sinais num ou em vários caixas: o que entrou, o que se devolveu e o que se descontou em contas (já sem os descontos anulados).</summary>
public record ResumoSinais(int Recebidos, decimal ValorRecebido, decimal ValorDevolvido, decimal ValorDescontado);

/// <summary>
/// Sinal (adiantamento) das reservas. O dinheiro entra no caixa aberto de quem o recebe e o saldo fica na reserva; na conta
/// desconta-se com o método «Sinal de reserva», que não volta a contar como dinheiro. O que sobra devolve-se ou retém-se.
/// </summary>
public class ServicoSinais(
    IAppDbContext db,
    IUtilizadorActual actual,
    IAuditoria auditoria,
    ConfiguracoesSistema config,
    Caixa.ServicoCaixa caixa,
    ServicoNumeracao numeracao,
    IConsultaUtilizadores utilizadores,
    TimeProvider relogio)
{
    public const string CodigoMetodo = "SINAL_RESERVA";
    public const string SerieRecibo = "RR";

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    /// <summary>Recebe um sinal numa reserva já registada.</summary>
    public async Task<bool> ReceberAsync(int reservaId, ReceberSinal dados, string? chaveIdempotencia)
    {
        var chave = Vendas.ServicoPedidos.ValidarChave(chaveIdempotencia);
        if (await JaFeitoAsync(chave, reservaId)) return false;
        await using var transacao = await db.Database.BeginTransactionAsync();
        var reserva = await db.Reservas.FindAsync(reservaId) ?? throw new NaoEncontradoException("Reserva não encontrada.");
        await ReceberAsync(reserva, dados, chave);
        await GravarAsync(chave, reservaId);
        await transacao.CommitAsync();
        return true;
    }

    /// <summary>Devolve ou retém o sinal que sobrou (ex.: um desconto anulado depois de a reserva estar concluída).</summary>
    public async Task<bool> AcertarAsync(int reservaId, AcertarSinal dados, string? chaveIdempotencia)
    {
        var chave = Vendas.ServicoPedidos.ValidarChave(chaveIdempotencia);
        if (await JaFeitoAsync(chave, reservaId)) return false;
        await using var transacao = await db.Database.BeginTransactionAsync();
        var reserva = await db.Reservas.FindAsync(reservaId) ?? throw new NaoEncontradoException("Reserva não encontrada.");
        if (reserva.SaldoSinal <= 0)
            throw new RegraNegocioException("Esta reserva não tem sinal por usar.");
        await AcertarAsync(reserva, dados, chave);
        await GravarAsync(chave, reservaId);
        await transacao.CommitAsync();
        return true;
    }

    // ---------- Dentro da transacção de quem chama ----------

    internal async Task ReceberAsync(Reserva reserva, ReceberSinal dados, string chave)
    {
        if (reserva.Estado is EstadoReserva.Concluida or EstadoReserva.Cancelada)
            throw new RegraNegocioException("Não se recebe sinal numa reserva concluída ou cancelada.");
        var valor = decimal.Round(dados.Valor, 2, MidpointRounding.AwayFromZero);
        if (valor <= 0)
            throw new RegraNegocioException("Indique o valor do sinal.");
        if (reserva.ValorCombinado is decimal combinado && await RecebidoAsync(reserva.Id) + valor > combinado)
            throw new RegraNegocioException($"O sinal passa o valor combinado ({combinado:N2}).");
        var (metodo, referencia) = await MetodoAsync(dados.MetodoPagamentoId, dados.Referencia, "Escolha como foi pago o sinal (dinheiro, M-Pesa…).");
        var sessao = await SessaoAsync(dados.TerminalId, "Abra o seu caixa para receber o sinal da reserva.");
        var entrada = Movimentar(sessao, TipoMovimentoCaixa.Entrada, metodo, valor, $"Sinal da reserva n.º {reserva.Id} ({Curto(reserva.NomeCliente)})");
        reserva.SaldoSinal += valor;
        var m = Novo(reserva, TipoMovimentoSinal.Recebido, valor, null, chave);
        m.Numero = await numeracao.ProximoAsync(SerieRecibo);
        m.MetodoPagamentoId = metodo.Id;
        m.Referencia = referencia;
        m.SessaoCaixaId = sessao.Id;
        m.MovimentoCaixa = entrada;
        db.MovimentosSinal.Add(m);
        auditoria.Registar("reserva.sinal-receber", "Reserva", reserva.Id, new { m.Numero, Valor = valor, Metodo = metodo.Codigo, SessaoCaixa = sessao.Id });
    }

    internal async Task AcertarAsync(Reserva reserva, AcertarSinal dados, string? chave)
    {
        if (!actual.TemPermissao(Permissoes.PagamentosAnular))
            throw new AcessoNegadoException("Não tem permissão para devolver ou reter o sinal de uma reserva.");
        var motivo = (dados.Motivo ?? "").Trim();
        if (motivo.Length < 3)
            throw new RegraNegocioException("Indique o motivo.");
        var valor = reserva.SaldoSinal;
        reserva.SaldoSinal = 0;
        if (dados.Destino == DestinoSinal.Reter)
        {
            db.MovimentosSinal.Add(Novo(reserva, TipoMovimentoSinal.Retido, -valor, motivo, chave));
            auditoria.Registar("reserva.sinal-reter", "Reserva", reserva.Id, new { Valor = valor, Motivo = motivo });
            return;
        }
        var (metodo, referencia) = await MetodoAsync(dados.MetodoPagamentoId, dados.Referencia, "Escolha como o sinal é devolvido (dinheiro, M-Pesa…).");
        var sessao = await SessaoAsync(dados.TerminalId, "Abra o seu caixa para devolver o sinal da reserva.");
        if (metodo.ContaNaGaveta && valor > await caixa.EsperadoNoMetodoAsync(sessao, metodo.Id))
            throw new RegraNegocioException($"Não há {metodo.Nome} suficiente na gaveta para devolver {valor:N2}.");
        var saida = Movimentar(sessao, TipoMovimentoCaixa.Saida, metodo, valor, $"Sinal devolvido, reserva n.º {reserva.Id} ({Curto(reserva.NomeCliente)})");
        var m = Novo(reserva, TipoMovimentoSinal.Devolvido, -valor, motivo, chave);
        m.MetodoPagamentoId = metodo.Id;
        m.Referencia = referencia;
        m.SessaoCaixaId = sessao.Id;
        m.MovimentoCaixa = saida;
        db.MovimentosSinal.Add(m);
        auditoria.Registar("reserva.sinal-devolver", "Reserva", reserva.Id, new { Valor = valor, Metodo = metodo.Codigo, SessaoCaixa = sessao.Id, Motivo = motivo });
    }

    /// <summary>
    /// Desconta o pagamento no sinal da reserva (<paramref name="referencia"/> = número da reserva). O cliente está cá: a reserva por
    /// cumprir passa a «Chegada». Devolve o texto que fica no pagamento e o cliente da reserva.
    /// </summary>
    internal async Task<(string Referencia, int? ClienteId)> DebitarAsync(string? referencia, decimal valor, Pagamento pagamento, string pedidoNumero)
    {
        if (!int.TryParse(referencia, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            throw new RegraNegocioException("Escolha a reserva do sinal.");
        var reserva = await db.Reservas.FirstOrDefaultAsync(r => r.Id == id) ?? throw new RegraNegocioException("Reserva não encontrada.");
        if (reserva.SaldoSinal < valor)
            throw new RegraNegocioException($"O sinal da reserva de {reserva.NomeCliente} não chega: tem {reserva.SaldoSinal:N2}.");
        reserva.SaldoSinal -= valor;
        var m = Novo(reserva, TipoMovimentoSinal.Descontado, -valor, $"Pedido {pedidoNumero}", null);
        m.Pagamento = pagamento;
        m.SessaoCaixaId = pagamento.SessaoCaixaId;
        db.MovimentosSinal.Add(m);
        if (reserva.Estado is EstadoReserva.Pendente or EstadoReserva.Confirmada)
        {
            auditoria.Registar("reserva.estado", "Reserva", reserva.Id, new { De = reserva.Estado.ToString(), Para = nameof(EstadoReserva.Chegada), Pedido = pedidoNumero });
            reserva.Estado = EstadoReserva.Chegada;
        }
        return ($"Reserva n.º {reserva.Id}", reserva.ClienteId);
    }

    /// <summary>Pagamento anulado: o valor volta ao sinal da reserva.</summary>
    internal async Task CreditarAsync(Pagamento pagamento, string motivo)
    {
        var id = await db.MovimentosSinal.Where(m => m.PagamentoId == pagamento.Id && m.Tipo == TipoMovimentoSinal.Descontado).Select(m => (int?)m.ReservaId).FirstOrDefaultAsync()
                 ?? throw new RegraNegocioException("Este pagamento não tem uma reserva associada.");
        var reserva = await db.Reservas.FirstAsync(r => r.Id == id);
        reserva.SaldoSinal += pagamento.Valor;
        var m = Novo(reserva, TipoMovimentoSinal.DescontoAnulado, pagamento.Valor, motivo, null);
        m.PagamentoId = pagamento.Id;
        m.SessaoCaixaId = pagamento.SessaoCaixaId;
        db.MovimentosSinal.Add(m);
    }

    /// <summary>Recebido menos o devolvido (o que o cliente já deu por conta desta reserva).</summary>
    internal async Task<decimal> RecebidoAsync(int reservaId) =>
        await db.MovimentosSinal.Where(m => m.ReservaId == reservaId && (m.Tipo == TipoMovimentoSinal.Recebido || m.Tipo == TipoMovimentoSinal.Devolvido)).SumAsync(m => m.Valor);

    // ---------- Consultas ----------

    /// <summary>Reservas com sinal por usar, as mais próximas de agora primeiro (para escolher no pagamento).</summary>
    public async Task<IReadOnlyList<ReservaComSinal>> ComSinalAsync(CancellationToken ct)
    {
        var agora = Agora;
        var lista = await db.Reservas.AsNoTracking().Where(r => r.SaldoSinal > 0 && r.Estado != EstadoReserva.Cancelada)
            .Select(r => new ReservaComSinal(r.Id, r.NomeCliente, r.Evento, r.Ambito, r.Mesa != null ? r.Mesa.Nome : r.Zona != null ? r.Zona.Nome : null, r.InicioUtc, r.SaldoSinal, r.MesaId))
            .ToListAsync(ct);
        return [.. lista.OrderBy(r => (r.InicioUtc - agora).Duration())];
    }

    public async Task<IReadOnlyList<MovimentoSinalDto>> MovimentosAsync(int reservaId, CancellationToken ct)
    {
        var linhas = await db.MovimentosSinal.AsNoTracking().Where(m => m.ReservaId == reservaId).OrderBy(m => m.Id)
            .Select(m => new
            {
                m.Id, m.DataUtc, m.Tipo, m.Valor, m.SaldoApos, m.Numero, Metodo = m.MetodoPagamento != null ? m.MetodoPagamento.Nome : null, m.Referencia,
                Pedido = m.Pagamento != null ? m.Pagamento.Pedido.Numero : null, m.Motivo, m.UtilizadorId,
            }).ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(linhas.Select(l => l.UtilizadorId).Distinct(), ct);
        return [.. linhas.Select(l => new MovimentoSinalDto(l.Id, l.DataUtc, l.Tipo, l.Valor, l.SaldoApos, l.Numero, l.Metodo, l.Referencia, l.Pedido, l.Motivo, nomes.GetValueOrDefault(l.UtilizadorId)))];
    }

    /// <summary>Sinais dos caixas indicados (fecho de caixa e fecho do dia); null se não houve nenhum.</summary>
    internal static async Task<ResumoSinais?> ResumoAsync(IAppDbContext db, IReadOnlyCollection<int> sessoes, CancellationToken ct)
    {
        var tipos = await db.MovimentosSinal.AsNoTracking().Where(m => m.SessaoCaixaId != null && sessoes.Contains(m.SessaoCaixaId.Value))
            .GroupBy(m => m.Tipo).Select(g => new { Tipo = g.Key, Quantos = g.Count(), Valor = g.Sum(m => m.Valor) }).ToListAsync(ct);
        if (tipos.Count == 0) return null;
        decimal V(TipoMovimentoSinal t) => tipos.Where(x => x.Tipo == t).Sum(x => x.Valor);
        return new ResumoSinais(tipos.Where(x => x.Tipo == TipoMovimentoSinal.Recebido).Sum(x => x.Quantos), V(TipoMovimentoSinal.Recebido),
            -V(TipoMovimentoSinal.Devolvido), -V(TipoMovimentoSinal.Descontado) - V(TipoMovimentoSinal.DescontoAnulado));
    }

    /// <summary>
    /// Recibo de reserva (com sinal: numerado, com o que foi pago e o que falta) ou comprovativo (sem sinal), e o terminal onde o
    /// dinheiro entrou. O mesmo documento sai em 58 mm, 80 mm ou A4.
    /// </summary>
    public async Task<(DocumentoImpressao Documento, int? TerminalId)> ReciboAsync(int reservaId, CancellationToken ct)
    {
        var r = await db.Reservas.AsNoTracking().Include(x => x.Mesa).ThenInclude(m => m!.Zona).Include(x => x.Zona).FirstOrDefaultAsync(x => x.Id == reservaId, ct)
                ?? throw new NaoEncontradoException("Reserva não encontrada.");
        var movimentos = await db.MovimentosSinal.AsNoTracking().Include(m => m.MetodoPagamento).Where(m => m.ReservaId == reservaId).OrderBy(m => m.Id).ToListAsync(ct);
        var recebidos = movimentos.Where(m => m.Tipo == TipoMovimentoSinal.Recebido).ToList();
        var ultimo = recebidos.LastOrDefault();
        var devolvido = -movimentos.Where(m => m.Tipo == TipoMovimentoSinal.Devolvido).Sum(m => m.Valor);
        var pago = recebidos.Sum(m => m.Valor) - devolvido;
        var terminal = ultimo is null ? null : await db.SessoesCaixa.Where(s => s.Id == ultimo.SessaoCaixaId).Select(s => (int?)s.TerminalId).FirstOrDefaultAsync(ct);

        var moeda = await config.TextoAsync(ChavesConfiguracao.SimboloMoeda, "MT");
        var fuso = await config.FusoAsync();
        string V(decimal v) => ComposicaoImpressao.Valor(v, moeda);
        string DataHora(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, fuso).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        static string? Vazio(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        var cabecalho = ComposicaoImpressao.Estabelecimento(Vazio(await config.TextoAsync(ChavesConfiguracao.NomeEstabelecimento)) ?? "LAMGest Restaurant",
            Vazio(await config.TextoAsync(ChavesConfiguracao.Endereco)), Vazio(await config.TextoAsync(ChavesConfiguracao.Telefone)), Vazio(await config.TextoAsync(ChavesConfiguracao.Nuit)));

        var titulo = ultimo is null ? "COMPROVATIVO DE RESERVA" : "RECIBO DE RESERVA";
        var numero = ultimo?.Numero ?? $"Reserva n.º {r.Id}";
        var l = new List<LinhaImpressao>
        {
            new(titulo, numero, Alinhamento.Centro, Negrito: true, Titulo: true),
            LinhaImpressao.Traco with { SoTalao = true },
        };
        if (r.Estado == EstadoReserva.Cancelada)
            l.Add(new("RESERVA CANCELADA", Alinhamento: Alinhamento.Centro, Negrito: true, Alerta: true));
        if (ultimo is not null) l.Add(new("Reserva n.º", r.Id.ToString(CultureInfo.InvariantCulture)));
        l.Add(new("Data de emissão", DataHora(ultimo?.DataUtc ?? r.CriadoEmUtc)));
        l.Add(new("Cliente", r.NomeCliente, Negrito: true));
        if (r.Telefone is not null) l.Add(new("Telefone", r.Telefone));
        l.Add(LinhaImpressao.Traco);
        l.Add(new("Reservado", Local(r), Negrito: true));
        if (r.Evento is not null) l.Add(new("Evento", r.Evento));
        l.Add(new("Início", DataHora(r.InicioUtc)));
        l.Add(new("Fim", DataHora(r.InicioUtc.AddMinutes(r.DuracaoMinutos))));
        l.Add(new("Pessoas", r.NumeroPessoas.ToString(CultureInfo.InvariantCulture)));
        if (r.Observacoes is not null) l.Add(new($"Obs.: {r.Observacoes}"));
        if (r.ValorCombinado is not null || ultimo is not null) l.Add(LinhaImpressao.Traco);
        if (r.ValorCombinado is decimal combinado) l.Add(new("Valor combinado", V(combinado)));
        if (ultimo is not null)
        {
            if (recebidos.Count > 1) l.Add(new("Sinal recebido antes", V(recebidos.SkipLast(1).Sum(m => m.Valor))));
            l.Add(new("SINAL RECEBIDO", V(ultimo.Valor), Negrito: true, Grande: true, Total: true));
            l.Add(new("Pago com", ultimo.Referencia is null ? ultimo.MetodoPagamento?.Nome ?? "—" : $"{ultimo.MetodoPagamento?.Nome} ({ultimo.Referencia})"));
            if (devolvido > 0) l.Add(new("Sinal devolvido", "-" + V(devolvido)));
            if (r.ValorCombinado is decimal total && r.Estado != EstadoReserva.Cancelada) l.Add(new("Falta pagar", V(Math.Max(0, total - pago)), Negrito: true));
            var operador = (await utilizadores.NomesAsync([ultimo.UtilizadorId], ct)).GetValueOrDefault(ultimo.UtilizadorId);
            if (operador is not null) l.Add(new("Recebido por", operador));
        }
        if (Vazio(await config.TextoAsync(ChavesConfiguracao.ReservaCondicoes)) is { } condicoes)
        {
            l.Add(LinhaImpressao.Traco);
            l.Add(new("Condições", Negrito: true));
            l.AddRange(condicoes.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Select(x => new LinhaImpressao(x)));
        }
        l.Add(LinhaImpressao.Traco);
        l.Add(new("O cliente:", Campo: true, SoA4: true));
        l.Add(new("Pela casa:", Campo: true, SoA4: true));
        l.Add(new("", SoA4: true));
        l.Add(new("Não serve de factura.", Alinhamento: Alinhamento.Centro));
        if (await config.BoolAsync(ChavesConfiguracao.PublicidadeProvedor, padrao: true)) l.AddRange(ComposicaoImpressao.LinhasProvedor());
        return (new DocumentoImpressao($"{(ultimo is null ? "Comprovativo de reserva" : "Recibo de reserva")} {numero}", l, cabecalho), terminal);
    }

    /// <summary>«Mesa 5 (Sala)», «Zona Esplanada», «Todo o estabelecimento» ou «A definir».</summary>
    internal static string Local(Reserva r) => Local(r.Ambito, r.Mesa?.Nome, r.Ambito == AmbitoReserva.Zona ? r.Zona?.Nome : r.Mesa?.Zona?.Nome);

    internal static string Local(AmbitoReserva ambito, string? mesa, string? zona) => ambito switch
    {
        AmbitoReserva.Estabelecimento => "Todo o estabelecimento",
        AmbitoReserva.Zona => $"Zona {zona}",
        _ => mesa is null ? "Mesa a definir" : zona is null ? $"Mesa {mesa}" : $"Mesa {mesa} ({zona})",
    };

    // ---------- Auxiliares ----------

    private async Task<(MetodoPagamento Metodo, string? Referencia)> MetodoAsync(int? id, string? referencia, string semMetodo)
    {
        var metodo = id is int m ? await db.MetodosPagamento.FirstOrDefaultAsync(x => x.Id == m && x.Activo) : null;
        if (metodo is null || metodo.Codigo is CodigoMetodo or Cartoes.ServicoCartoes.CodigoMetodo or Facturacao.ServicoDocumentos.CodigoFacturaCredito)
            throw new RegraNegocioException(semMetodo);
        var texto = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        if (metodo.ExigeReferencia && texto is null)
            throw new RegraNegocioException($"Indique a referência da transacção {metodo.Nome}.");
        return (metodo, texto);
    }

    private async Task<SessaoCaixa> SessaoAsync(int? terminalId, string semCaixa) =>
        await Caixa.ServicoCaixa.SessaoParaReceberAsync(db, config, actual.Id ?? throw new RegraNegocioException("Sessão de utilizador inválida."), terminalId)
        ?? throw new RegraNegocioException(semCaixa);

    private MovimentoCaixa Movimentar(SessaoCaixa sessao, TipoMovimentoCaixa tipo, MetodoPagamento metodo, decimal valor, string motivo)
    {
        var movimento = new MovimentoCaixa
        {
            SessaoCaixaId = sessao.Id, Tipo = tipo, MetodoPagamentoId = metodo.Id, Valor = valor, Motivo = motivo, UtilizadorId = actual.Id!.Value, DataUtc = Agora,
        };
        db.MovimentosCaixa.Add(movimento);
        // Toca na sessão para que movimentos concorrentes e o fecho se serializem pela rowversion.
        sessao.AlteradoEmUtc = Agora;
        return movimento;
    }

    private MovimentoSinal Novo(Reserva reserva, TipoMovimentoSinal tipo, decimal valor, string? motivo, string? chave) => new()
    {
        ReservaId = reserva.Id, Reserva = reserva, Tipo = tipo, Valor = valor, SaldoApos = reserva.SaldoSinal, Motivo = motivo, UtilizadorId = actual.Id ?? 0, DataUtc = Agora,
        IdempotencyKey = chave,
    };

    private static string Curto(string nome) => nome.Length <= 60 ? nome : nome[..60];

    private async Task<bool> JaFeitoAsync(string chave, int reservaId) =>
        await db.MovimentosSinal.AsNoTracking().Where(m => m.IdempotencyKey == chave).Select(m => (int?)m.ReservaId).FirstOrDefaultAsync() is int feita
        && (feita == reservaId ? true : throw new ConflitoException("Esta chave já foi usada noutra reserva."));

    private async Task GravarAsync(string chave, int reservaId)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // Corrida com um reenvio: o índice único da chave rejeitou o segundo.
            throw new ConflitoException($"O sinal da reserva n.º {reservaId} já está a ser registado ({chave[..Math.Min(8, chave.Length)]}). Actualize o ecrã.");
        }
    }
}
