using LAMGestRestaurant.Domain.Agenda;
using LAMGestRestaurant.Domain.Sala;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LAMGestRestaurant.Infrastructure.Dados.Configuracoes;

public class ServicoAgendaConfig : IEntityTypeConfiguration<ServicoAgenda>
{
    public void Configure(EntityTypeBuilder<ServicoAgenda> e)
    {
        e.ToTable("ServicosAgenda", t => t.HasCheckConstraint("CK_ServicosAgenda_Duracao", "[DuracaoMinutos] > 0"));
        e.HasIndex(x => x.ProdutoId).IsUnique();
        e.HasMany(x => x.Lugares).WithOne().HasForeignKey(x => x.ServicoAgendaId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ServicoAgendaLugarConfig : IEntityTypeConfiguration<ServicoAgendaLugar>
{
    public void Configure(EntityTypeBuilder<ServicoAgendaLugar> e)
    {
        e.ToTable("ServicosAgendaLugares");
        e.HasOne<Mesa>().WithMany().HasForeignKey(x => x.MesaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.ServicoAgendaId, x.MesaId }).IsUnique();
    }
}

public class ProfissionalConfig : IEntityTypeConfiguration<Profissional>
{
    public void Configure(EntityTypeBuilder<Profissional> e)
    {
        e.ToTable("Profissionais");
        e.Property(x => x.Nome).HasMaxLength(150).IsRequired();
        e.HasIndex(x => x.Nome).IsUnique();
        e.HasIndex(x => x.FuncionarioId).IsUnique().HasFilter("[FuncionarioId] IS NOT NULL");
        e.HasMany(x => x.Servicos).WithOne().HasForeignKey(x => x.ProfissionalId).OnDelete(DeleteBehavior.Cascade);
        e.HasMany(x => x.Horarios).WithOne().HasForeignKey(x => x.ProfissionalId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProfissionalServicoConfig : IEntityTypeConfiguration<ProfissionalServico>
{
    public void Configure(EntityTypeBuilder<ProfissionalServico> e)
    {
        e.ToTable("ProfissionaisServicos");
        e.HasOne<ServicoAgenda>().WithMany().HasForeignKey(x => x.ServicoAgendaId).OnDelete(DeleteBehavior.Restrict);
        e.HasIndex(x => new { x.ProfissionalId, x.ServicoAgendaId }).IsUnique();
    }
}

public class HorarioProfissionalConfig : IEntityTypeConfiguration<HorarioProfissional>
{
    public void Configure(EntityTypeBuilder<HorarioProfissional> e)
    {
        e.ToTable("HorariosProfissionais", t => t.HasCheckConstraint("CK_HorariosProfissionais_Horas", "[Fim] > [Inicio]"));
        e.HasIndex(x => new { x.ProfissionalId, x.DiaSemana }).IsUnique();
    }
}

public class BloqueioAgendaConfig : IEntityTypeConfiguration<BloqueioAgenda>
{
    public void Configure(EntityTypeBuilder<BloqueioAgenda> e)
    {
        e.ToTable("BloqueiosAgenda", t => t.HasCheckConstraint("CK_BloqueiosAgenda_Periodo", "[FimUtc] > [InicioUtc]"));
        e.HasIndex(x => new { x.ProfissionalId, x.InicioUtc });
    }
}

public class MarcacaoConfig : IEntityTypeConfiguration<Marcacao>
{
    public void Configure(EntityTypeBuilder<Marcacao> e)
    {
        e.ToTable("Marcacoes", t => t.HasCheckConstraint("CK_Marcacoes_Periodo", "[FimUtc] > [InicioUtc]"));
        e.Property(x => x.IdempotencyKey).HasMaxLength(64);
        e.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        e.HasIndex(x => x.InicioUtc);
        e.HasIndex(x => new { x.ClienteId, x.InicioUtc });
        e.HasMany(x => x.Servicos).WithOne(x => x.Marcacao).HasForeignKey(x => x.MarcacaoId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class MarcacaoServicoConfig : IEntityTypeConfiguration<MarcacaoServico>
{
    public void Configure(EntityTypeBuilder<MarcacaoServico> e)
    {
        e.ToTable("MarcacoesServicos", t => t.HasCheckConstraint("CK_MarcacoesServicos_Periodo", "[FimUtc] > [InicioUtc]"));
        e.HasIndex(x => new { x.ProfissionalId, x.InicioUtc });
        e.HasIndex(x => new { x.MesaId, x.InicioUtc });
    }
}
