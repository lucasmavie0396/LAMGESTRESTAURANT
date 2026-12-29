using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Sala;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LAMGestRestaurant.Infrastructure.Dados.Configuracoes;

public class EstacaoPreparacaoConfig : IEntityTypeConfiguration<EstacaoPreparacao>
{
    public void Configure(EntityTypeBuilder<EstacaoPreparacao> e)
    {
        e.HasIndex(x => x.Nome).IsUnique();
        e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class CategoriaConfig : IEntityTypeConfiguration<Categoria>
{
    public void Configure(EntityTypeBuilder<Categoria> e)
    {
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.Property(x => x.Cor).HasMaxLength(9);
        e.HasOne(x => x.CategoriaPai).WithMany(x => x.Subcategorias).HasForeignKey(x => x.CategoriaPaiId);
        e.HasIndex(x => new { x.CategoriaPaiId, x.Nome }).IsUnique();
    }
}

public class CategoriaPostoConfig : IEntityTypeConfiguration<CategoriaPosto>
{
    public void Configure(EntityTypeBuilder<CategoriaPosto> e)
    {
        e.ToTable("CategoriasPostos");
        e.HasOne<Terminal>().WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.CategoriaId, x.TerminalId }).IsUnique();
    }
}

public class TaxaImpostoConfig : IEntityTypeConfiguration<TaxaImposto>
{
    public void Configure(EntityTypeBuilder<TaxaImposto> e)
    {
        e.HasIndex(x => x.Nome).IsUnique();
        e.ToTable(t => t.HasCheckConstraint("CK_TaxasImposto_Percentagem", "[Percentagem] >= 0 AND [Percentagem] <= 100"));
    }
}

public class ProdutoConfig : IEntityTypeConfiguration<Produto>
{
    public void Configure(EntityTypeBuilder<Produto> e)
    {
        e.HasOne(x => x.UnidadeMedida).WithMany().HasForeignKey(x => x.UnidadeMedidaId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.Codigo).HasMaxLength(30).IsRequired();
        e.Property(x => x.CodigoBarras).HasMaxLength(50);
        e.Property(x => x.Nome).HasMaxLength(150).IsRequired();
        e.Property(x => x.ImagemUrl).HasMaxLength(500);
        e.HasIndex(x => x.Codigo).IsUnique();
        e.HasIndex(x => x.CodigoBarras).IsUnique().HasFilter("[CodigoBarras] IS NOT NULL");
        e.HasIndex(x => x.CodigoBalanca).IsUnique().HasFilter("[CodigoBalanca] IS NOT NULL");
        e.HasIndex(x => x.Nome);
        e.HasIndex(x => new { x.CategoriaId, x.Activo });
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Produtos_PrecoVenda", "[PrecoVenda] >= 0");
            t.HasCheckConstraint("CK_Produtos_Custo", "[Custo] >= 0");
        });
    }
}

public class ImagemProdutoConfig : IEntityTypeConfiguration<ImagemProduto>
{
    public void Configure(EntityTypeBuilder<ImagemProduto> e)
    {
        e.ToTable("ImagensProduto");
        e.Property(x => x.Id).ValueGeneratedNever();
        e.Property(x => x.TipoConteudo).HasMaxLength(50).IsRequired();
        e.Property(x => x.Dados).IsRequired();
        e.Property(x => x.Origem).HasMaxLength(1000);
        e.Property(x => x.Autor).HasMaxLength(300);
        e.Property(x => x.Licenca).HasMaxLength(100);
    }
}

