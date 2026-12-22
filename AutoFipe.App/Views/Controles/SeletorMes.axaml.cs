using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace AutoFipe.App.Views.Controles;

/// <summary>
/// Seletor de mês/ano: aceita digitação ("11/2024", "112024", "nov/24", "novembro de 2024"), ↑/↓ para
/// mudar de mês, e um painel com a grade de meses do ano. Meses fora do intervalo ou já marcados
/// (ex.: que já têm valor FIPE) ficam desabilitados no painel.
/// </summary>
public partial class SeletorMes : UserControl
{
    public static readonly StyledProperty<DateOnly?> MesProperty =
        AvaloniaProperty.Register<SeletorMes, DateOnly?>(nameof(Mes), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<DateOnly> MinimoProperty =
        AvaloniaProperty.Register<SeletorMes, DateOnly>(nameof(Minimo), new DateOnly(2001, 1, 1));

    public static readonly StyledProperty<DateOnly> MaximoProperty =
        AvaloniaProperty.Register<SeletorMes, DateOnly>(nameof(Maximo), new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1));

    public static readonly StyledProperty<IReadOnlyDictionary<DateOnly, decimal>?> MarcadosProperty =
        AvaloniaProperty.Register<SeletorMes, IReadOnlyDictionary<DateOnly, decimal>?>(nameof(Marcados));

