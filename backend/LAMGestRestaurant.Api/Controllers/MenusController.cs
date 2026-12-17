using System.Security.Cryptography;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Catalogo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;

namespace LAMGestRestaurant.Api.Controllers;

/// <summary>
/// Menus do restaurante (Produtos → Menus): gerem-se com produtos.gerir; vêem-se e imprimem-se com produtos.ver. Os menus
/// públicos abrem-se sem sessão pela chave do endereço (QR nas mesas, televisor), só com o que está no menu.
/// </summary>
[ApiController]
[Route("api/menus")]
public class MenusController(ServicoMenus menus, INavegadorPdf navegador, IDataProtectionProvider proteccao, IServer servidor) : ControllerBase
{
    /// <summary>Ficha de 2 minutos que deixa o navegador do servidor (sem sessão) ler este menu para o PDF.</summary>
    private ITimeLimitedDataProtector Fichas => proteccao.CreateProtector("LAMGest.MenuPdf.v1").ToTimeLimitedDataProtector();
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

    /// <summary>
    /// PDF do menu no papel escolhido (por omissão o do menu), gerado no servidor: não depende da impressora predefinida do
    /// Windows (que pode ser a XPS). O navegador do servidor abre a página de impressão com uma ficha de 2 minutos.
    /// </summary>
    [HttpGet("{id:int}/pdf")]
    [ExigeAlgumaPermissao(Permissoes.ProdutosVer, Permissoes.ProdutosGerir)]
    public async Task<IActionResult> Pdf(int id, PapelMenu? papel, CancellationToken ct)
    {
        var menu = await menus.GerarAsync(id, ct);
        var folha = papel ?? menu.Papel;
        var ficha = Fichas.Protect(id.ToString(System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromMinutes(2));
        var endereco = new Uri(EnderecoLocal(), $"/menu/imprimir/{id}?papel={folha}&ficha={Uri.EscapeDataString(ficha)}");
        var pdf = await navegador.ImprimirAsync(endereco, ct);
        var nome = string.Concat(menu.Nome.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '-')).Trim();
        return File(pdf, "application/pdf", $"Menu {(nome.Length > 0 ? nome : id.ToString(System.Globalization.CultureInfo.InvariantCulture))} {(folha == PapelMenu.Ecra ? "Ecra" : folha)}.pdf");
    }

    /// <summary>O menu para o navegador do servidor que gera o PDF: só com a ficha válida deste menu; imagens dentro do menu.</summary>
    [HttpGet("{id:int}/gerado-pdf")]
    [AllowAnonymous]
    public async Task<IActionResult> GeradoPdf(int id, string? ficha, CancellationToken ct)
    {
        string? lido = null;
        try
        {
            if (!string.IsNullOrEmpty(ficha)) lido = Fichas.Unprotect(ficha);
        }
        catch (CryptographicException)
        {
        }
        if (lido != id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Menu indisponível", detail: "Este endereço de impressão já expirou.");
        Response.Headers.CacheControl = "no-store";
        return Ok(await menus.GerarComImagensAsync(id, ct));
    }

    /// <summary>Endereço deste servidor visto de dentro (localhost): prefere http; «0.0.0.0», «*» e «+» passam a 127.0.0.1.</summary>
    private Uri EnderecoLocal()
    {
        var enderecos = servidor.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        var escolhido = enderecos.FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            ?? enderecos.FirstOrDefault()
            ?? $"{Request.Scheme}://{Request.Host}";
        foreach (var geral in new[] { "://0.0.0.0", "://[::]", "://*", "://+" })
            escolhido = escolhido.Replace(geral, "://127.0.0.1", StringComparison.Ordinal);
        return new Uri(escolhido.TrimEnd('/') + "/");
    }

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