public class ZonaConfig : IEntityTypeConfiguration<Zona>
{
    public void Configure(EntityTypeBuilder<Zona> e)
    {
        // Nome único só entre as zonas não retiradas: o nome de uma zona apagada pode voltar a ser usado.
        e.HasIndex(x => x.Nome).IsUnique().HasFilter("[Retirada] = 0");
        e.Property(x => x.PrefixoMesas).HasMaxLength(20);
        e.Property(x => x.Tipo).HasDefaultValue(Domain.Comum.TipoZona.Restaurante);
        e.HasOne(x => x.TabelaPreco).WithMany().HasForeignKey(x => x.TabelaPrecoId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Postos).WithOne().HasForeignKey(x => x.ZonaId).OnDelete(DeleteBehavior.Cascade);
        // As zonas já existentes ficam com a quadrícula padrão.
        e.Property(x => x.PlantaColunas).HasDefaultValue(Zona.PlantaPadraoColunas).HasSentinel(0);
        e.Property(x => x.PlantaLinhas).HasDefaultValue(Zona.PlantaPadraoLinhas).HasSentinel(0);
        e.Property(x => x.PlantaFundoUrl).HasMaxLength(500);
        e.HasMany(x => x.ElementosPlanta).WithOne().HasForeignKey(x => x.ZonaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ElementoPlantaConfig : IEntityTypeConfiguration<ElementoPlanta>
{
    public void Configure(EntityTypeBuilder<ElementoPlanta> e)
    {
        e.Property(x => x.Texto).HasMaxLength(60);
        e.HasIndex(x => x.ZonaId);
    }
}

public class ZonaPostoConfig : IEntityTypeConfiguration<ZonaPosto>
{
    public void Configure(EntityTypeBuilder<ZonaPosto> e)
    {
        e.ToTable("ZonasPostos");
        e.HasOne<Terminal>().WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.ZonaId, x.TerminalId }).IsUnique();
    }
}

public class UtilizadorPostoConfig : IEntityTypeConfiguration<UtilizadorPosto>
{
    public void Configure(EntityTypeBuilder<UtilizadorPosto> e)
    {
        e.ToTable("UtilizadoresPostos");
        e.HasOne<Identidade.Utilizador>().WithMany().HasForeignKey(x => x.UtilizadorId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Terminal>().WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.UtilizadorId, x.TerminalId }).IsUnique();
    }
}

public class UtilizadorRemotoConfig : IEntityTypeConfiguration<Domain.Sistema.UtilizadorRemoto>
{
    public void Configure(EntityTypeBuilder<Domain.Sistema.UtilizadorRemoto> e)
    {
        e.ToTable("UtilizadoresRemotos");
        e.HasOne<Identidade.Utilizador>().WithMany().HasForeignKey(x => x.UtilizadorId).OnDelete(DeleteBehavior.Cascade);
        e.Property(x => x.SegredoCifrado).HasMaxLength(1000);
        e.Property(x => x.SegredoPorConfirmar).HasMaxLength(1000);
        e.Property(x => x.CodigosReserva).HasMaxLength(1000);
        e.HasIndex(x => x.UtilizadorId).IsUnique();
    }
}

public class AparelhoRemotoConfig : IEntityTypeConfiguration<Domain.Sistema.AparelhoRemoto>
{
    public void Configure(EntityTypeBuilder<Domain.Sistema.AparelhoRemoto> e)
    {
        e.ToTable("AparelhosRemotos");
        e.HasOne<Identidade.Utilizador>().WithMany().HasForeignKey(x => x.UtilizadorId).OnDelete(DeleteBehavior.Cascade);
        e.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();
        e.Property(x => x.Descricao).HasMaxLength(100).IsRequired();
        e.Property(x => x.EnderecoIp).HasMaxLength(64);
        e.HasIndex(x => new { x.UtilizadorId, x.TokenHash }).IsUnique();
    }
}

public class TabelaPrecoConfig : IEntityTypeConfiguration<TabelaPreco>
{
    public void Configure(EntityTypeBuilder<TabelaPreco> e)
    {
        e.ToTable("TabelasPreco");
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.Property(x => x.Descricao).HasMaxLength(300);
        e.HasIndex(x => x.Nome).IsUnique();
    }
}

public class PrecoProdutoConfig : IEntityTypeConfiguration<PrecoProduto>
{
    public void Configure(EntityTypeBuilder<PrecoProduto> e)
    {
        e.ToTable("PrecosProdutos", t => t.HasCheckConstraint("CK_PrecosProdutos_Preco", "[Preco] >= 0"));
        e.HasOne(x => x.TabelaPreco).WithMany().HasForeignKey(x => x.TabelaPrecoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.TabelaPrecoId, x.ProdutoId }).IsUnique();
        e.HasIndex(x => x.ProdutoId);
    }
}

