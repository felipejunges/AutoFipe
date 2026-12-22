using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AutoFipe.Core.Fipe;
using AutoFipe.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutoFipe.App.ViewModels;

public record TipoOpcao(TipoVeiculo Tipo, string Nome)
{
    public override string ToString() => Nome;
}

/// <summary>Versão da FIPE (ano-modelo + combustível) dentro de um código, ex.: "2000-1" / "2000 Gasolina".</summary>
public record VersaoFipeOpcao(string Codigo, string Nome)
{
    public bool ZeroKm => Codigo.StartsWith("32000-", StringComparison.Ordinal);

    /// <summary>"2000 Gasolina" → "2000 · Gasolina"; "32000 Flex" → "Zero km · Flex".</summary>
    public string Exibicao
    {
        get
        {
            var partes = Nome.Split(' ', 2);
            var combustivel = partes.Length > 1 ? partes[1] : "";
            return ZeroKm ? $"Zero km · {combustivel}" : $"{partes[0]} · {combustivel}";
        }
    }

    public override string ToString() => Exibicao;
}

public partial class VeiculoFormViewModel : DialogViewModel<Veiculo>
{
    private readonly Veiculo _veiculo;
    private readonly FipeClient? _fipe;
    private readonly bool _inicializado;

    /// <summary>Versões do código FIPE carregadas da API (todas os anos), e para qual código/tipo.</summary>
    private List<VersaoFipeOpcao> _versoesDoCodigo = [];
    private string? _codigoCarregado;
    private TipoVeiculo _tipoCarregado;

    public VeiculoFormViewModel(FipeClient? fipe, Veiculo? veiculo = null)
    {
        _fipe = fipe;
        _veiculo = veiculo ?? new Veiculo { Ano = DateTime.Today.Year };
        Titulo = veiculo is null ? "Novo veículo" : "Editar veículo";
        TipoSelecionado = Tipos.First(t => t.Tipo == _veiculo.Tipo);
        Marca = _veiculo.Marca;
        Modelo = _veiculo.Modelo;
        Placa = _veiculo.Placa;
        Ano = _veiculo.Ano;
        Cor = _veiculo.Cor;
        Renavam = _veiculo.Renavam;
        CodigoFipe = _veiculo.CodigoFipe;
        BuscaAutomatica = _veiculo.BuscaAutomatica;
        _inicializado = true;

        // Na edição, carrega as versões do código para mostrar/alterar a escolhida (sem mexer nos nomes).
        if (_fipe is not null && FipeRegex().IsMatch(_veiculo.CodigoFipe ?? ""))
            _ = BuscarAsync(preencherNomes: false);
    }

    public override string Titulo { get; }

    public IReadOnlyList<TipoOpcao> Tipos { get; } =
        Enum.GetValues<TipoVeiculo>().Select(t => new TipoOpcao(t, t.ToDisplay())).ToList();

    [ObservableProperty] private TipoOpcao _tipoSelecionado;
    [ObservableProperty] private string _marca = "";
    [ObservableProperty] private string _modelo = "";
    [ObservableProperty] private string _placa = "";
    [ObservableProperty] private decimal? _ano;
    [ObservableProperty] private string _cor = "";
    [ObservableProperty] private string? _renavam;
    [ObservableProperty] private string? _codigoFipe;
    [ObservableProperty] private string? _erro;

    /// <summary>Busca mensal automática pelo Worker (só faz sentido com código FIPE).</summary>
    [ObservableProperty] private bool _buscaAutomatica = true;

    public bool TemCodigoFipe => !string.IsNullOrWhiteSpace(CodigoFipe);

    // ---- FIPE -------------------------------------------------------------------------------

    /// <summary>Versões disponíveis para o ano informado (mais as de zero km).</summary>
    public ObservableCollection<VersaoFipeOpcao> Versoes { get; } = [];

