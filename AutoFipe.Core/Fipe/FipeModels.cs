using System.Globalization;
using System.Text.Json.Serialization;

namespace AutoFipe.Core.Fipe;

public record FipeAno(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("name")] string Name);

public record FipeHistoricoItem(
    [property: JsonPropertyName("price")] string Price,
    [property: JsonPropertyName("month")] string Month,
    [property: JsonPropertyName("reference")] string? Reference);

public record FipeInfo(
    [property: JsonPropertyName("price")] string? Price,
    [property: JsonPropertyName("brand")] string? Brand,
    [property: JsonPropertyName("model")] string? Model,
    [property: JsonPropertyName("modelYear")] int ModelYear,
    [property: JsonPropertyName("fuel")] string? Fuel,
    [property: JsonPropertyName("codeFipe")] string? CodeFipe,
    [property: JsonPropertyName("referenceMonth")] string? ReferenceMonth,
    [property: JsonPropertyName("priceHistory")] List<FipeHistoricoItem>? PriceHistory);

/// <summary>Um preço já convertido: mês de referência + valor.</summary>
public record FipePreco(DateOnly Mes, string MesTexto, decimal Valor);

public record FipeResultado(string Marca, string Modelo, int AnoModelo, string Combustivel, IReadOnlyList<FipePreco> Precos)
{
    public FipePreco Atual => Precos.MaxBy(p => p.Mes)!;
}

public static class FipeParser
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] Meses =
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho",
         "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    /// <summary>"R$ 9.486,00" → 9486.00</summary>
    public static decimal ParsePreco(string texto)
    {
        var limpo = texto.Replace("R$", "", StringComparison.OrdinalIgnoreCase).Replace("\u00a0", " ").Trim();
        return decimal.Parse(limpo, NumberStyles.Number, PtBr);
    }

    /// <summary>"dezembro de 2026" ou "dezembro/2026" → 2026-12-01</summary>
    public static DateOnly ParseMes(string texto)
    {
        var partes = texto.Trim().ToLowerInvariant()
            .Replace("/", " ").Replace(" de ", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length >= 2)
        {
            var mes = Array.FindIndex(Meses, m => m == partes[0].Replace("marco", "março")) + 1;
            if (mes > 0 && int.TryParse(partes[^1], out var ano))
                return new DateOnly(ano, mes, 1);
        }
        throw new FormatException($"Mês de referência inválido: '{texto}'.");
    }
}