public class MesaConfig : IEntityTypeConfiguration<Mesa>
{
    public void Configure(EntityTypeBuilder<Mesa> e)
    {
        e.Property(x => x.Nome).HasMaxLength(30).IsRequired();
        // Nome único só entre as mesas não retiradas: o nome de uma mesa apagada pode voltar a ser usado.
        e.HasIndex(x => x.Nome).IsUnique().HasFilter("[Retirada] = 0");
        e.HasIndex(x => new { x.ZonaId, x.Estado });
        e.ToTable(t => t.HasCheckConstraint("CK_Mesas_Capacidade", "[Capacidade] > 0"));
        // As mesas já existentes ficam com o tamanho padrão (e sem posição: só aparecem na lista até serem desenhadas).
        e.Property(x => x.PlantaLargura).HasDefaultValue(Mesa.PlantaPadraoTamanho).HasSentinel(0);
        e.Property(x => x.PlantaAltura).HasDefaultValue(Mesa.PlantaPadraoTamanho).HasSentinel(0);
    }
}

public class ReservaConfig : IEntityTypeConfiguration<Reserva>
{
    public void Configure(EntityTypeBuilder<Reserva> e)
    {
        e.HasIndex(x => x.InicioUtc);
        e.HasIndex(x => new { x.MesaId, x.InicioUtc });
        e.HasIndex(x => x.Estado);
        e.HasIndex(x => x.Telefone);
        e.Property(x => x.Ambito).HasDefaultValue(Domain.Comum.AmbitoReserva.Mesa);
        e.Property(x => x.Evento).HasMaxLength(200);
        e.HasOne(x => x.Zona).WithMany().HasForeignKey(x => x.ZonaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.ZonaId, x.InicioUtc });
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Reservas_Pessoas", "[NumeroPessoas] > 0");
            t.HasCheckConstraint("CK_Reservas_Duracao", "[DuracaoMinutos] > 0");
            t.HasCheckConstraint("CK_Reservas_SaldoSinal", "[SaldoSinal] >= 0");
        });
    }
}

public class MovimentoSinalConfig : IEntityTypeConfiguration<MovimentoSinal>
{
    public void Configure(EntityTypeBuilder<MovimentoSinal> e)
    {
        e.ToTable("MovimentosSinal");
        e.HasOne(x => x.Reserva).WithMany().HasForeignKey(x => x.ReservaId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.MetodoPagamento).WithMany().HasForeignKey(x => x.MetodoPagamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.MovimentoCaixa).WithMany().HasForeignKey(x => x.MovimentoCaixaId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Pagamento).WithMany().HasForeignKey(x => x.PagamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<SessaoCaixa>().WithMany().HasForeignKey(x => x.SessaoCaixaId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.Numero).HasMaxLength(30);
        e.Property(x => x.Referencia).HasMaxLength(100);
        e.Property(x => x.Motivo).HasMaxLength(300);
        e.Property(x => x.IdempotencyKey).HasMaxLength(64);
        e.HasIndex(x => x.Numero).IsUnique().HasFilter("[Numero] IS NOT NULL");
        e.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        e.HasIndex(x => new { x.ReservaId, x.Id });
        e.HasIndex(x => x.DataUtc);
        e.HasIndex(x => x.PagamentoId);
        e.HasIndex(x => x.SessaoCaixaId);
    }
}

public class PedidoConfig : IEntityTypeConfiguration<Pedido>
{
    public void Configure(EntityTypeBuilder<Pedido> e)
    {
        e.Property(x => x.Numero).HasMaxLength(30).IsRequired();
        e.HasOne(x => x.TabelaPreco).WithMany().HasForeignKey(x => x.TabelaPrecoId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.NomeEntrega).HasMaxLength(150);
        e.Property(x => x.IdempotencyKey).HasMaxLength(64);
        e.HasIndex(x => x.Numero).IsUnique();
        e.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        e.HasIndex(x => new { x.Estado, x.Tipo });
        e.HasIndex(x => new { x.MesaId, x.Estado });
        e.HasOne<Zona>().WithMany().HasForeignKey(x => x.ZonaId).OnDelete(DeleteBehavior.Restrict);
        // Uma mesa só pode ter um pedido aberto por conta (protege contra dois terminais a abrir a mesma mesa); as contas separadas têm números próprios.
        e.HasIndex(x => new { x.MesaId, x.ContaMesa }).IsUnique().HasFilter("[MesaId] IS NOT NULL AND [Estado] = 'Aberto'").HasDatabaseName("UX_Pedidos_MesaAberta");
        e.HasIndex(x => x.CriadoEmUtc);
        e.HasIndex(x => x.FechadoEmUtc);
        // Relatórios de períodos longos (vendas, pagamentos, painel): pedidos pagos por data de fecho, sem ir à tabela.
        e.HasIndex([nameof(Pedido.Estado), nameof(Pedido.FechadoEmUtc)], "IX_Pedidos_Relatorios")
            .IncludeProperties(x => new { x.Total, x.Desconto, x.Impostos, x.TaxaEntrega, x.Tipo, x.CriadoPorId, x.GarcomId, x.TotalPago });
        e.HasIndex(x => x.SessaoCaixaId);
        e.HasOne<Pedido>().WithMany().HasForeignKey(x => x.PedidoOrigemId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => x.PedidoOrigemId).HasFilter("[PedidoOrigemId] IS NOT NULL");
        e.HasIndex(x => x.ClienteId);
        e.HasOne(x => x.Garcom).WithMany().HasForeignKey(x => x.GarcomId);
        e.HasOne(x => x.Estafeta).WithMany().HasForeignKey(x => x.EstafetaId);
        e.HasOne(x => x.ConsumoFuncionario).WithMany().HasForeignKey(x => x.ConsumoFuncionarioId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.ConsumoBeneficiario).HasMaxLength(150);
        e.Property(x => x.MotivoConsumo).HasMaxLength(300);
        e.Property(x => x.ChaveConsumo).HasMaxLength(64);
        e.HasIndex(x => x.ChaveConsumo).IsUnique().HasFilter("[ChaveConsumo] IS NOT NULL");
        e.HasMany(x => x.Itens).WithOne(x => x.Pedido).HasForeignKey(x => x.PedidoId);
        e.HasMany(x => x.Historico).WithOne(x => x.Pedido).HasForeignKey(x => x.PedidoId);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Pedidos_Totais", "[Subtotal] >= 0 AND [Desconto] >= 0 AND [Impostos] >= 0 AND [TaxaEntrega] >= 0 AND [Total] >= 0 AND [TotalPago] >= 0");
            t.HasCheckConstraint("CK_Pedidos_Mesa", "[Tipo] <> 'Mesa' OR [MesaId] IS NOT NULL");
        });
    }
}

