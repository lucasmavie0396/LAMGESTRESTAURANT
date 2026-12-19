using LAMGestRestaurant.Domain.Clientes;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Domain.Sala;

public class Zona : Entidade, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Numa zona de serviços (salão, spa) as mesas são os lugares da agenda de marcações.</summary>
    public TipoZona Tipo { get; set; } = TipoZona.Restaurante;
    public int Ordem { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>Tabela de preço das mesas desta zona (vazio = preço normal).</summary>
    public int? TabelaPrecoId { get; set; }
    public Catalogo.TabelaPreco? TabelaPreco { get; set; }
    /// <summary>Postos onde as mesas desta zona aparecem (sem postos = em todos).</summary>
    public List<ZonaPosto> Postos { get; set; } = [];
    /// <summary>Prefixo usado na última criação de mesas em série (ex.: "V" → V1, V2…).</summary>
    public string? PrefixoMesas { get; set; }
    /// <summary>Último número gerado em série com <see cref="PrefixoMesas"/> (0 = nenhum).</summary>
    public int UltimoNumeroMesa { get; set; }
    /// <summary>Planta da sala: quadrícula de <see cref="PlantaColunas"/> × <see cref="PlantaLinhas"/> casas onde se desenham as mesas.</summary>
    public int PlantaColunas { get; set; } = PlantaPadraoColunas;
    public int PlantaLinhas { get; set; } = PlantaPadraoLinhas;
    /// <summary>Sobe a cada gravação da planta: duas pessoas a desenhar a mesma zona não gravam uma por cima da outra.</summary>
    public int PlantaVersao { get; set; }
    /// <summary>Foto ou desenho da sala por baixo da planta (imagem guardada no sistema, /api/imagens/...); null = sem fundo.</summary>
    public string? PlantaFundoUrl { get; set; }
    /// <summary>Paredes, balcão, portas e outros elementos de referência da planta.</summary>
    public List<ElementoPlanta> ElementosPlanta { get; set; } = [];

    /// <summary>Zona apagada que já foi usada (vendas, mesas, promoções): fica só para o histórico, não aparece em lado nenhum e o nome fica livre.</summary>
    public bool Retirada { get; set; }

    public const int PlantaPadraoColunas = 24, PlantaPadraoLinhas = 16;
}

/// <summary>Elemento de referência da planta da sala (não é mesa: não se escolhe nem tem estado).</summary>
public enum TipoElementoPlanta { Parede, Balcao, Porta, Janela, CasaBanho, Cozinha, Planta, Texto }

/// <summary>Elemento desenhado na planta de uma zona, em casas da quadrícula. Dado de apresentação: regravar a planta substitui-os.</summary>
public class ElementoPlanta : Entidade
{
    public int ZonaId { get; set; }
    public TipoElementoPlanta Tipo { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Largura { get; set; }
    public int Altura { get; set; }
    /// <summary>Texto mostrado (obrigatório no tipo Texto; nos outros, opcional, ex.: «Bar», «WC Senhoras»).</summary>
    public string? Texto { get; set; }
}

/// <summary>Posto (terminal) onde as mesas de uma zona aparecem.</summary>
public class ZonaPosto : Entidade
{
    public int ZonaId { get; set; }
    public int TerminalId { get; set; }
}

public class Mesa : EntidadeAuditavel, IDesactivavel, IConcorrente
{
    public string Nome { get; set; } = string.Empty;
    public int ZonaId { get; set; }
    public Zona Zona { get; set; } = null!;
    public int Capacidade { get; set; }
    public EstadoMesa Estado { get; set; } = EstadoMesa.Livre;
    /// <summary>Momento em que a mesa passou a Ocupada (para mostrar a duração do atendimento).</summary>
    public DateTime? OcupadaDesdeUtc { get; set; }
    public bool Activo { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
    /// <summary>Posição na planta da zona (casa do canto superior esquerdo); null = ainda não desenhada (aparece só na lista).</summary>
    public int? PlantaX { get; set; }
    public int? PlantaY { get; set; }
    /// <summary>Tamanho na planta, em casas.</summary>
    public int PlantaLargura { get; set; } = PlantaPadraoTamanho;
    public int PlantaAltura { get; set; } = PlantaPadraoTamanho;
    /// <summary>Mesa redonda (oval, se a largura e a altura forem diferentes); senão rectangular.</summary>
    public bool PlantaRedonda { get; set; }
    /// <summary>Mesa apagada que já teve pedidos ou reservas: fica só para o histórico, não aparece em lado nenhum e o nome fica livre.</summary>
    public bool Retirada { get; set; }

    public const int PlantaPadraoTamanho = 2;
}

public class Reserva : EntidadeAuditavel, IConcorrente
{
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    /// <summary>Nome e telefone ficam na reserva para clientes sem ficha.</summary>
    public string NomeCliente { get; set; } = string.Empty;
    public string? Telefone { get; set; }
    public DateTime InicioUtc { get; set; }
    public int DuracaoMinutos { get; set; } = 120;
    public int NumeroPessoas { get; set; }
    public int? MesaId { get; set; }
    public Mesa? Mesa { get; set; }
    public EstadoReserva Estado { get; set; } = EstadoReserva.Pendente;
    public string? Observacoes { get; set; }
    public string? MotivoCancelamento { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
