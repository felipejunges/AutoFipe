using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoFipe.App.Visual;
using AutoFipe.Core.Data;
using AutoFipe.Core.Models;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace AutoFipe.App.Services;

/// <summary>Exporta os veículos e suas cotações para uma planilha Excel (.xlsx), uma aba por veículo.</summary>
public class ExcelExportService(AutoFipeDbFactory db)
{
    private const string FormatoMoeda = "\"R$\" #,##0.00";
    private const string FormatoVariacaoMoeda = "+\"R$\" #,##0.00;-\"R$\" #,##0.00;\"R$\" 0.00";
    private const string FormatoVariacaoPct = "+0.0%;-0.0%;0.0%";
    // [$-416] = pt-BR: meses como "dez/2026" em qualquer idioma do Excel/LibreOffice.
    private const string FormatoMes = "[$-416]mmm/yyyy";
    private const string FormatoData = "dd/mm/yyyy";

    private static readonly XLColor Indigo = XLColor.FromHtml("#4F46E5");
    private static readonly XLColor Cinza = XLColor.FromHtml("#6B7280");
    private static readonly XLColor FundoInfo = XLColor.FromHtml("#F3F4F6");
    private static readonly XLColor Verde = XLColor.FromHtml("#15803D");
    private static readonly XLColor Vermelho = XLColor.FromHtml("#DC2626");
    private static readonly XLColor Borda = XLColor.FromHtml("#E5E7EB");

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <returns>Quantidade de veículos (abas) exportados.</returns>
    public async Task<int> ExportarAsync(string destino, CancellationToken ct = default)
    {
        List<Veiculo> veiculos;
        await using (var ctx = db.CreateDbContext())
        {
            veiculos = await ctx.Veiculos.AsNoTracking()
                .Include(v => v.Cotacoes)
                .ToListAsync(ct);
        }
        if (veiculos.Count == 0)
            throw new InvalidOperationException("Não há veículos cadastrados para exportar.");

        veiculos = veiculos.OrderBy(v => v.Marca, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(v => v.Modelo, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(v => v.Placa)
            .ToList();

        using var wb = new XLWorkbook();
        wb.Author = "AutoFipe";
        wb.Properties.Title = "Cotações AutoFipe";

        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var n = 0;
        foreach (var v in veiculos)
        {
            ct.ThrowIfCancellationRequested();
            var ws = wb.Worksheets.Add(NomeAba(v, nomes));
            PreencherAba(ws, v, ++n);
        }

        wb.SaveAs(destino);
        return veiculos.Count;
    }

    private static void PreencherAba(IXLWorksheet ws, Veiculo v, int indice)
    {
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 11;
        ws.ShowGridLines = false;

        // ---- Cabeçalho ----
        var titulo = ws.Cell(1, 1);
        titulo.Value = $"{v.Marca} {v.Modelo}".Trim();
        titulo.Style.Font.SetBold().Font.SetFontSize(16).Font.SetFontColor(Indigo);
        var sub = ws.Cell(2, 1);
        sub.Value = $"Exportado pelo AutoFipe em {DateTime.Now.ToString("dd/MM/yyyy HH:mm", PtBr)}";
        sub.Style.Font.SetFontColor(Cinza).Font.SetItalic();

        var cotacoes = v.Cotacoes.OrderBy(c => c.Data).ThenBy(c => c.CriadoEm).ToList();
        var fipe = cotacoes.Where(c => c.Origem.EhFipe()).ToList();
        var atual = fipe.LastOrDefault();

        var info = new List<(string Rotulo, XLCellValue Valor, string? Formato)>
        {
            ("Placa", CoresVeiculo.FormatarPlaca(v.Placa), null),
            ("Tipo", v.Tipo.ToDisplay(), null),
            ("Ano (modelo)", v.Ano, "0"),
            ("Cor", v.Cor, null),
            ("RENAVAM", v.Renavam ?? "—", null),
            ("Código FIPE", v.CodigoFipe ?? "—", null),
            ("Busca automática", v.CodigoFipe is null ? "—" : v.BuscaAutomatica ? "Ativa" : "Desligada", null),
            ("Versão FIPE", v.VersaoFipe ?? (v.CodigoFipe is null ? "—" : "automática (pelo ano)"), null),
            ("Valor FIPE atual", atual is null ? "—" : atual.Valor, FormatoMoeda),
            ("Mês de referência", atual is null ? "—" : atual.Data.ToDateTime(TimeOnly.MinValue), FormatoMes),
        };

        var linha = 4;
        foreach (var (rotulo, valor, formato) in info)
        {
            var r = ws.Cell(linha, 1);
            r.Value = rotulo;
            r.Style.Font.SetBold().Font.SetFontColor(Cinza);
            var c = ws.Cell(linha, 2);
            c.Value = valor;
            c.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
            if (formato is not null && !valor.IsText) c.Style.NumberFormat.Format = formato;
            linha++;
        }
        var bloco = ws.Range(4, 1, linha - 1, 3);
        bloco.Style.Fill.SetBackgroundColor(FundoInfo);
        bloco.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(Borda);

        // ---- Tabela de cotações ----
        linha += 1;
        var cab = linha;
        string[] colunas = ["Data", "Origem", "Valor", "Variação (R$)", "Variação (%)", "Comparado com", "Observação", "Valor modificado em"];
        for (var i = 0; i < colunas.Length; i++) ws.Cell(cab, i + 1).Value = colunas[i];
        var cabecalho = ws.Range(cab, 1, cab, colunas.Length);
        cabecalho.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(Indigo);
        ws.Range(cab, 3, cab, 5).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);

        if (cotacoes.Count == 0)
        {
            ws.Range(cab, 1, cab, colunas.Length).Style.Font.SetBold();
            var vazio = ws.Cell(cab + 1, 1);
            vazio.Value = "Nenhuma cotação registrada.";
            vazio.Style.Font.SetItalic().Font.SetFontColor(Cinza);
        }
        else
        {
            foreach (var c in cotacoes)
            {
                linha++;
                var ehFipe = c.Origem.EhFipe();
                // Mesma regra do dashboard: FIPE compara com o mês FIPE anterior;
                // outro valor compara com a FIPE vigente na data.
                Cotacao? baseVar = ehFipe
                    ? fipe.IndexOf(c) is var idx and > 0 ? fipe[idx - 1] : null
                    : fipe.LastOrDefault(f => f.Data <= c.Data);

                var data = ws.Cell(linha, 1);
                data.Value = c.Data.ToDateTime(TimeOnly.MinValue);
                data.Style.NumberFormat.Format = ehFipe ? FormatoMes : FormatoData;
                data.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);

                ws.Cell(linha, 2).Value = c.Origem switch
                {
                    OrigemCotacao.Fipe => "FIPE (consulta)",
                    OrigemCotacao.FipeInformada => "FIPE (informado)",
                    _ => "Outro valor"
                };
                ws.Cell(linha, 3).Value = c.Valor;
                ws.Cell(linha, 3).Style.NumberFormat.Format = FormatoMoeda;

                if (baseVar is { Valor: > 0 })
                {
                    var dif = c.Valor - baseVar.Valor;
                    ws.Cell(linha, 4).Value = dif;
                    ws.Cell(linha, 4).Style.NumberFormat.Format = FormatoVariacaoMoeda;
                    ws.Cell(linha, 5).Value = c.Valor / baseVar.Valor - 1;
                    ws.Cell(linha, 5).Style.NumberFormat.Format = FormatoVariacaoPct;
                    if (dif != 0)
                        ws.Range(linha, 4, linha, 5).Style.Font.SetFontColor(dif > 0 ? Verde : Vermelho);
                    var mes = baseVar.Data.ToString("MMM/yyyy", PtBr);
                    ws.Cell(linha, 6).Value = ehFipe ? $"FIPE anterior ({mes})" : $"FIPE vigente ({mes})";
                }
                ws.Cell(linha, 7).Value = c.Observacao ?? "";
                if (c.ModificadoEm is { } mod)
                {
                    ws.Cell(linha, 8).Value = mod.ToLocalTime();
                    ws.Cell(linha, 8).Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
                }
            }

            var tabela = ws.Range(cab, 1, linha, colunas.Length).CreateTable($"Cotacoes{indice}");
            tabela.Theme = XLTableTheme.None;
            tabela.ShowAutoFilter = true;
            // Estilo explícito (o LibreOffice ignora temas de tabela do Excel).
            var corpo = ws.Range(cab + 1, 1, linha, colunas.Length);
            corpo.Style.Border.SetBottomBorder(XLBorderStyleValues.Thin).Border.SetBottomBorderColor(Borda);
            corpo.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            for (var r = cab + 2; r <= linha; r += 2)
                ws.Range(r, 1, r, colunas.Length).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F9FAFB"));
            ws.SheetView.FreezeRows(cab);
        }

        // ---- Larguras e impressão ----
        ws.Columns(1, colunas.Length).AdjustToContents(cab, Math.Max(linha, cab + 1));
        ws.Column(1).Width = Math.Max(ws.Column(1).Width, 20);
        ws.Column(2).Width = Math.Max(ws.Column(2).Width, 24);
        foreach (var col in new[] { 3, 4, 5 }) ws.Column(col).Width = Math.Max(ws.Column(col).Width, 15);
        ws.Column(6).Width = Math.Max(ws.Column(6).Width, 22) + 2;
        ws.Column(6).Style.Alignment.SetIndent(1);
        ws.Column(7).Width = Math.Clamp(ws.Column(7).Width, 30, 70);
        ws.Column(7).Style.Alignment.SetWrapText();
        ws.Column(8).Width = Math.Max(ws.Column(8).Width, 18);
        ws.Cell(1, 1).Style.Alignment.SetWrapText(false);

        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Header.Center.AddText(titulo.GetString());
        ws.PageSetup.Footer.Right.AddText("Página ");
        ws.PageSetup.Footer.Right.AddText(XLHFPredefinedText.PageNumber);
    }

    /// <summary>Nome de aba válido e único: "ABC-1D23 Palio EX" (máx. 31 caracteres, sem : \ / ? * [ ]).</summary>
    private static string NomeAba(Veiculo v, HashSet<string> usados)
    {
        var bruto = $"{CoresVeiculo.FormatarPlaca(v.Placa)} {v.Modelo}";
        var limpo = new string(bruto.Select(ch => ":\\/?*[]".Contains(ch) ? ' ' : ch).ToArray());
        limpo = string.Join(' ', limpo.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim('\'');
        if (limpo.Length == 0) limpo = "Veículo";

        var nome = Cortar(limpo, 31);
        for (var i = 2; !usados.Add(nome); i++)
        {
            var sufixo = $" ({i})";
            nome = Cortar(limpo, 31 - sufixo.Length) + sufixo;
        }
        return nome;
    }

    private static string Cortar(string s, int max) => s.Length <= max ? s : s[..max].TrimEnd();
}