public class PedidoItemConfig : IEntityTypeConfiguration<PedidoItem>
{
    public void Configure(EntityTypeBuilder<PedidoItem> e)
    {
        e.Property(x => x.NomeProduto).HasMaxLength(150).IsRequired();
        e.Property(x => x.Unidade).HasMaxLength(10).IsRequired().HasDefaultValue("un");
        e.Property(x => x.Acompanhamentos).HasMaxLength(500);
        e.HasOne(x => x.Promocao).WithMany().HasForeignKey(x => x.PromocaoId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.PromocaoValor).HasPrecision(18, 2);
        e.HasOne(x => x.ItemOrigem).WithMany().HasForeignKey(x => x.ItemOrigemId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => x.ItemOrigemId).HasFilter("[ItemOrigemId] IS NOT NULL");
        e.HasIndex(x => x.PromocaoId).HasFilter("[PromocaoId] IS NOT NULL");
        e.HasMany(x => x.OpcoesAcompanhamento).WithOne(x => x.PedidoItem).HasForeignKey(x => x.PedidoItemId);
        e.HasIndex(x => new { x.EstadoCozinha, x.EnviadoCozinhaEmUtc });
        e.HasIndex(x => x.ProdutoId);
        // Relatórios: linhas de cada pedido com os valores, sem ir à tabela (a chave estrangeira mantém o seu índice).
        e.HasIndex([nameof(PedidoItem.PedidoId)], "IX_PedidoItens_Relatorios")
            .IncludeProperties(x => new { x.ProdutoId, x.Quantidade, x.Total, x.Cancelado, x.ValorImposto, x.TaxaImpostoPercentagem });
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_PedidoItens_Quantidade", "[Quantidade] > 0");
            t.HasCheckConstraint("CK_PedidoItens_Valores", "[PrecoUnitario] >= 0 AND [Desconto] >= 0 AND [Total] >= 0");
        });
    }
}

