using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Licencas;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>Licença do sistema. O estado é público (ecrã de entrada e avisos); activar exige configuracoes.gerir.</summary>
[ApiController]
[Route("api/licenca")]
public class LicencaController(ServicoLicenca licenca) : ControllerBase
{
    [HttpGet("estado")]
    [AllowAnonymous]
    public Task<EstadoLicencaDto> Estado(CancellationToken ct) => licenca.EstadoAsync(ct);

    [HttpGet("historico")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<IReadOnlyList<LicencaDto>> Historico(CancellationToken ct) => licenca.HistoricoAsync(ct);

    /// <summary>Activa a licença emitida pelo gerador da LAM company (texto «LAMGEST1.…» ou o conteúdo do ficheiro .lic).</summary>
    [HttpPost("activar")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<EstadoLicencaDto> Activar(ActivarLicenca dados) => licenca.ActivarAsync(dados.Texto);

    /// <summary>O que diz a licença a pôr no lugar da actual, para as comparar. Não altera nada.</summary>
    [HttpPost("ler")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<LicencaLidaDto> Ler(LicencaParaTroca pedido, CancellationToken ct) => licenca.LerAsync(pedido, ct);

    /// <summary>Retira a licença em uso com o código de instalação. Só no próprio servidor.</summary>
    [HttpPost("retirar")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public Task<EstadoLicencaDto> Retirar(RetirarLicenca pedido, CancellationToken ct)
    {
        ExigirServidor();
        return licenca.RetirarAsync(pedido, ct);
    }

    /// <summary>Troca a licença em uso por outra com o código de instalação, mesmo que termine antes. Só no próprio servidor.</summary>
    [HttpPost("trocar")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public Task<EstadoLicencaDto> Trocar(TrocarLicenca pedido, CancellationToken ct)
    {
        ExigirServidor();
        return licenca.TrocarAsync(pedido, ct);
    }

    private void ExigirServidor(string mensagem = "Retirar ou trocar a licença só se faz no computador do servidor.")
    {
        if (!RecuperacaoController.NoProprioServidor(HttpContext))
            throw new AcessoNegadoException(mensagem);
    }

    /// <summary>Retira o bloqueio «relógio atrasado» com o código da LAM Company («LAMGESTR1.…»), depois de acertar a data.</summary>
    [HttpPost("desbloquear-relogio")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<EstadoLicencaDto> DesbloquearRelogio(DesbloquearRelogio dados) => licenca.DesbloquearRelogioAsync(dados.Codigo);

    /// <summary>O mesmo com o código de instalação, sem pedir nada à LAM Company. Só no próprio servidor.</summary>
    [HttpPost("desbloquear-relogio/instalacao")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    [EnableRateLimiting(LimitesPedidos.Entrada)]
    public Task<EstadoLicencaDto> DesbloquearRelogioInstalacao(DesbloquearRelogioInstalacao pedido, CancellationToken ct)
    {
        ExigirServidor("Desbloquear o relógio com o código de instalação só se faz no computador do servidor.");
        return licenca.DesbloquearRelogioAsync(pedido, ct);
    }

    /// <summary>Consulta já pela internet se a LAM Company suspendeu ou reactivou a licença (normalmente de hora a hora).</summary>
    [HttpPost("verificar")]
    [ExigePermissao(Permissoes.ConfiguracoesGerir)]
    public Task<VerificacaoRemotaDto> Verificar(CancellationToken ct) => licenca.VerificarRemotoAsync(ct);
}
