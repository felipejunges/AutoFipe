using System;
using System.Collections.Generic;
using AutoFipe.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutoFipe.App.ViewModels;

/// <summary>
/// Inclusão/edição de cotação. Dois tipos: <b>valor FIPE</b> de um mês (mês/ano + valor, entra na série
/// FIPE) ou <b>outro valor</b> (proposta, avaliação…, com data completa).
/// </summary>
public partial class CotacaoFormViewModel : DialogViewModel<Cotacao>
{
    private readonly Cotacao _cotacao;
    private readonly IReadOnlyDictionary<DateOnly, decimal> _mesesFipe;

    /// <param name="mesesFipe">Meses que já têm valor FIPE para o veículo (sem a própria cotação em edição).</param>
    public CotacaoFormViewModel(Guid veiculoId, IReadOnlyDictionary<DateOnly, decimal> mesesFipe, Cotacao? cotacao = null)
    {
        _mesesFipe = mesesFipe;
        _cotacao = cotacao ?? new Cotacao { VeiculoId = veiculoId, Origem = OrigemCotacao.FipeInformada };
        EhNova = cotacao is null;
        EhFipe = _cotacao.Origem.EhFipe();
        EhDaApi = _cotacao.Origem == OrigemCotacao.Fipe;

        var data = cotacao?.Data ?? DateOnly.FromDateTime(DateTime.Today);
        Mes = new DateOnly(data.Year, data.Month, 1);
        if (cotacao is null && mesesFipe.ContainsKey(Mes.Value)) Mes = null; // mês atual já tem valor: começa vazio
        Data = data.ToDateTime(TimeOnly.MinValue);
        if (cotacao is not null)
        {
            // O mês de uma cotação existente não muda: outro valor só pode trocar o dia, dentro do mês.
            DataMinima = new DateTime(data.Year, data.Month, 1);
            var fim = DataMinima.Value.AddMonths(1).AddDays(-1);
            DataMaxima = fim > DateTime.Today ? DateTime.Today : fim;
        }
        Valor = cotacao?.Valor;
        Observacao = _cotacao.Observacao;
    }

    public override string Titulo => EhNova
        ? "Nova cotação"
        : EhFipe ? "Editar valor FIPE" : "Editar cotação";

    public string Subtitulo => EhFipe
        ? "Valor da Tabela FIPE para o mês de referência."
        : "Outro valor de mercado: proposta, avaliação, anúncio…";

    /// <summary>Na inclusão o usuário escolhe o tipo; na edição o tipo é mantido.</summary>
    public bool EhNova { get; }
    public bool EhEdicao => !EhNova;

    /// <summary>Mês travado na edição, ex.: "novembro/2024".</summary>
    public string MesTexto => _cotacao.Data.ToString("MMMM/yyyy");

    /// <summary>Limites do calendário (outro valor): na edição, só os dias do mesmo mês.</summary>
    public DateTime? DataMinima { get; }
    public DateTime? DataMaxima { get; } = DateTime.Today;

    /// <summary>"Criada em 10/12/2026 14:03 · Valor modificado em 12/12/2026 09:30".</summary>
    public string? Historico => EhNova ? null
        : $"Criada em {_cotacao.CriadoEm.ToLocalTime():dd/MM/yyyy HH:mm}"
          + (_cotacao.ModificadoEm is { } m ? $" · Valor modificado em {m.ToLocalTime():dd/MM/yyyy HH:mm}" : " · Valor nunca modificado");
    public bool EhDaApi { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhOutroValor), nameof(Subtitulo), nameof(Titulo))]
    private bool _ehFipe;

    public bool EhOutroValor
    {
        get => !EhFipe;
        set => EhFipe = !value;
    }

    /// <summary>A Tabela FIPE começa em janeiro de 2001; o último mês possível é o atual.</summary>
    public DateOnly MesMinimo { get; } = new(2001, 1, 1);
    public DateOnly MesMaximo { get; } = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    /// <summary>Meses que já têm valor FIPE (marcados e desabilitados no seletor).</summary>
    public IReadOnlyDictionary<DateOnly, decimal> MesesFipe => _mesesFipe;

    /// <summary>Mês/ano de referência (valor FIPE).</summary>
    [ObservableProperty] private DateOnly? _mes;
    /// <summary>Data completa (outro valor).</summary>
    [ObservableProperty] private DateTime? _data;
    [ObservableProperty] private decimal? _valor;
    [ObservableProperty] private string? _observacao;
    [ObservableProperty] private string? _erro;

    [RelayCommand]
    private void Salvar()
    {
        DateOnly data;
        if (EhEdicao && EhFipe)
        {
            data = _cotacao.Data; // o mês de uma cotação existente nunca muda
        }
        else if (EhEdicao)
        {
            if (Data is null) { Erro = "Informe a data."; return; }
            data = DateOnly.FromDateTime(Data.Value);
            if (data.Year != _cotacao.Data.Year || data.Month != _cotacao.Data.Month)
            {
                Erro = $"O mês da cotação não pode ser alterado ({_cotacao.Data:MMMM/yyyy}). Escolha um dia desse mês.";
                return;
            }
            if (Data.Value.Date > DateTime.Today) { Erro = "A data não pode ser futura."; return; }
        }
        else if (EhFipe)
        {
            if (Mes is null) { Erro = "Informe o mês de referência (ex.: 11/2024)."; return; }
            data = new DateOnly(Mes.Value.Year, Mes.Value.Month, 1);
            if (data > MesMaximo) { Erro = "O mês de referência não pode ser futuro."; return; }
            if (data < MesMinimo) { Erro = "A Tabela FIPE começa em janeiro de 2001."; return; }
            if (_mesesFipe.TryGetValue(data, out var existente))
            {
                Erro = $"Já existe valor FIPE de {data:MMMM/yyyy} ({existente:C}). Edite o existente na tabela.";
                return;
            }
        }
        else
        {
            if (Data is null) { Erro = "Informe a data."; return; }
            if (Data.Value.Date > DateTime.Today) { Erro = "A data não pode ser futura."; return; }
            data = DateOnly.FromDateTime(Data.Value);
        }
        if (Valor is null or <= 0) { Erro = "Informe um valor maior que zero."; return; }

        _cotacao.Data = data;
        _cotacao.Valor = Math.Round(Valor.Value, 2);
        _cotacao.Observacao = string.IsNullOrWhiteSpace(Observacao) ? null : Observacao.Trim();
        if (EhNova) _cotacao.Origem = EhFipe ? OrigemCotacao.FipeInformada : OrigemCotacao.Manual;
        Fechar(_cotacao);
    }

    [RelayCommand] private void Cancelar() => Fechar(null);
}