    [ObservableProperty] private VersaoFipeOpcao? _versaoSelecionada;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BuscarFipeCommand))]
    private bool _buscandoFipe;

    [ObservableProperty] private string? _mensagemFipe;
    [ObservableProperty] private bool _mensagemFipeErro;

    public bool VersoesCarregadas => _codigoCarregado is not null;
    public bool MostrarVersoes => Versoes.Count > 0;
    public bool PodeBuscarFipe => _fipe is not null && !BuscandoFipe;

    partial void OnCodigoFipeChanged(string? value)
    {
        OnPropertyChanged(nameof(TemCodigoFipe));
        if (_inicializado && NormalizarFipe(value) != _codigoCarregado) LimparVersoes();
    }

    partial void OnTipoSelecionadoChanged(TipoOpcao value)
    {
        if (_inicializado && VersoesCarregadas && value.Tipo != _tipoCarregado) LimparVersoes();
    }

    partial void OnAnoChanged(decimal? value)
    {
        if (_inicializado && VersoesCarregadas) AtualizarVersoes();
    }

    private void LimparVersoes()
    {
        _versoesDoCodigo = [];
        _codigoCarregado = null;
        Versoes.Clear();
        VersaoSelecionada = null;
        MensagemFipe = null;
        OnPropertyChanged(nameof(MostrarVersoes));
        OnPropertyChanged(nameof(VersoesCarregadas));
    }

    /// <summary>Filtra as versões do código para o ano informado e mantém a escolha, se ainda válida.</summary>
    private void AtualizarVersoes()
    {
        var anterior = VersaoSelecionada?.Codigo ?? _veiculo.CodigoAnoFipe;
        var ano = Ano is { } a ? (int)a : (int?)null;

        Versoes.Clear();
        foreach (var v in _versoesDoCodigo.Where(v => v.ZeroKm || (ano is not null && v.Codigo.StartsWith($"{ano}-", StringComparison.Ordinal))))
            Versoes.Add(v);

        VersaoSelecionada = Versoes.FirstOrDefault(v => v.Codigo == anterior)
                            ?? (Versoes.Count(v => !v.ZeroKm) == 1 ? Versoes.First(v => !v.ZeroKm) : null);

        if (!Versoes.Any(v => !v.ZeroKm))
        {
            var anos = _versoesDoCodigo.Where(v => !v.ZeroKm)
                .Select(v => int.Parse(v.Codigo.Split('-')[0])).Distinct().Order().ToList();
            MensagemFipe = anos.Count == 0
                ? "Este código só tem versões zero km."
                : $"O ano {ano} não existe para este código. Anos disponíveis: {ResumirAnos(anos)}.";
            MensagemFipeErro = true;
        }
        else if (MensagemFipeErro)
        {
            MensagemFipe = null;
            MensagemFipeErro = false;
        }
        OnPropertyChanged(nameof(MostrarVersoes));
    }

    /// <summary>[1998, 1999, 2000, 2003] → "1998–2000, 2003".</summary>
    private static string ResumirAnos(List<int> anos)
    {
        var faixas = new List<string>();
        for (var i = 0; i < anos.Count;)
        {
            var j = i;
            while (j + 1 < anos.Count && anos[j + 1] == anos[j] + 1) j++;
            faixas.Add(i == j ? anos[i].ToString() : $"{anos[i]}–{anos[j]}");
            i = j + 1;
        }
        return string.Join(", ", faixas);
    }

    [RelayCommand(CanExecute = nameof(PodeBuscarFipe))]
    private Task BuscarFipe() => BuscarAsync(preencherNomes: true);

    /// <summary>
    /// Carrega as versões do código FIPE e, se <paramref name="preencherNomes"/>, preenche marca e modelo
    /// com os nomes oficiais da FIPE.
    /// </summary>
    private async Task BuscarAsync(bool preencherNomes)
    {
        if (_fipe is null) return;
        var codigo = NormalizarFipe(CodigoFipe);
        if (codigo is null || !FipeRegex().IsMatch(codigo))
        {
            MensagemFipe = "Informe um código FIPE válido (ex.: 001004-9).";
            MensagemFipeErro = true;
            return;
        }

        var tipo = TipoSelecionado.Tipo;
        BuscandoFipe = true;
        MensagemFipe = "Consultando a FIPE…";
        MensagemFipeErro = false;
        try
        {
            var anos = await _fipe.GetAnosAsync(tipo, codigo);
            if (anos.Count == 0) throw new FipeException("Código FIPE não encontrado.");

            _codigoCarregado = codigo;
            _tipoCarregado = tipo;
            _versoesDoCodigo = anos.Select(a => new VersaoFipeOpcao(a.Code, a.Name)).ToList();
            if (CodigoFipe != codigo) CodigoFipe = codigo; // normalizado (ex.: 0010049 → 001004-9)
            MensagemFipe = null;
            OnPropertyChanged(nameof(VersoesCarregadas));
            AtualizarVersoes();

            if (preencherNomes)
            {
                // Marca e modelo vêm de uma versão do código (a escolhida, ou qualquer uma).
                var alvo = VersaoSelecionada ?? Versoes.FirstOrDefault() ?? _versoesDoCodigo[0];
                var info = await _fipe.GetInfoAsync(tipo, codigo, alvo.Codigo);
                if (!string.IsNullOrWhiteSpace(info.Brand)) Marca = info.Brand;
                if (!string.IsNullOrWhiteSpace(info.Model)) Modelo = info.Model;
                if (!MensagemFipeErro)
                {
                    MensagemFipe = $"Encontrado: {info.Brand} {info.Model}." +
                                   (VersaoSelecionada is not null && info.Price is not null
                                       ? $" Valor FIPE ({info.ReferenceMonth}): {info.Price}."
                                       : "");
                }
            }
        }
        catch (FipeException ex)
        {
            MensagemFipe = ex.Message;
            MensagemFipeErro = true;
        }
        finally
        {
            BuscandoFipe = false;
            OnPropertyChanged(nameof(PodeBuscarFipe));
        }
    }

    private static string? NormalizarFipe(string? valor)
    {
        var fipe = string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        if (fipe is { Length: 7 } && fipe.All(char.IsDigit)) fipe = fipe[..6] + "-" + fipe[6];
        return fipe;
    }

    // ---- Salvar -----------------------------------------------------------------------------

    public int AnoMaximo => DateTime.Today.Year + 1;

    [GeneratedRegex(@"^[A-Z]{3}[0-9][A-Z0-9][0-9]{2}$")]
    private static partial Regex PlacaRegex();

    [GeneratedRegex(@"^\d{6}-\d$")]
    private static partial Regex FipeRegex();

    [RelayCommand]
    private void Salvar()
    {
        var placa = (Placa ?? "").Trim().ToUpperInvariant().Replace("-", "").Replace(" ", "");
        var renavam = string.IsNullOrWhiteSpace(Renavam) ? null : Renavam.Trim();
        var fipe = NormalizarFipe(CodigoFipe);

        var erros = new List<string>();
        if (string.IsNullOrWhiteSpace(Marca)) erros.Add("Informe a marca.");
        if (string.IsNullOrWhiteSpace(Modelo)) erros.Add("Informe o modelo.");
        if (!PlacaRegex().IsMatch(placa)) erros.Add("Placa inválida (ex.: ABC1234 ou ABC1D23).");
        if (Ano is null || Ano < 1900 || Ano > AnoMaximo) erros.Add($"Ano deve estar entre 1900 e {AnoMaximo}.");
        if (string.IsNullOrWhiteSpace(Cor)) erros.Add("Informe a cor.");
        if (renavam is not null && (!renavam.All(char.IsDigit) || renavam.Length is < 9 or > 11))
            erros.Add("RENAVAM deve ter de 9 a 11 dígitos.");
        if (fipe is not null && !FipeRegex().IsMatch(fipe)) erros.Add("Código FIPE inválido (ex.: 001004-9).");
        if (fipe is not null && VersoesCarregadas)
        {
            if (Versoes.Count == 0) erros.Add($"O ano {Ano} não existe para o código FIPE {fipe}.");
            else if (VersaoSelecionada is null) erros.Add("Escolha a versão FIPE (ano e combustível).");
        }

        if (erros.Count > 0)
        {
            Erro = string.Join(Environment.NewLine, erros);
            return;
        }

        var ano = (int)Ano!.Value;
        var tipo = TipoSelecionado.Tipo;
        if (fipe is null)
        {
            _veiculo.CodigoAnoFipe = null;
            _veiculo.VersaoFipe = null;
        }
        else if (VersaoSelecionada is not null)
        {
            _veiculo.CodigoAnoFipe = VersaoSelecionada.Codigo;
            _veiculo.VersaoFipe = VersaoSelecionada.Nome;
        }
        else if (fipe != _veiculo.CodigoFipe || tipo != _veiculo.Tipo
                 || !(_veiculo.CodigoAnoFipe?.StartsWith($"{ano}-", StringComparison.Ordinal) ?? true)
                    && !(_veiculo.CodigoAnoFipe?.StartsWith("32000-", StringComparison.Ordinal) ?? false))
        {
            // Versões não carregadas (ex.: sem internet) e a escolha anterior não vale mais:
            // volta à escolha automática pelo ano.
            _veiculo.CodigoAnoFipe = null;
            _veiculo.VersaoFipe = null;
        }

        _veiculo.Tipo = tipo;
        _veiculo.Marca = Marca.Trim();
        _veiculo.Modelo = Modelo.Trim();
        _veiculo.Placa = placa;
        _veiculo.Ano = ano;
        _veiculo.Cor = Cor.Trim();
        _veiculo.Renavam = renavam;
        _veiculo.CodigoFipe = fipe;
        _veiculo.BuscaAutomatica = BuscaAutomatica;
        Fechar(_veiculo);
    }

    [RelayCommand] private void Cancelar() => Fechar(null);
}
