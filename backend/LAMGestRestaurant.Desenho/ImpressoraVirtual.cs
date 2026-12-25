namespace LAMGestRestaurant.Application.Impressao;

/// <summary>Impressoras do Windows que não têm papel: gravam um ficheiro.</summary>
public static class ImpressoraVirtual
{
    /// <summary>«Microsoft XPS Document Writer» (grava OXPS, que muitos computadores não abrem) ou «Microsoft Print to PDF», também redireccionadas.</summary>
    public static bool GravaEmFicheiro(string? nomeWindows) => nomeWindows is not null
        && (nomeWindows.Contains("XPS Document Writer", StringComparison.OrdinalIgnoreCase) || nomeWindows.Contains("Microsoft Print to PDF", StringComparison.OrdinalIgnoreCase));
}
