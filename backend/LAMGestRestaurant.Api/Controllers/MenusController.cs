using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>
/// Menus do restaurante (Produtos → Menus): gerem-se com produtos.gerir; vêem-se e imprimem-se com produtos.ver. Os menus
/// públicos abrem-se sem sessão pela chave do endereço (QR nas mesas, televisor), só com o que está no menu.
/// </summary>
[ApiController]
[Route("api/menus")]
public class MenusController(ServicoMenus menus) : ControllerBase
{
    [HttpGet]
    [ExigeAlgumaPermissao(Permissoes.ProdutosVer, Permissoes.ProdutosGerir)]
    public Task<IReadOnlyList<MenuDto>> Listar(CancellationToken ct, bool incluirInactivos = false) => menus.ListarAsync(incluirInactivos, ct);

    [HttpPost]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public Task<MenuDto> Criar(GuardarMenu dados) => menus.CriarAsync(dados);

    [HttpPut("{id:int}")]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public Task<MenuDto> Editar(int id, GuardarMenu dados) => menus.EditarAsync(id, dados);

    [HttpPost("{id:int}/activo")]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public Task<MenuDto> Activo(int id, AlterarActivo dados) => menus.DefinirActivoAsync(id, dados.Activo);

    [HttpPost("{id:int}/nova-chave")]
    [ExigePermissao(Permissoes.ProdutosGerir)]
    public Task<MenuDto> NovaChave(int id) => menus.NovaChaveAsync(id);

    /// <summary>O menu pronto a desenhar (pré-visualização e impressão), com os preços de agora.</summary>
    [HttpGet("{id:int}/gerado")]
    [ExigeAlgumaPermissao(Permissoes.ProdutosVer, Permissoes.ProdutosGerir)]
    public Task<MenuGerado> Gerado(int id, CancellationToken ct) => menus.GerarAsync(id, ct);

    /// <summary>O menu como ficaria com estes dados, sem gravar (pré-visualização do editor).</summary>
    [HttpPost("pre-visualizar")]
    [ExigeAlgumaPermissao(Permissoes.ProdutosVer, Permissoes.ProdutosGerir)]
    public Task<MenuGerado> PreVisualizar(GuardarMenu dados, int? id, CancellationToken ct) => menus.PreVisualizarAsync(dados, id, ct);

    [HttpGet("publico/{chave}")]
    [AllowAnonymous]
    public async Task<IActionResult> Publico(string chave, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return await menus.GerarPublicoAsync(chave, ct) is { } menu
            ? Ok(menu)
            : Problem(statusCode: StatusCodes.Status404NotFound, title: "Menu indisponível",
                detail: "Este menu já não está disponível. Peça o menu ao empregado.");
    }

    [HttpGet("publico/{chave}/logotipo")]
    [AllowAnonymous]
    public async Task<IActionResult> Logotipo(string chave, CancellationToken ct) =>
        await menus.LogotipoPublicoAsync(chave, ct) is { } img ? File(img.Dados, img.Tipo) : NotFound();

    [HttpGet("publico/{chave}/imagens/{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Imagem(string chave, Guid id, CancellationToken ct)
    {
        if (await menus.ImagemPublicaAsync(chave, id, ct) is not { } img)
            return NotFound();
        Response.Headers.CacheControl = "public, max-age=86400";
        return File(img.Dados, img.Tipo);
    }
}
