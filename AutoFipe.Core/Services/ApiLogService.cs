using AutoFipe.Core.Data;
using AutoFipe.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.Core.Services;

public record FiltroApiLog(bool SomenteErros = false, string? Texto = null, string? Origem = null, int Limite = 500);

/// <summary>Consulta, retenção e limpeza do log de chamadas à API.</summary>
public class ApiLogService(AutoFipeDbFactory db)
{
    public const string ChaveDiasRetencao = "ApiLog.DiasRetencao";
    public const int DiasRetencaoPadrao = 30;
    public const int DiasRetencaoMaximo = 3650;
    public const string ChaveLimpezaAutomatica = "ApiLog.LimpezaAutomatica";

    public async Task<int> ObterDiasRetencaoAsync(CancellationToken ct = default)
    {
        var valor = await LerConfiguracaoAsync(ChaveDiasRetencao, ct);
        return int.TryParse(valor, out var dias) && dias is >= 1 and <= DiasRetencaoMaximo ? dias : DiasRetencaoPadrao;
    }

    /// <summary>Se os registros antigos são removidos automaticamente (App e Worker). Padrão: ligado.</summary>
    public async Task<bool> ObterLimpezaAutomaticaAsync(CancellationToken ct = default)
    {
        var valor = await LerConfiguracaoAsync(ChaveLimpezaAutomatica, ct);
        return !bool.TryParse(valor, out var ligada) || ligada;
    }

    public Task DefinirLimpezaAutomaticaAsync(bool ligada, CancellationToken ct = default) =>
        GravarConfiguracaoAsync(ChaveLimpezaAutomatica, ligada.ToString(), ct);

    /// <summary>Grava a retenção e, se a limpeza automática estiver ligada, já remove o que passou do novo prazo.</summary>
    public async Task<int> DefinirDiasRetencaoAsync(int dias, CancellationToken ct = default)
    {
        dias = Math.Clamp(dias, 1, DiasRetencaoMaximo);
        await GravarConfiguracaoAsync(ChaveDiasRetencao, dias.ToString(), ct);
        return await ReciclarSeAutomaticoAsync(ct);
    }

    /// <summary>
    /// Limpeza automática (ao abrir o App, a cada ciclo do Worker etc.): remove os registros mais antigos
    /// que a retenção configurada, só se a limpeza automática estiver ligada. Retorna quantos foram removidos.
    /// </summary>
    public async Task<int> ReciclarSeAutomaticoAsync(CancellationToken ct = default)
    {
        if (!await ObterLimpezaAutomaticaAsync(ct)) return 0;
        return await ReciclarAsync(await ObterDiasRetencaoAsync(ct), ct);
    }

    /// <summary>Remove os registros com mais de <paramref name="dias"/> dias, independente da limpeza automática.</summary>
    public async Task<int> ReciclarAsync(int dias, CancellationToken ct = default)
    {
        var limite = LimiteRetencao(dias);
        await using var ctx = db.CreateDbContext();
        return await ctx.ApiLogs.Where(l => l.DataHora < limite).ExecuteDeleteAsync(ct);
    }

    /// <summary>Quantos registros têm mais de <paramref name="dias"/> dias.</summary>
    public async Task<int> ContarAntigosAsync(int dias, CancellationToken ct = default)
    {
        var limite = LimiteRetencao(dias);
        await using var ctx = db.CreateDbContext();
        return await ctx.ApiLogs.CountAsync(l => l.DataHora < limite, ct);
    }

    private static DateTime LimiteRetencao(int dias) =>
        DateTime.UtcNow.AddDays(-Math.Clamp(dias, 1, DiasRetencaoMaximo));

    private async Task<string?> LerConfiguracaoAsync(string chave, CancellationToken ct)
    {
        await using var ctx = db.CreateDbContext();
        return await ctx.Configuracoes.AsNoTracking()
            .Where(c => c.Chave == chave).Select(c => c.Valor).FirstOrDefaultAsync(ct);
    }

    private async Task GravarConfiguracaoAsync(string chave, string valor, CancellationToken ct)
    {
        await using var ctx = db.CreateDbContext();
        var cfg = await ctx.Configuracoes.FirstOrDefaultAsync(c => c.Chave == chave, ct);
        if (cfg is null) ctx.Configuracoes.Add(new Configuracao { Chave = chave, Valor = valor });
        else cfg.Valor = valor;
        await ctx.SaveChangesAsync(ct);
    }

    public async Task<int> LimparTudoAsync(CancellationToken ct = default)
    {
        await using var ctx = db.CreateDbContext();
        return await ctx.ApiLogs.ExecuteDeleteAsync(ct);
    }

    public async Task<int> ContarAsync(CancellationToken ct = default)
    {
        await using var ctx = db.CreateDbContext();
        return await ctx.ApiLogs.CountAsync(ct);
    }

    /// <summary>Registros mais recentes primeiro, sem os corpos (carregados sob demanda em <see cref="ObterAsync"/>).</summary>
    public async Task<List<ApiLog>> ListarAsync(FiltroApiLog filtro, CancellationToken ct = default)
    {
        await using var ctx = db.CreateDbContext();
        var q = ctx.ApiLogs.AsNoTracking();
        if (filtro.SomenteErros) q = q.Where(l => l.StatusCode == null || l.StatusCode < 200 || l.StatusCode >= 300);
        if (!string.IsNullOrWhiteSpace(filtro.Origem)) q = q.Where(l => l.Origem == filtro.Origem);
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var t = filtro.Texto.Trim();
            q = q.Where(l => EF.Functions.Like(l.Url, $"%{t}%")
                             || (l.ResponseBody != null && EF.Functions.Like(l.ResponseBody, $"%{t}%"))
                             || (l.Erro != null && EF.Functions.Like(l.Erro, $"%{t}%")));
        }
        return await q.OrderByDescending(l => l.DataHora)
            .Take(filtro.Limite)
            .Select(l => new ApiLog
            {
                Id = l.Id, DataHora = l.DataHora, Origem = l.Origem, Metodo = l.Metodo, Url = l.Url,
                StatusCode = l.StatusCode, DuracaoMs = l.DuracaoMs, Erro = l.Erro, RequestHeaders = ""
            })
            .ToListAsync(ct);
    }

    public async Task<ApiLog?> ObterAsync(Guid id, CancellationToken ct = default)
    {
        await using var ctx = db.CreateDbContext();
        return await ctx.ApiLogs.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
    }
}