public class LancamentoEsperaConfig : IEntityTypeConfiguration<LancamentoEspera>
{
    public void Configure(EntityTypeBuilder<LancamentoEspera> e)
    {
        e.ToTable("LancamentosEspera");
        e.Property(l => l.Chave).HasMaxLength(64).IsRequired();
        e.HasIndex(l => l.Chave).IsUnique();
        e.HasOne(l => l.Pedido).WithMany().HasForeignKey(l => l.PedidoId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PedidoHistoricoConfig : IEntityTypeConfiguration<PedidoHistorico>
{
    public void Configure(EntityTypeBuilder<PedidoHistorico> e)
    {
        e.Property(x => x.Accao).HasMaxLength(50).IsRequired();
        e.Property(x => x.EstadoAnterior).HasMaxLength(30);
        e.Property(x => x.EstadoNovo).HasMaxLength(30);
        e.HasOne<PedidoItem>().WithMany().HasForeignKey(x => x.PedidoItemId);
        e.HasIndex(x => new { x.PedidoId, x.DataUtc });
    }
}

public class TransferenciaMesaConfig : IEntityTypeConfiguration<TransferenciaMesa>
{
    public void Configure(EntityTypeBuilder<TransferenciaMesa> e)
    {
        e.HasOne(x => x.MesaOrigem).WithMany().HasForeignKey(x => x.MesaOrigemId);
        e.HasOne(x => x.MesaDestino).WithMany().HasForeignKey(x => x.MesaDestinoId);
        e.HasIndex(x => x.PedidoId);
    }
}

public class TerminalConfig : IEntityTypeConfiguration<Terminal>
{
    public void Configure(EntityTypeBuilder<Terminal> e)
    {
        e.HasIndex(x => x.Nome).IsUnique();
        e.HasIndex(x => x.Numero).IsUnique().HasFilter("[Numero] IS NOT NULL");
        e.Property(x => x.AgenteTokenHash).HasMaxLength(64);
        e.Property(x => x.AgenteImpressoras).HasMaxLength(4000);
        e.Property(x => x.AgenteVersao).HasMaxLength(40);
        e.Property(x => x.VistoEndereco).HasMaxLength(64);
        e.Property(x => x.TabletsCodigoHash).HasMaxLength(64);
        e.Property(x => x.VisorTipo).HasConversion<string>().HasMaxLength(20).HasDefaultValue(TipoVisor.Nenhum).HasSentinel((TipoVisor)(-1));
        e.Property(x => x.VisorProtocolo).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ProtocoloVisor.EscPos).HasSentinel((ProtocoloVisor)(-1));
        e.Property(x => x.VisorVelocidade).HasDefaultValue(9600);
        e.Property(x => x.VisorColunas).HasDefaultValue(20);
        e.Property(x => x.VisorPorta).HasMaxLength(20);
        e.Property(x => x.VisorEcra).HasMaxLength(64);
        e.Property(x => x.VisorChave).HasMaxLength(64);
        e.Property(x => x.EcraEscala).HasDefaultValue(100);
        e.Property(x => x.BalancaModo).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ModoBalanca.Nenhuma).HasSentinel((ModoBalanca)(-1));
        e.Property(x => x.BalancaFormato).HasConversion<string>().HasMaxLength(20).HasDefaultValue(FormatoSerie.Oito_N_1).HasSentinel((FormatoSerie)(-1));
        e.Property(x => x.BalancaVelocidade).HasDefaultValue(9600);
        e.Property(x => x.BalancaPorta).HasMaxLength(20);
        e.Property(x => x.AgentePortas).HasMaxLength(4000);
        e.Property(x => x.AgenteEcras).HasMaxLength(4000);
        // Vários postos ligam tablets, cada um com o seu código: o código de emparelhamento indica um só posto.
        e.HasIndex(x => x.TabletsCodigoHash).IsUnique().HasFilter("[TabletsCodigoHash] IS NOT NULL").HasDatabaseName("UX_Terminais_TabletsCodigoHash");
    }
}

public class AparelhoConfig : IEntityTypeConfiguration<Aparelho>
{
    public void Configure(EntityTypeBuilder<Aparelho> e)
    {
        e.ToTable("Aparelhos");
        e.HasOne(x => x.Terminal).WithMany().HasForeignKey(x => x.TerminalId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.Nome).HasMaxLength(60);
        e.Property(x => x.Modelo).HasMaxLength(100);
        e.Property(x => x.VersaoApp).HasMaxLength(30);
        e.Property(x => x.ActualizarErro).HasMaxLength(200);
        e.Property(x => x.TokenHash).HasMaxLength(64);
        e.HasIndex(x => x.TokenHash).IsUnique();
        e.Property(x => x.VistoEndereco).HasMaxLength(64);
        e.Property(x => x.MotivoBloqueio).HasMaxLength(200);
        e.Property(x => x.Zonas).HasMaxLength(400);
        e.HasIndex(x => new { x.TerminalId, x.Estado });
    }
}

public class MetodoPagamentoConfig : IEntityTypeConfiguration<MetodoPagamento>
{
    public void Configure(EntityTypeBuilder<MetodoPagamento> e)
    {
        e.Property(x => x.Codigo).HasMaxLength(20).IsRequired();
        e.HasIndex(x => x.Codigo).IsUnique();
    }
}

public class SessaoCaixaConfig : IEntityTypeConfiguration<SessaoCaixa>
{
    public void Configure(EntityTypeBuilder<SessaoCaixa> e)
    {
        // Vários operadores podem ter sessão aberta no mesmo terminal; cada utilizador só uma de cada vez.
        e.HasIndex(x => new { x.TerminalId, x.Estado });
        e.HasIndex(x => x.UtilizadorAberturaId).IsUnique().HasFilter("[Estado] = 'Aberta'").HasDatabaseName("UX_SessoesCaixa_UtilizadorAberta");
        e.HasIndex(x => new { x.UtilizadorAberturaId, x.Estado });
        e.HasIndex(x => x.AbertaEmUtc);
        e.HasMany(x => x.Movimentos).WithOne(x => x.SessaoCaixa).HasForeignKey(x => x.SessaoCaixaId);
        e.HasMany(x => x.LinhasFecho).WithOne(x => x.SessaoCaixa).HasForeignKey(x => x.SessaoCaixaId);
        e.ToTable(t => t.HasCheckConstraint("CK_SessoesCaixa_Fundo", "[FundoInicial] >= 0"));
        e.HasOne(x => x.DiaOperacao).WithMany(x => x.Sessoes).HasForeignKey(x => x.DiaOperacaoId);
    }
}

public class DiaOperacaoConfig : IEntityTypeConfiguration<DiaOperacao>
{
    public void Configure(EntityTypeBuilder<DiaOperacao> e)
    {
        e.ToTable("DiasOperacao");
        // Cada data só uma vez (um dia anulado por engano não ocupa a data); no máximo um dia aberto de cada vez.
        e.HasIndex(x => x.Data).IsUnique().HasFilter("[Estado] <> 'Anulado'");
        e.Property(x => x.MotivoAnulacao).HasMaxLength(500);
        e.HasIndex(x => x.Estado).IsUnique().HasFilter("[Estado] = 'Aberto'").HasDatabaseName("UX_DiasOperacao_Aberto");
        e.HasIndex(x => x.Numero).IsUnique().HasFilter("[Numero] IS NOT NULL");
        e.Property(x => x.Numero).HasMaxLength(30);
        e.Property(x => x.Resumo).HasColumnType("nvarchar(max)");
        e.Property(x => x.MotivoReabertura).HasMaxLength(500);
    }
}

public class FechoDiaAnteriorConfig : IEntityTypeConfiguration<FechoDiaAnterior>
{
    public void Configure(EntityTypeBuilder<FechoDiaAnterior> e)
    {
        e.ToTable("FechosDiaAnteriores");
        e.HasOne(x => x.DiaOperacao).WithMany(x => x.FechosAnteriores).HasForeignKey(x => x.DiaOperacaoId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.Numero).HasMaxLength(30);
        e.Property(x => x.Resumo).HasColumnType("nvarchar(max)");
        e.Property(x => x.ObservacoesFecho).HasMaxLength(1000);
        e.Property(x => x.MotivoReabertura).HasMaxLength(500);
    }
}

public class MovimentoCaixaConfig : IEntityTypeConfiguration<MovimentoCaixa>
{
    public void Configure(EntityTypeBuilder<MovimentoCaixa> e)
    {
        e.HasOne<Domain.Pessoal.Despesa>().WithMany().HasForeignKey(x => x.DespesaId);
        e.HasIndex(x => x.DataUtc);
        e.ToTable(t => t.HasCheckConstraint("CK_MovimentosCaixa_Valor", "[Valor] > 0"));
    }
}

public class FechoCaixaLinhaConfig : IEntityTypeConfiguration<FechoCaixaLinha>
{
    public void Configure(EntityTypeBuilder<FechoCaixaLinha> e) =>
        e.HasIndex(x => new { x.SessaoCaixaId, x.MetodoPagamentoId }).IsUnique();
}

public class PagamentoConfig : IEntityTypeConfiguration<Pagamento>
{
    public void Configure(EntityTypeBuilder<Pagamento> e)
    {
        e.Property(x => x.IdempotencyKey).HasMaxLength(64).IsRequired();
        e.Property(x => x.Referencia).HasMaxLength(100);
        e.HasIndex(x => x.IdempotencyKey).IsUnique();
        e.HasIndex(x => x.PedidoId);
        e.HasIndex(x => new { x.SessaoCaixaId, x.Estado });
        e.HasIndex(x => x.DataUtc);
        e.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Pagamentos_Valores", "[Valor] > 0 AND [ValorRecebido] >= [Valor] AND [Troco] >= 0");
            t.HasCheckConstraint("CK_Pagamentos_Gorjeta", "[Gorjeta] >= 0");
        });
    }
}

