using System;
using AutoFipe.App.Visual;
using AutoFipe.Core.Models;
using Avalonia.Media;

namespace AutoFipe.App.ViewModels;

public record VeiculoItem(Veiculo Veiculo, decimal? UltimoValor, DateOnly? UltimaData)
{
    public Guid Id => Veiculo.Id;
    public string Descricao => Veiculo.Descricao;
    public string Detalhe => $"{CoresVeiculo.FormatarPlaca(Veiculo.Placa)} · {Veiculo.Ano}";
    public string ValorTexto => UltimoValor is { } v ? v.ToString("C0") : "—";
    public bool TemFipe => !string.IsNullOrWhiteSpace(Veiculo.CodigoFipe);
    public IBrush CorFundo => CoresVeiculo.Fundo(Veiculo.Cor);
    public IBrush CorFrente => CoresVeiculo.Frente(Veiculo.Cor);
}

/// <param name="VariacaoSobreFipe">Para outros valores: a variação é em relação à FIPE vigente na data.</param>
public record CotacaoItem(Cotacao Cotacao, decimal? Variacao, bool VariacaoSobreFipe = false)
{
    public bool EhFipe => Cotacao.Origem.EhFipe();
    public bool EhFipeInformada => Cotacao.Origem == OrigemCotacao.FipeInformada;
    public bool EhOutro => !EhFipe;
    public string DataTexto => EhFipe ? Cotacao.Data.ToString("MMM/yyyy") : Cotacao.Data.ToString("dd/MM/yyyy");
    public string ValorTexto => Cotacao.Valor.ToString("C");
    public bool FoiModificado => Cotacao.ModificadoEm is not null;
    public string ValorDica => Cotacao.ModificadoEm is { } m
        ? $"Valor modificado em {m.ToLocalTime():dd/MM/yyyy HH:mm}"
        : $"Incluído em {Cotacao.CriadoEm.ToLocalTime():dd/MM/yyyy HH:mm}; valor nunca modificado";
    public string OrigemTexto => EhFipe ? "FIPE" : "Outro";
    public string OrigemDica => Cotacao.Origem switch
    {
        OrigemCotacao.Fipe => "Valor FIPE obtido pela consulta à API",
        OrigemCotacao.FipeInformada => "Valor FIPE informado manualmente",
        _ => "Outro valor (proposta, avaliação…)"
    };
    public string Observacao => Cotacao.Observacao ?? "";
    public string VariacaoTexto => Variacao is { } v ? v.ToString("+0.0%;-0.0%;0.0%") : "";
    public string VariacaoDica => VariacaoSobreFipe ? "Em relação ao valor FIPE vigente na data" : "Em relação ao mês FIPE anterior";
    public bool VariacaoPositiva => Variacao > 0;
    public bool VariacaoNegativa => Variacao < 0;
}

public record LogItem(ConsultaLog Log, string Veiculo, bool MostrarVeiculo = true)
{
    public string DataHoraTexto => Log.DataHora.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public bool Sucesso => Log.Sucesso;
    public bool Falha => !Log.Sucesso;
    public string Mensagem => Log.Mensagem;
    public string Origem => Log.Origem;
    public string Meta => string.IsNullOrEmpty(Log.CodigoFipe)
        ? $"{DataHoraTexto} · {Log.Origem}"
        : $"{DataHoraTexto} · {Log.Origem} · FIPE {Log.CodigoFipe}";
    public Geometry Icone => Log.Sucesso ? Icones.Ok : Icones.Erro;
}

public record Indicador(string Titulo, string Valor, Geometry Icone, string? Detalhe = null, bool? Positivo = null,
    bool Destaque = false)
{
    public bool EhPositivo => Positivo == true;
    public bool EhNegativo => Positivo == false;
}

public enum ModoPeriodo { Ultimos, Ano, Tudo }

/// <summary>Botão de modo do seletor de período (Últimos, Ano, Tudo).</summary>
public class ModoPeriodoOpcao(ModoPeriodo modo, string rotulo, Action<ModoPeriodoOpcao> aoEscolher)
    : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public ModoPeriodo Modo { get; } = modo;
    public string Rotulo { get; } = rotulo;
    public string Dica => Modo switch
    {
        ModoPeriodo.Ultimos => "Últimos meses até a cotação mais recente (escolha quantos ao lado)",
        ModoPeriodo.Ano => "Janeiro a dezembro de um ano (escolha o ano ao lado)",
        _ => "Todo o histórico do veículo"
    };

    private bool _selecionado;
    /// <summary>Ligado ao botão; marcar escolhe o modo.</summary>
    public bool Selecionado
    {
        get => _selecionado;
        set
        {
            if (!SetProperty(ref _selecionado, value)) return;
            if (value) aoEscolher(this);
        }
    }
}

/// <summary>Opção do dropdown: quantidade de meses ou ano.</summary>
public record SubPeriodoOpcao(int Valor, string Rotulo)
{
    public override string ToString() => Rotulo;
}
