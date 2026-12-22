using AutoFipe.Core.Data;
using AutoFipe.Core.Services;
using Microsoft.Extensions.Options;

namespace AutoFipe.Worker;

/// <summary>
/// Mantém as cotações FIPE em dia: periodicamente procura veículos com código FIPE que ainda não têm a
/// cotação do mês corrente e consulta a API. Na prática, cada veículo recebe uma cotação por mês, assim
/// que a FIPE publica a nova tabela — mesmo que a máquina tenha ficado desligada no início do mês.
/// </summary>
public class Worker(
    ILogger<Worker> logger,
    IServiceScopeFactory scopeFactory,
    AutoFipeDbFactory dbFactory,
    IOptions<WorkerOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opt = options.Value;
        logger.LogInformation("AutoFipe Worker iniciado. Banco: {Db}", dbFactory.DatabasePath);
        await dbFactory.InitializeAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(opt.IntervaloVerificacaoHoras));
        do
        {
            try
            {
                await VerificarAsync(opt, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Erro ao verificar cotações.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task VerificarAsync(WorkerOptions opt, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ConsultaFipeService>();

        // Recicla o log da API conforme a retenção configurada no App.
        try
        {
            var removidos = await scope.ServiceProvider.GetRequiredService<ApiLogService>().ReciclarSeAutomaticoAsync(ct);
            if (removidos > 0) logger.LogInformation("Log da API: {Qtd} registro(s) antigo(s) removido(s).", removidos);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha ao reciclar o log da API.");
        }

        var pendentes = await service.VeiculosPendentesAsync(DateTime.Now,
            TimeSpan.FromHours(opt.IntervaloRetentativaHoras), ct);
        logger.LogInformation("{Qtd} veículo(s) pendente(s) de cotação neste mês.", pendentes.Count);

        foreach (var id in pendentes)
        {
            var log = await service.ConsultarAsync(id, "Worker", ct);
            if (log.Sucesso)
                logger.LogInformation("Veículo {Id} ({Fipe}): {Msg}", id, log.CodigoFipe, log.Mensagem);
            else
                logger.LogWarning("Veículo {Id} ({Fipe}): {Msg}", id, log.CodigoFipe, log.Mensagem);

            await Task.Delay(TimeSpan.FromSeconds(opt.PausaEntreConsultasSegundos), ct);
        }
    }
}
