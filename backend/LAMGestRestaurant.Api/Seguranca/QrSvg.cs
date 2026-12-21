using System.Text;

namespace LAMGestRestaurant.Api.Seguranca;

/// <summary>QR code em SVG, desenhado no servidor (sem serviços de fora).</summary>
public static class QrSvg
{
    public static string Desenhar(string texto)
    {
        var matriz = Infrastructure.Impressao.Qr.Matriz(texto);
        var lado = matriz.Count;
        var svg = new StringBuilder(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {lado} {lado}\" shape-rendering=\"crispEdges\"><rect width=\"{lado}\" height=\"{lado}\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
        for (var y = 0; y < lado; y++)
            for (var x = 0; x < lado; x++)
                if (matriz[y][x]) svg.Append($"M{x} {y}h1v1h-1z");
        return svg.Append("\"/></svg>").ToString();
    }
}
