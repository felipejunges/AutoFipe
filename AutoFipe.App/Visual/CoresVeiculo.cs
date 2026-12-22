using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Avalonia.Media;

namespace AutoFipe.App.Visual;

/// <summary>Converte o nome da cor do veículo (texto livre) numa cor para o avatar.</summary>
public static class CoresVeiculo
{
    private static readonly (string Nome, Color Cor)[] Mapa =
    [
        ("prata", Color.Parse("#B8BEC6")), ("cinza", Color.Parse("#6B7280")), ("grafite", Color.Parse("#3F444C")),
        ("chumbo", Color.Parse("#4B5058")), ("preto", Color.Parse("#1F2125")), ("branco", Color.Parse("#F4F4F2")),
        ("vermelho", Color.Parse("#C62828")), ("vinho", Color.Parse("#6D1A2A")), ("bordo", Color.Parse("#6D1A2A")),
        ("azul", Color.Parse("#1E56A0")), ("verde", Color.Parse("#2E7D4F")), ("amarelo", Color.Parse("#F2C230")),
        ("laranja", Color.Parse("#E8772E")), ("bege", Color.Parse("#D8C7A3")), ("marrom", Color.Parse("#6B4A2F")),
        ("dourado", Color.Parse("#C9A24B")), ("rosa", Color.Parse("#E37BA8")), ("roxo", Color.Parse("#6A3FA0")),
        ("lilas", Color.Parse("#A88BD0")), ("bronze", Color.Parse("#9C6B3C")), ("champagne", Color.Parse("#E2D3B1"))
    ];

    private static readonly Color Padrao = Color.Parse("#6366F1");

    public static Color Cor(string? nome)
    {
        var n = SemAcento(nome ?? "").ToLowerInvariant();
        foreach (var (chave, cor) in Mapa)
            if (n.Contains(chave)) return cor;
        return Padrao;
    }

    public static IBrush Fundo(string? nome) => new SolidColorBrush(Cor(nome));

    /// <summary>Branco ou escuro, o que contrastar melhor com a cor de fundo.</summary>
    public static IBrush Frente(string? nome)
    {
        var c = Cor(nome);
        var lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
        return lum > 0.6 ? new SolidColorBrush(Color.Parse("#1F2937")) : Brushes.White;
    }

    private static string SemAcento(string s) =>
        new(s.Normalize(NormalizationForm.FormD)
            .Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());

    /// <summary>"ABC1234" → "ABC-1234"; placa Mercosul fica como está.</summary>
    public static string FormatarPlaca(string placa) =>
        placa.Length == 7 && char.IsDigit(placa[4]) ? $"{placa[..3]}-{placa[3..]}" : placa;
}