public class ReciboConfig : IEntityTypeConfiguration<Recibo>
{
    public void Configure(EntityTypeBuilder<Recibo> e)
    {
        e.Property(x => x.Numero).HasMaxLength(30).IsRequired();
        e.HasIndex(x => x.Numero).IsUnique();
        e.HasIndex(x => x.PedidoId);
    }
}

public class SerieDocumentoConfig : IEntityTypeConfiguration<SerieDocumento>
{
    public void Configure(EntityTypeBuilder<SerieDocumento> e)
    {
        e.Property(x => x.Codigo).HasMaxLength(10).IsRequired();
        e.Property(x => x.Prefixo).HasMaxLength(10).IsRequired();
        e.HasIndex(x => new { x.Codigo, x.Ano }).IsUnique();
    }
}

public class PedidoItemAcompanhamentoConfig : IEntityTypeConfiguration<PedidoItemAcompanhamento>
{
    public void Configure(EntityTypeBuilder<PedidoItemAcompanhamento> e)
    {
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.HasOne(x => x.OpcaoAcompanhamento).WithMany().HasForeignKey(x => x.OpcaoAcompanhamentoId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.PedidoItemId, x.OpcaoAcompanhamentoId }).IsUnique();
    }
}

public class GrupoAcompanhamentosConfig : IEntityTypeConfiguration<GrupoAcompanhamentos>
{
    public void Configure(EntityTypeBuilder<GrupoAcompanhamentos> e)
    {
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.HasIndex(x => x.Nome).IsUnique();
        e.HasMany(x => x.Opcoes).WithOne(x => x.Grupo).HasForeignKey(x => x.GrupoId);
        e.ToTable(t => t.HasCheckConstraint("CK_GruposAcompanhamentos_Escolhas", "[Minimo] >= 0 AND [Maximo] >= 1 AND [Maximo] >= [Minimo]"));
    }
}

