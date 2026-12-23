using System.Globalization;

namespace LAMGest.GeradorLicencas;

/// <summary>Meses pagos de cada vez (o valor é sempre por mês). Quinzenal: 15 dias de cada vez, a metade do valor do mês.</summary>
public enum Plano { Quinzenal = 0, Mensal = 1, Trimestral = 3, Semestral = 6, Anual = 12 }

/// <summary>Activo: recebe licenças. Suspenso (ex.: falta de pagamento) e Cancelado: o gerador recusa emitir.</summary>
public enum EstadoCliente { Activo, Suspenso, Cancelado }

public enum Situacao { SemLicenca, EmDia, AVencer, EmAtraso, Suspenso, Cancelado }

/// <summary>
/// Regras da cobrança das licenças mensais: a licença vale até ao fim do período pago; sem pagamento não se renova e o sistema
/// do cliente bloqueia as vendas quando ela expira (depois da tolerância do sistema).
/// </summary>
public static class RegrasCobranca
{
    /// <summary>Tolerância do sistema LAMGest depois de a licença expirar (igual a ServicoLicenca.DiasTolerancia).</summary>
    public const int DiasToleranciaSistema = 7;

    /// <summary>Tolerância das licenças do plano quinzenal (7 dias seriam meia quinzena de graça).</summary>
    public const int DiasToleranciaQuinzenal = 3;

    public const int DiasQuinzena = 15;

    /// <summary>Tolerância que vai na licença: null = a do sistema.</summary>
    public static int? ToleranciaDe(Plano plano) => plano == Plano.Quinzenal ? DiasToleranciaQuinzenal : null;

    /// <summary>O que se paga de cada vez neste plano.</summary>
    public static (int Meses, int Quinzenas) PeriodoDe(Plano plano) => plano == Plano.Quinzenal ? (0, 1) : ((int)plano, 0);

    public static string DescreverPeriodo(int meses, int quinzenas) =>
        quinzenas > 0 ? (quinzenas == 1 ? "1 quinzena" : $"{quinzenas} quinzenas") : meses == 1 ? "1 mês" : $"{meses} meses";

    /// <summary>
    /// Mudança de plano já: o fim mais próximo (depois de hoje) a que se chega recuando períodos inteiros do plano novo a partir do fim
    /// pago, e quantos períodos ficam por usar. Null se não sobra nenhum período inteiro (o plano novo só começa no fim do pago).
    /// </summary>
    public static (DateOnly Fim, int Meses, int Quinzenas)? FimEncurtado(DateOnly? validaAte, Plano novo, DateOnly hoje)
    {
        if (validaAte is not { } fim || fim <= hoje)
            return null;
        var (meses, quinzenas) = PeriodoDe(novo);
        DateOnly Recuar(int n) => fim.AddMonths(-meses * n).AddDays(-DiasQuinzena * quinzenas * n);
        var periodos = 0;
        while (Recuar(periodos + 1) > hoje)
            periodos++;
        return periodos == 0 ? null : (Recuar(periodos), meses * periodos, quinzenas * periodos);
    }

    /// <summary>Faltando estes dias ou menos, o cliente aparece «a vencer».</summary>
    public const int DiasAVencer = 7;

    /// <summary>
    /// Nova validade depois de um pagamento de <paramref name="meses"/> meses ou de <paramref name="quinzenas"/> quinzenas. Pago antes do fim, ou dentro da tolerância do
    /// sistema, continua a partir do fim do período anterior (sem dias perdidos nem oferecidos); pago depois de o sistema
    /// bloquear, conta a partir da data do pagamento.
    /// </summary>
    public static DateOnly NovaValidade(DateOnly? validaAteActual, DateOnly dataPagamento, int meses, int quinzenas = 0, int tolerancia = DiasToleranciaSistema)
    {
        if (quinzenas == 0 ? meses is < 1 or > 36 : meses != 0 || quinzenas is < 1 or > 36)
            throw new ArgumentException("Indique de 1 a 36 meses (ou quinzenas).");
        var inicio = validaAteActual is { } v && v.AddDays(tolerancia) >= dataPagamento ? v : dataPagamento;
        return inicio.AddMonths(meses).AddDays(DiasQuinzena * quinzenas);
    }

    public static Situacao SituacaoDe(EstadoCliente estado, DateOnly? validaAte, DateOnly hoje) => estado switch
    {
        EstadoCliente.Suspenso => Situacao.Suspenso,
        EstadoCliente.Cancelado => Situacao.Cancelado,
        _ when validaAte is null => Situacao.SemLicenca,
        _ when validaAte < hoje => Situacao.EmAtraso,
        _ when validaAte.Value.DayNumber - hoje.DayNumber <= DiasAVencer => Situacao.AVencer,
        _ => Situacao.EmDia,
    };

    /// <summary>Texto curto da situação para a lista de clientes.</summary>
    public static string Descrever(Situacao s, DateOnly? validaAte, DateOnly hoje, int tolerancia = DiasToleranciaSistema) => s switch
    {
        Situacao.SemLicenca => "Sem licença",
        Situacao.Suspenso => "Suspenso",
        Situacao.Cancelado => "Cancelado",
        Situacao.EmAtraso when hoje.DayNumber - validaAte!.Value.DayNumber is var d =>
            d <= tolerancia
                ? $"Em atraso há {Dias(d)} (bloqueia dentro de {Dias(tolerancia - d + 1)})"
                : $"Em atraso há {Dias(d)} (sistema bloqueado)",
        Situacao.AVencer => validaAte!.Value == hoje ? "Vence hoje" : $"Vence em {Dias(validaAte.Value.DayNumber - hoje.DayNumber)}",
        _ => "Em dia",
    };

    private static string Dias(int n) => n == 1 ? "1 dia" : $"{n} dias";

    /// <summary>Valor sugerido para um pagamento: valor por mês × meses (cada quinzena, metade do mês).</summary>
    public static decimal ValorSugerido(decimal valorMensal, int meses, int quinzenas = 0) =>
        decimal.Round(valorMensal * meses + valorMensal * quinzenas / 2, 2, MidpointRounding.AwayFromZero);

    /// <summary>Mensagem pronta para WhatsApp ou e-mail, com a licença e como a activar.</summary>
    public static string Mensagem(string nome, DateOnly validaAte, string licenca) =>
        $"Olá. Segue a licença do sistema LAMGest para {nome}, válida até {validaAte.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.\n" +
        "Para activar: no sistema, Configurações → Licença → cole o texto abaixo (todo) → Activar.\n\n" + licenca;

    /// <summary>Lê um valor em MT escrito com vírgula ou ponto decimal (ex.: 2500, 2500,50 ou 2 500,50).</summary>
    public static bool LerValor(string texto, out decimal valor)
    {
        var t = texto.Replace(" ", "").Replace(" ", "").Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valor) && valor >= 0 && decimal.Round(valor, 2) == valor;
    }

    public static string Valor(decimal v) => v.ToString("#,##0.00", CultureInfo.GetCultureInfo("pt-PT")) + " MT";
}
