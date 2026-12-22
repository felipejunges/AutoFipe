using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AutoFipe.Core.Data;
using AutoFipe.Core.Models;

namespace AutoFipe.Core.Fipe;

public class FipeException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Cliente da API FIPE v2 (fipe.parallelum.com.br).</summary>
public class FipeClient
{
    private readonly HttpClient _http;

    public FipeClient(HttpClient http, FipeOptions options)
    {
        _http = http;
        _http.BaseAddress ??= new Uri(options.BaseUrl.EndsWith('/') ? options.BaseUrl : options.BaseUrl + "/");
        _http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("AutoFipe/1.0");
        var token = string.IsNullOrWhiteSpace(options.Token)
            ? Environment.GetEnvironmentVariable(FipeOptions.TokenEnvVar)
            : options.Token;
        if (!string.IsNullOrWhiteSpace(token))
            _http.DefaultRequestHeaders.TryAddWithoutValidation("X-Subscription-Token", token);
    }

    public static FipeClient CreateDefault(FipeOptions? options = null) =>
        new(new HttpClient(), options ?? new FipeOptions());

    /// <summary>Cliente que registra cada chamada no log da API (tabela ApiLogs).</summary>
    public static FipeClient CreateComLog(AutoFipeDbFactory db, string origem, FipeOptions? options = null) =>
        new(new HttpClient(new ApiLogHandler(db, origem) { InnerHandler = new HttpClientHandler() }),
            options ?? new FipeOptions());

    public Task<List<FipeAno>> GetAnosAsync(TipoVeiculo tipo, string codigoFipe, CancellationToken ct = default) =>
        GetAsync<List<FipeAno>>($"{tipo.ToApiSegment()}/{Uri.EscapeDataString(codigoFipe)}/years", ct);

    /// <summary>Dados de uma versão (ano-modelo + combustível): marca, modelo e preço atual.</summary>
    public Task<FipeInfo> GetInfoAsync(TipoVeiculo tipo, string codigoFipe, string codigoAno, CancellationToken ct = default) =>
        GetAsync<FipeInfo>($"{tipo.ToApiSegment()}/{Uri.EscapeDataString(codigoFipe.Trim())}/years/{Uri.EscapeDataString(codigoAno)}", ct);

    /// <summary>
    /// Consulta o preço do veículo e traz o histórico disponível (o mês mais recente é a cotação atual).
    /// Usa a versão <paramref name="codigoAno"/> (ex.: "2000-1") se informada; senão, a primeira versão
    /// do ano-modelo <paramref name="ano"/>.
    /// </summary>
    public async Task<FipeResultado> ConsultarAsync(TipoVeiculo tipo, string codigoFipe, int ano, string? codigoAno = null,
        CancellationToken ct = default)
    {
        codigoFipe = codigoFipe.Trim();
        var anos = await GetAnosAsync(tipo, codigoFipe, ct);
        if (anos.Count == 0)
            throw new FipeException($"Código FIPE {codigoFipe} não encontrado.");

        FipeAno anoFipe;
        if (!string.IsNullOrWhiteSpace(codigoAno))
        {
            anoFipe = anos.FirstOrDefault(a => a.Code == codigoAno)
                ?? throw new FipeException(
                    $"A versão escolhida ({codigoAno}) não existe mais para o código FIPE {codigoFipe}. " +
                    "Edite o veículo e escolha a versão novamente.");
        }
        else
        {
            anoFipe = anos.FirstOrDefault(a => a.Code.StartsWith($"{ano}-", StringComparison.Ordinal))
                ?? throw new FipeException(
                    $"Ano {ano} não disponível para o código FIPE {codigoFipe}. Disponíveis: " +
                    string.Join(", ", anos.Select(a => a.Name)));
        }

        var baseUrl = $"{tipo.ToApiSegment()}/{Uri.EscapeDataString(codigoFipe)}/years/{Uri.EscapeDataString(anoFipe.Code)}";

        FipeInfo info;
        List<FipePreco> precos;
        try
        {
            info = await GetAsync<FipeInfo>($"{baseUrl}/history", ct);
            precos = (info.PriceHistory ?? [])
                .Select(h => new FipePreco(FipeParser.ParseMes(h.Month), h.Month, FipeParser.ParsePreco(h.Price)))
                .ToList();
        }
        catch (FipeException)
        {
            // O endpoint de histórico pode não estar disponível no plano; usa só o preço atual.
            precos = [];
            info = null!;
        }

        if (precos.Count == 0)
        {
            info = await GetAsync<FipeInfo>(baseUrl, ct);
            if (info.Price is null || info.ReferenceMonth is null)
                throw new FipeException("Resposta da FIPE sem preço ou mês de referência.");
            precos.Add(new FipePreco(FipeParser.ParseMes(info.ReferenceMonth), info.ReferenceMonth, FipeParser.ParsePreco(info.Price)));
        }

        return new FipeResultado(info.Brand ?? "", info.Model ?? "", info.ModelYear, info.Fuel ?? "",
            precos.GroupBy(p => p.Mes).Select(g => g.First()).OrderBy(p => p.Mes).ToList());
    }

    private async Task<T> GetAsync<T>(string url, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await _http.GetAsync(url, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new FipeException($"Falha de comunicação com a API FIPE: {ex.Message}", ex);
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var corpo = await resp.Content.ReadAsStringAsync(ct);
                var msg = TryReadError(corpo) ?? corpo;
                throw resp.StatusCode switch
                {
                    HttpStatusCode.TooManyRequests => new FipeException("Limite de requisições da API FIPE atingido. Tente mais tarde."),
                    HttpStatusCode.NotFound => new FipeException(
                        "Não encontrado na FIPE. Confira o código FIPE e o tipo do veículo (carro, moto ou caminhão)."),
                    _ => new FipeException($"API FIPE retornou {(int)resp.StatusCode}: {msg}")
                };
            }

            try
            {
                return await resp.Content.ReadFromJsonAsync<T>(ct)
                       ?? throw new FipeException("Resposta vazia da API FIPE.");
            }
            catch (JsonException ex)
            {
                throw new FipeException("Resposta inválida da API FIPE.", ex);
            }
        }
    }

    private static string? TryReadError(string corpo)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            return doc.RootElement.TryGetProperty("error", out var e) ? e.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}