public class OpcaoAcompanhamentoConfig : IEntityTypeConfiguration<OpcaoAcompanhamento>
{
    public void Configure(EntityTypeBuilder<OpcaoAcompanhamento> e)
    {
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.HasMany(x => x.Itens).WithOne(x => x.Opcao).HasForeignKey(x => x.OpcaoId);
    }
}

public class OpcaoAcompanhamentoItemConfig : IEntityTypeConfiguration<OpcaoAcompanhamentoItem>
{
    public void Configure(EntityTypeBuilder<OpcaoAcompanhamentoItem> e)
    {
        e.HasOne(x => x.Artigo).WithMany().HasForeignKey(x => x.ArtigoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.UnidadeMedida).WithMany().HasForeignKey(x => x.UnidadeMedidaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.OpcaoId, x.ArtigoId }).IsUnique();
        e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.Restrict);
        e.ToTable(t => t.HasCheckConstraint("CK_OpcoesAcompanhamentoItens_Quantidade", "[Quantidade] > 0"));
    }
}

public class ProdutoGrupoAcompanhamentosConfig : IEntityTypeConfiguration<ProdutoGrupoAcompanhamentos>
{
    public void Configure(EntityTypeBuilder<ProdutoGrupoAcompanhamentos> e)
    {
        e.HasKey(x => new { x.ProdutoId, x.GrupoId });
        e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId);
        e.HasOne(x => x.Grupo).WithMany(x => x.Produtos).HasForeignKey(x => x.GrupoId);
    }
}

