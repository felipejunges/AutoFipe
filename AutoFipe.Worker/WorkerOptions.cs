namespace AutoFipe.Worker;

public class WorkerOptions
{
    public const string Section = "Agendamento";

    /// <summary>De quanto em quanto tempo o Worker verifica se há veículos sem a cotação do mês.</summary>
    public double IntervaloVerificacaoHoras { get; set; } = 6;

    /// <summary>
    /// Tempo mínimo entre duas consultas do mesmo veículo enquanto a cotação do mês não aparece
    /// (a FIPE publica a tabela nos primeiros dias úteis do mês).
    /// </summary>
    public double IntervaloRetentativaHoras { get; set; } = 24;

    /// <summary>Pausa entre consultas consecutivas, para não estourar o limite da API.</summary>
    public double PausaEntreConsultasSegundos { get; set; } = 2;
}