    /// <summary>Mês selecionado (sempre o dia 1º).</summary>
    public DateOnly? Mes { get => GetValue(MesProperty); set => SetValue(MesProperty, value); }
    public DateOnly Minimo { get => GetValue(MinimoProperty); set => SetValue(MinimoProperty, value); }
    public DateOnly Maximo { get => GetValue(MaximoProperty); set => SetValue(MaximoProperty, value); }
    /// <summary>Meses que já têm valor (exibidos com um ponto e desabilitados no painel).</summary>
    public IReadOnlyDictionary<DateOnly, decimal>? Marcados { get => GetValue(MarcadosProperty); set => SetValue(MarcadosProperty, value); }

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly string[] NomesMeses =
        ["janeiro", "fevereiro", "marco", "abril", "maio", "junho",
         "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    // O Flyout não é um Control: o XAML não gera campo para ele.
    private Flyout Painel => (Flyout)BotaoCalendario.Flyout!;

    private readonly Button[] _botoes = new Button[12];
    private int _anoExibido = DateTime.Today.Year;
    private bool _escrevendo;
    private bool _mantendoTexto; // ao invalidar, limpa o valor sem apagar o que foi digitado
    private string _textoAnterior = "";

    public SeletorMes()
    {
        InitializeComponent();

        for (var i = 0; i < 12; i++)
        {
            var mes = i + 1;
            var botao = new Button
            {
                Classes = { "mes" },
                Content = new StackPanel
                {
                    Spacing = 2,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = PtBr.DateTimeFormat.GetAbbreviatedMonthName(mes).TrimEnd('.'), HorizontalAlignment = HorizontalAlignment.Center },
                        new Ellipse { Width = 5, Height = 5, Classes = { "marca" }, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            ToolTip.SetShowOnDisabled(botao, true);
            botao.Click += (_, _) => Escolher(new DateOnly(_anoExibido, mes, 1));
            _botoes[i] = botao;
            Grade.Children.Add(botao);
        }

        AnoAnterior.Click += (_, _) => { _anoExibido--; AtualizarGrade(); };
        ProximoAno.Click += (_, _) => { _anoExibido++; AtualizarGrade(); };
        MesAtual.Click += (_, _) => Escolher(Maximo);
        Painel.Opening += (_, _) =>
        {
            _anoExibido = (Mes ?? Maximo).Year;
            AtualizarGrade();
        };

        Texto.LostFocus += (_, _) => ConfirmarTexto();
        Texto.TextChanged += (_, _) => InserirBarra();
        // Túnel: intercepta ↑/↓/Enter antes do próprio TextBox.
        Texto.AddHandler(KeyDownEvent, AoPressionarTecla, RoutingStrategies.Tunnel);

        AtualizarTexto();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MesProperty && !_mantendoTexto) AtualizarTexto();
        else if (change.Property == MinimoProperty || change.Property == MaximoProperty || change.Property == MarcadosProperty)
            AtualizarGrade();
    }

    // ---- Painel ---------------------------------------------------------------------------

    private void Escolher(DateOnly mes)
    {
        Mes = mes;
        AtualizarTexto();
        Painel.Hide();
        Texto.Focus();
        Texto.CaretIndex = Texto.Text?.Length ?? 0;
    }

    private void AtualizarGrade()
    {
        AnoTexto.Text = _anoExibido.ToString();
        AnoAnterior.IsEnabled = _anoExibido > Minimo.Year;
        ProximoAno.IsEnabled = _anoExibido < Maximo.Year;
        var hoje = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        var algumMarcado = false;

        for (var i = 0; i < 12; i++)
        {
            var data = new DateOnly(_anoExibido, i + 1, 1);
            var botao = _botoes[i];
            var marcado = Marcados is not null && Marcados.TryGetValue(data, out _);
            var foraDoIntervalo = data < Minimo || data > Maximo;
            algumMarcado |= marcado;

            botao.IsEnabled = !foraDoIntervalo && !marcado;
            botao.Classes.Set("selecionado", Mes == data);
            botao.Classes.Set("atual", data == hoje);
            ((StackPanel)botao.Content!).Children[1].IsVisible = marcado;

            ToolTip.SetTip(botao,
                marcado ? $"{data.ToString("MMMM/yyyy", PtBr)}: já tem valor FIPE ({Marcados![data].ToString("C", PtBr)})"
                : foraDoIntervalo ? (data > Maximo ? "Mês futuro" : "Antes do início da Tabela FIPE")
                : null);
        }
        Legenda.IsVisible = algumMarcado;
        MesAtual.IsEnabled = Marcados is null || !Marcados.ContainsKey(Maximo);
    }

    // ---- Texto ----------------------------------------------------------------------------

    private void AtualizarTexto()
    {
        _escrevendo = true;
        Texto.Text = Mes is { } m ? m.ToString("MM/yyyy") : "";
        _textoAnterior = Texto.Text;
        _escrevendo = false;
        NomeMes.Text = Mes is { } d ? d.ToString("MMMM", PtBr) : "";
        Texto.Classes.Set("invalido", false);
        ToolTip.SetTip(Texto, null);
    }

    private void ConfirmarTexto()
    {
        var texto = Texto.Text ?? "";
        if (string.IsNullOrWhiteSpace(texto))
        {
            Mes = null;
            AtualizarTexto();
            return;
        }

        var data = Interpretar(texto);
        if (data is { } d && d >= Minimo && d <= Maximo)
        {
            Mes = d;
            AtualizarTexto();
            return;
        }

        // Inválido: mantém o texto para correção e limpa o valor.
        _mantendoTexto = true;
        try { Mes = null; }
        finally { _mantendoTexto = false; }
        NomeMes.Text = "";
        Texto.Classes.Set("invalido", true);
        ToolTip.SetTip(Texto, data is null
            ? "Use mm/aaaa (ex.: 11/2024) ou o nome do mês (ex.: nov/2024)."
            : $"Escolha um mês entre {Minimo:MM/yyyy} e {Maximo:MM/yyyy}.");
    }

    /// <summary>Depois de dois dígitos do mês, insere a barra automaticamente.</summary>
    private void InserirBarra()
    {
        if (_escrevendo) return;
        var texto = Texto.Text ?? "";
        // Quem digita a barra logo após a automática não deve ficar com "//".
        var dupla = texto.IndexOf("//", StringComparison.Ordinal);
        if (dupla >= 0)
        {
            _escrevendo = true;
            Texto.Text = texto.Remove(dupla, 1);
            Texto.CaretIndex = dupla + 1;
            _escrevendo = false;
            texto = Texto.Text;
        }
        if (texto.Length == 2 && _textoAnterior.Length == 1 && texto.All(char.IsDigit))
        {
            _escrevendo = true;
            Texto.Text = texto + "/";
            Texto.CaretIndex = 3;
            _escrevendo = false;
        }
        _textoAnterior = Texto.Text ?? "";
        Texto.Classes.Set("invalido", false);
        // O nome do mês só vale para o texto já confirmado.
        if (Mes is not { } m || _textoAnterior != m.ToString("MM/yyyy")) NomeMes.Text = "";
    }

    private void AoPressionarTecla(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                ConfirmarTexto();
                break; // não marca como tratado: o Enter ainda aciona o botão padrão (Salvar)
            case Key.Up or Key.Down:
                ConfirmarTexto();
                var baseMes = Mes ?? Maximo;
                var novo = baseMes.AddMonths(e.Key == Key.Up ? 1 : -1);
                if (novo >= Minimo && novo <= Maximo) Mes = novo;
                else Mes = baseMes;
                Texto.CaretIndex = Texto.Text?.Length ?? 0;
                e.Handled = true;
                break;
        }
    }

    /// <summary>Interpreta "11/2024", "11-24", "112024", "1124", "nov/2024", "novembro de 2024", "nov 24".</summary>
    public static DateOnly? Interpretar(string texto)
    {
        var t = SemAcento(texto.Trim().ToLowerInvariant());

        int mes, ano;
        var num = Regex.Match(t, @"^(\d{1,2})\s*[/\-. ]\s*(\d{2}|\d{4})$");
        var soDigitos = Regex.Match(t, @"^(\d{2})(\d{2}|\d{4})$");
        var nome = Regex.Match(t, @"^([a-z]{3,})\.?\s*(?:de\s+|/|-)?\s*(\d{2}|\d{4})$");

        if (num.Success) { mes = int.Parse(num.Groups[1].Value); ano = int.Parse(num.Groups[2].Value); }
        else if (soDigitos.Success) { mes = int.Parse(soDigitos.Groups[1].Value); ano = int.Parse(soDigitos.Groups[2].Value); }
        else if (nome.Success)
        {
            var prefixo = nome.Groups[1].Value;
            mes = Array.FindIndex(NomesMeses, n => n.StartsWith(prefixo, StringComparison.Ordinal)) + 1;
            ano = int.Parse(nome.Groups[2].Value);
        }
        else return null;

        if (ano < 100) ano += 2000;
        if (mes is < 1 or > 12 || ano is < 1900 or > 2999) return null;
        return new DateOnly(ano, mes, 1);
    }

    private static string SemAcento(string s) =>
        new(s.Normalize(NormalizationForm.FormD)
            .Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
}
