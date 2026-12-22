using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using AutoFipe.Core.Data;
using AutoFipe.Core.Models;

namespace AutoFipe.Core.Fipe;

/// <summary>
/// Handler HTTP que grava cada chamada (requisição, resposta, duração, erro) na tabela ApiLogs.
/// Falhas ao gravar o log nunca afetam a chamada. Headers com segredos são mascarados.
/// </summary>
public class ApiLogHandler(AutoFipeDbFactory db, string origem) : DelegatingHandler
{
    /// <summary>Corpos maiores que isso são truncados no log.</summary>
    public const int TamanhoMaximoCorpo = 256 * 1024;

    private static readonly HashSet<string> HeadersSecretos = new(StringComparer.OrdinalIgnoreCase)
    {
        "X-Subscription-Token", "Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie"
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var log = new ApiLog
        {
            Origem = origem,
            Metodo = request.Method.Method,
            Url = request.RequestUri?.ToString() ?? "",
            RequestHeaders = FormatarHeaders(request.Headers, request.Content?.Headers),
        };
        if (request.Content is not null)
            log.RequestBody = Truncar(await request.Content.ReadAsStringAsync(ct));

        var sw = Stopwatch.StartNew();
        try
        {
            var resp = await base.SendAsync(request, ct);
            log.StatusCode = (int)resp.StatusCode;
            log.ResponseHeaders = FormatarHeaders(resp.Headers, resp.Content.Headers);
            try
            {
                // Bufferiza para o chamador ainda conseguir ler o conteúdo.
                await resp.Content.LoadIntoBufferAsync();
                log.ResponseBody = Truncar(await resp.Content.ReadAsStringAsync(ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.Erro = $"Falha ao ler a resposta: {ex.Message}";
            }
            return resp;
        }
        catch (OperationCanceledException ex)
        {
            log.Erro = ct.IsCancellationRequested ? "Requisição cancelada." : $"Tempo esgotado: {ex.Message}";
            throw;
        }
        catch (Exception ex)
        {
            log.Erro = $"{ex.GetType().Name}: {ex.Message}" + (ex.InnerException is { } inner ? $" ({inner.Message})" : "");
            throw;
        }
        finally
        {
            log.DuracaoMs = sw.ElapsedMilliseconds;
            await GravarAsync(log);
        }
    }

    private async Task GravarAsync(ApiLog log)
    {
        try
        {
            await using var ctx = db.CreateDbContext();
            ctx.ApiLogs.Add(log);
            await ctx.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ApiLogHandler] falha ao gravar log: {ex.Message}");
        }
    }

    public static string FormatarHeaders(HttpHeaders headers, HttpHeaders? conteudo)
    {
        var sb = new StringBuilder();
        foreach (var h in conteudo is null ? headers : headers.Concat(conteudo))
            sb.Append(h.Key).Append(": ")
              .Append(HeadersSecretos.Contains(h.Key) ? "*** (oculto)" : string.Join(", ", h.Value))
              .Append('\n');
        return sb.ToString().TrimEnd('\n');
    }

    private static string Truncar(string s) =>
        s.Length <= TamanhoMaximoCorpo ? s : s[..TamanhoMaximoCorpo] + $"\n… [truncado: {s.Length:N0} caracteres no total]";
}