public class CategoriaGrupoAcompanhamentosConfig : IEntityTypeConfiguration<CategoriaGrupoAcompanhamentos>
{
    public void Configure(EntityTypeBuilder<CategoriaGrupoAcompanhamentos> e)
    {
        e.ToTable("CategoriasGruposAcompanhamentos");
        e.HasKey(x => new { x.CategoriaId, x.GrupoId });
        // Ao apagar a categoria, o serviço retira-a dos grupos.
        e.HasOne(x => x.Categoria).WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Grupo).WithMany(x => x.Categorias).HasForeignKey(x => x.GrupoId);
    }
}

public class ExcepcaoGrupoAcompanhamentosConfig : IEntityTypeConfiguration<ExcepcaoGrupoAcompanhamentos>
{
    public void Configure(EntityTypeBuilder<ExcepcaoGrupoAcompanhamentos> e)
    {
        e.ToTable("ExcepcoesGruposAcompanhamentos");
        e.HasKey(x => new { x.ProdutoId, x.GrupoId });
        e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId);
        e.HasOne(x => x.Grupo).WithMany(x => x.Excepcoes).HasForeignKey(x => x.GrupoId);
    }
}

public class PromocaoConfig : IEntityTypeConfiguration<Promocao>
{
    public void Configure(EntityTypeBuilder<Promocao> e)
    {
        e.ToTable("Promocoes", t => t.HasCheckConstraint("CK_Promocoes_Datas", "[DataFim] >= [DataInicio]"));
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.HasMany(x => x.Alvos).WithOne().HasForeignKey(x => x.PromocaoId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Zonas).WithOne().HasForeignKey(x => x.PromocaoId).OnDelete(DeleteBehavior.Cascade);
        e.HasIndex(x => new { x.Activo, x.DataInicio, x.DataFim });
    }
}

public class PromocaoAlvoConfig : IEntityTypeConfiguration<PromocaoAlvo>
{
    public void Configure(EntityTypeBuilder<PromocaoAlvo> e)
    {
        e.ToTable("PromocoesAlvos");
        e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne(x => x.Categoria).WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PromocaoZonaConfig : IEntityTypeConfiguration<PromocaoZona>
{
    public void Configure(EntityTypeBuilder<PromocaoZona> e)
    {
        e.ToTable("PromocoesZonas");
        e.HasOne<Zona>().WithMany().HasForeignKey(x => x.ZonaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.PromocaoId, x.ZonaId }).IsUnique();
    }
}

public class MenuConfig : IEntityTypeConfiguration<Menu>
{
    public void Configure(EntityTypeBuilder<Menu> e)
    {
        e.ToTable("Menus");
        e.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        e.Property(x => x.Titulo).HasMaxLength(150);
        e.Property(x => x.Rodape).HasMaxLength(300);
        e.Property(x => x.ChavePublica).HasMaxLength(32).IsRequired();
        e.Property(x => x.CorDestaque).HasMaxLength(7);
        e.HasOne<Produto>().WithMany().HasForeignKey(x => x.PratoDoDiaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => x.Nome).IsUnique();
        e.HasIndex(x => x.ChavePublica).IsUnique();
        e.HasOne(x => x.TabelaPreco).WithMany().HasForeignKey(x => x.TabelaPrecoId).OnDelete(DeleteBehavior.Restrict);
        e.HasMany(x => x.Categorias).WithOne().HasForeignKey(x => x.MenuId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.ProdutosOcultos).WithOne().HasForeignKey(x => x.MenuId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.PratosDoDia).WithOne().HasForeignKey(x => x.MenuId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class MenuPratoDoDiaConfig : IEntityTypeConfiguration<MenuPratoDoDia>
{
    public void Configure(EntityTypeBuilder<MenuPratoDoDia> e)
    {
        e.ToTable("MenusPratosDoDia");
        e.HasOne<Produto>().WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.MenuId, x.ProdutoId }).IsUnique();
    }
}

public class MenuCategoriaConfig : IEntityTypeConfiguration<MenuCategoria>
{
    public void Configure(EntityTypeBuilder<MenuCategoria> e)
    {
        e.ToTable("MenusCategorias");
        e.HasOne<Categoria>().WithMany().HasForeignKey(x => x.CategoriaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.MenuId, x.CategoriaId }).IsUnique();
    }
}

public class MenuProdutoOcultoConfig : IEntityTypeConfiguration<MenuProdutoOculto>
{
    public void Configure(EntityTypeBuilder<MenuProdutoOculto> e)
    {
        e.ToTable("MenusProdutosOcultos");
        e.HasOne<Produto>().WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.MenuId, x.ProdutoId }).IsUnique();
    }
}
