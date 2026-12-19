using System.Security.Claims;
using LAMGestRestaurant.Licenciamento;

namespace LAMGestRestaurant.Application.Seguranca;

/// <summary>
/// Permissões de cada módulo opcional da licença (<see cref="ModulosLicenca"/>). Um módulo excluído na licença desliga as suas
/// permissões para todos (também o Administrador): os menus desaparecem e o servidor recusa as operações. Nada é apagado:
/// com uma licença que volte a incluir o módulo, as permissões dos perfis voltam a valer.
/// </summary>
public static class ModulosPermissoes
{
    private static readonly IReadOnlyDictionary<string, string[]> Prefixos = new Dictionary<string, string[]>
    {
        [ModulosLicenca.Cartoes] = ["cartoes."],
        [ModulosLicenca.Reservas] = ["reservas.", "marcacoes."],
        [ModulosLicenca.Delivery] = ["delivery."],
        [ModulosLicenca.Cozinha] = ["cozinha."],
        [ModulosLicenca.Stock] = ["stock.", "compras.", "receitas."],
        [ModulosLicenca.Despesas] = ["despesas."],
        [ModulosLicenca.Funcionarios] = ["funcionarios.", "assiduidade."],
        [ModulosLicenca.Promocoes] = ["promocoes."],
        [ModulosLicenca.Lojas] = ["lojas."],
        [ModulosLicenca.AcessoRemoto] = [Permissoes.AcessoRemoto],
    };

    /// <summary>Módulo opcional a que a permissão pertence, ou null (módulo essencial, sempre incluído).</summary>
    public static string? ModuloDe(string permissao) =>
        Prefixos.FirstOrDefault(m => m.Value.Any(p => p.EndsWith('.') ? permissao.StartsWith(p, StringComparison.Ordinal) : permissao == p)).Key;

    /// <summary>Permissões desligadas pelos módulos excluídos.</summary>
    public static IReadOnlySet<string> Desligadas(IReadOnlyList<string>? excluidos) =>
        excluidos is not { Count: > 0 } ? new HashSet<string>()
            : Permissoes.Todas.Keys.Where(p => ModuloDe(p) is { } m && excluidos.Contains(m)).ToHashSet();

    /// <summary>Retira da sessão as permissões dos módulos excluídos. Devolve quantas retirou.</summary>
    public static int Retirar(ClaimsPrincipal principal, IReadOnlyList<string>? excluidos)
    {
        var desligadas = Desligadas(excluidos);
        if (desligadas.Count == 0) return 0;
        var n = 0;
        foreach (var identidade in principal.Identities)
            foreach (var c in identidade.FindAll(c => c.Type == Permissoes.ClaimType && desligadas.Contains(c.Value)).ToList())
            {
                identidade.RemoveClaim(c);
                n++;
            }
        return n;
    }
}
