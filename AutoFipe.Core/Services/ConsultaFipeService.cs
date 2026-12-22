using System.Globalization;
using AutoFipe.Core.Data;
using AutoFipe.Core.Fipe;
using AutoFipe.Core.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.Core.Services;

/// <summary>Consulta a FIPE para um veículo, grava as cotações e registra o log da consulta.</summary>
public class ConsultaFipeService(AutoFipeDbFactory dbFactory, FipeClient fipe)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static DateOnly MesAtual(DateTime agora) => new(agora.Year, agora.Month, 1);

    /// <summary>
    /// Veículos com código FIPE que ainda não têm a cotação FIPE do mês corrente e que não foram
    /// consultados nas últimas <paramref name="intervaloRetentativa"/> (a FIPE publica a tabela do mês
    /// nos primeiros dias úteis; até lá a API devolve o mês anterior).
    /// </summary>
    public async Task<List<Guid>> VeiculosPendentesAsync(DateTime agoraLocal, TimeSpan intervaloRetentativa, CancellationToken ct = default)
    {
        var mes = MesAtual(agoraLocal);
        var limite = DateTime.UtcNow - intervaloRetentativa;
        await using var db = dbFactory.CreateDbContext();
        return await db.Veiculos
            .Where(v => v.CodigoFipe != null && v.CodigoFipe != "")
            .Where(v => v.BuscaAutomatica)
            .Where(v => !v.Cotacoes.Any(c => c.Origem == OrigemCotacao.Fipe && c.Data >= mes))
            .Where(v => !v.Consultas.Any(l => l.DataHora > limite))
            .Select(v => v.Id)
            .ToListAsync(ct);
    }

    public async Task<ConsultaLog> ConsultarAsync(Guid veiculoId, string origem, CancellationToken ct = default)
    {
        await using var db = dbFactory.CreateDbContext();
        var veiculo = await db.Veiculos.FirstOrDefaultAsync(v => v.Id == veiculoId, ct)
                      ?? throw new InvalidOperationException("Veículo não encontrado.");

        var log = new ConsultaLog
        {
            VeiculoId = veiculo.Id,
            CodigoFipe = veiculo.CodigoFipe,
            Origem = origem
        };

        if (string.IsNullOrWhiteSpace(veiculo.CodigoFipe))
        {
            log.Mensagem = "Veículo sem código FIPE.";
        }
        else
        {
            try
            {
                var resultado = await fipe.ConsultarAsync(veiculo.Tipo, veiculo.CodigoFipe, veiculo.Ano, veiculo.CodigoAnoFipe, ct);
                var atual = resultado.Atual;

                // Valores FIPE do veículo: os da API e os informados pelo usuário (um por mês).
                var existentes = await db.Cotacoes
                    .Where(c => c.VeiculoId == veiculo.Id
                                && (c.Origem == OrigemCotacao.Fipe || c.Origem == OrigemCotacao.FipeInformada))
                    .ToListAsync(ct);

                // Na primeira consulta à API grava todo o histórico devolvido; depois, só o mês atual
                // (assim uma cotação FIPE antiga excluída pelo usuário não volta).
                var jaConsultou = existentes.Any(c => c.Origem == OrigemCotacao.Fipe);
                var aGravar = jaConsultou ? [atual] : resultado.Precos;
                int novas = 0, atualizadas = 0;
                foreach (var preco in aGravar)
                {
                    var cot = existentes.FirstOrDefault(c => c.Data == preco.Mes);
                    if (cot is null)
                    {
                        db.Cotacoes.Add(new Cotacao
                        {
                            VeiculoId = veiculo.Id,
                            Data = preco.Mes,
                            Valor = preco.Valor,
                            Origem = OrigemCotacao.Fipe,
                            Observacao = $"FIPE {preco.MesTexto} - {resultado.Modelo} {resultado.AnoModelo} {resultado.Combustivel}".Trim()
                        });
                        novas++;
                    }
                    else if (cot.Origem == OrigemCotacao.FipeInformada)
                    {
                        // Valor informado pelo usuário para o mês: a API confirma (ou corrige) e ele passa a ser da API.
                        if (cot.Valor != preco.Valor) atualizadas++;
                        cot.Valor = preco.Valor;
                        cot.Origem = OrigemCotacao.Fipe;
                        cot.Observacao ??= $"FIPE {preco.MesTexto} - {resultado.Modelo} {resultado.AnoModelo} {resultado.Combustivel}".Trim();
                    }
                    else if (cot.Valor != preco.Valor)
                    {
                        cot.Valor = preco.Valor;
                        atualizadas++;
                    }
                }

                log.Sucesso = true;
                log.MesReferencia = atual.MesTexto;
                log.Valor = atual.Valor;
                var detalhe = (novas, atualizadas) switch
                {
                    (0, 0) => "cotação já registrada",
                    (1, 0) => "1 cotação nova",
                    (_, 0) => $"{novas} cotações novas",
                    _ => $"{novas} nova(s), {atualizadas} atualizada(s)"
                };
                if (atual.Mes < MesAtual(DateTime.Now))
                    detalhe += "; tabela do mês corrente ainda não publicada";
                log.Mensagem = $"{atual.MesTexto}: {atual.Valor.ToString("C", PtBr)} ({detalhe}).";
            }
            catch (FipeException ex)
            {
                log.Mensagem = ex.Message;
            }
            catch (FormatException ex)
            {
                log.Mensagem = $"Resposta da FIPE em formato inesperado: {ex.Message}";
            }
        }

        db.Consultas.Add(log);
        await db.SaveChangesAsync(ct);
        return log;
    }
}
