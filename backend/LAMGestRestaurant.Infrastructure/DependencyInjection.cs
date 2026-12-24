using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Infrastructure.Auditoria;
using LAMGestRestaurant.Infrastructure.Impressao;
using LAMGestRestaurant.Infrastructure.Dados;
using LAMGestRestaurant.Infrastructure.Identidade;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LAMGestRestaurant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfraestrutura(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Connection string 'Default' não configurada. Em desenvolvimento use 'dotnet user-secrets'; " +
                "em produção defina a variável de ambiente ConnectionStrings__Default. Ver README.md.");

        services.AddSingleton(TimeProvider.System);
        services.AddHttpClient<Application.Sistema.IConsultaLojas, Lojas.ConsultaLojasHttp>();
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connectionString,
            sql => sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)
                // Consultas válidas em todas as versões suportadas (SQL Server 2016 ou mais recente), não só na 2022.
                .UseCompatibilityLevel(130)));

        services.AddIdentity<Utilizador, Perfil>(o =>
            {
                o.Password.RequiredLength = 8;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
                o.User.RequireUniqueEmail = false;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddClaimsPrincipalFactory<FabricaClaims>()
            .AddErrorDescriber<DescritorErrosIdentidade>();

        // Revalida o carimbo de segurança a cada minuto: alterações de perfis/permissões ou
        // desactivação de contas reflectem-se rapidamente nas sessões abertas.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IAuditoria, ServicoAuditoria>();
        services.AddScoped<SemeadorDados>();
        services.AddScoped<ServicoUtilizadores>();
        services.AddSingleton<CodigoInstalacao>();
        services.AddScoped<IVerificacaoCodigoInstalacao, VerificacaoCodigoInstalacao>();
        services.AddScoped<ServicoRecuperacao>();
        services.AddScoped<ServicoPin>();
        services.AddScoped<ServicoEntradaRemota>();
        services.AddScoped<IConsultaUtilizadores, ConsultaUtilizadores>();

        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IDispositivoImpressao, ImpressoraWindows>();
            services.AddSingleton<IPrevisaoImpressao, PrevisaoWindows>();
        }
        else
        {
            services.AddSingleton<IDispositivoImpressao, SemImpressoras>();
            services.AddSingleton<IPrevisaoImpressao, SemPrevisao>();
        }
        services.AddScoped<Imagens.ServicoImagens>();
        services.AddScoped<Sistema.ServicoEstadoSistema>();
        services.AddScoped<Sistema.ServicoLimpeza>();
        services.AddSingleton<IGeradorPdf, GeradorPdf>();
        services.AddSingleton<Application.Catalogo.INavegadorPdf, NavegadorPdfEdge>();
        services.AddSingleton<Application.Catalogo.ILeitorFolhaExcel, Importacao.LeitorFolhaExcel>();
        services.AddSingleton<Application.Catalogo.IEscritorModeloImportacao, Importacao.EscritorModeloImportacao>();
        services.AddSingleton<FilaImpressao>();
        services.AddSingleton<IFilaImpressao>(sp => sp.GetRequiredService<FilaImpressao>());
        services.AddHostedService(sp => sp.GetRequiredService<FilaImpressao>());
        services.AddSingleton<Application.Pessoal.IClienteLeitorRede, Assiduidade.ClienteZkTcp>();
        services.AddSingleton<Application.Pessoal.ICifraSegredos, Assiduidade.CifraSegredos>();
        services.AddHostedService<Assiduidade.LeituraLeitoresRede>();
        services.AddSingleton<Application.Sistema.IProgramaTunel, AcessoRemoto.ProgramaCloudflared>();
        services.AddHostedService<AcessoRemoto.TunelCloudflare>();
        services.AddHttpClient<Application.Licencas.IConsultaDns, Licencas.ConsultaDnsHttps>();
        services.AddHostedService<Licencas.VerificacaoLicencaRemota>();
        return services;
    }
}
