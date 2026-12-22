namespace AutoFipe.Core.Models;

/// <summary>Tipo de veículo, conforme a API da FIPE (cars / motorcycles / trucks).</summary>
public enum TipoVeiculo
{
    Carro = 1,
    Moto = 2,
    Caminhao = 3
}

public static class TipoVeiculoExtensions
{
    public static string ToApiSegment(this TipoVeiculo tipo) => tipo switch
    {
        TipoVeiculo.Moto => "motorcycles",
        TipoVeiculo.Caminhao => "trucks",
        _ => "cars"
    };

    public static string ToDisplay(this TipoVeiculo tipo) => tipo switch
    {
        TipoVeiculo.Moto => "Moto",
        TipoVeiculo.Caminhao => "Caminhão",
        _ => "Carro"
    };
}
