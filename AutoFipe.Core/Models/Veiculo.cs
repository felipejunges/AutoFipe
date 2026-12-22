namespace AutoFipe.Core.Models;

public class Veiculo
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public TipoVeiculo Tipo { get; set; } = TipoVeiculo.Carro;
    public string Marca { get; set; } = "";
    public string Modelo { get; set; } = "";
    public string Placa { get; set; } = "";
    public int Ano { get; set; }
    public string Cor { get; set; } = "";
    public string? Renavam { get; set; }
    public string? CodigoFipe { get; set; }
    /// <summary>Versão escolhida na FIPE (ano-modelo + combustível), ex.: "2000-1". Vazio: escolhida pelo ano.</summary>
    public string? CodigoAnoFipe { get; set; }
    /// <summary>Nome da versão escolhida, para exibição, ex.: "2000 Gasolina".</summary>
    public string? VersaoFipe { get; set; }
    /// <summary>Se o Worker busca a cotação FIPE automaticamente todo mês (exige código FIPE).</summary>
    public bool BuscaAutomatica { get; set; } = true;
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

    public List<Cotacao> Cotacoes { get; set; } = [];
    public List<ConsultaLog> Consultas { get; set; } = [];

    public string Descricao => $"{Marca} {Modelo}".Trim();
}
