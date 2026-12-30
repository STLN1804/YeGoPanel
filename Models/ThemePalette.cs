using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace YeGoPanel.Models;

public sealed class ThemePalette
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Tagline { get; init; } = "";
    public Color BgTop { get; init; }
    public Color BgBottom { get; init; }
    public Color GlowA { get; init; }
    public Color GlowB { get; init; }
    public Color GlowC { get; init; }
    public Color Accent { get; init; }
    public Color Accent2 { get; init; }
    public Color Preview1 { get; init; }
    public Color Preview2 { get; init; }
    public Color Preview3 { get; init; }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    public LinearGradientBrush CreatePreviewBrush()
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1)
        };
        b.GradientStops.Add(new GradientStop(Preview1, 0.0));
        b.GradientStops.Add(new GradientStop(Preview2, 0.52));
        b.GradientStops.Add(new GradientStop(Preview3, 1.0));
        b.Freeze();
        return b;
    }

    public LinearGradientBrush CreateBackgroundBrush()
    {
        var b = new LinearGradientBrush
        {
            StartPoint = new Point(0.1, 0),
            EndPoint = new Point(0.9, 1)
        };
        b.GradientStops.Add(new GradientStop(BgTop, 0.0));
        b.GradientStops.Add(new GradientStop(BgBottom, 1.0));
        b.Freeze();
        return b;
    }
}

public static class ThemeCatalog
{
    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    private static readonly ThemePalette[] Palettes =
    {
        new()
        {
            Id = "aurora", Name = "极光", Tagline = "清冷通透",
            BgTop = Hex("#060812"), BgBottom = Hex("#0B1022"),
            GlowA = Hex("#2BC8FF"), GlowB = Hex("#6D5BFF"), GlowC = Hex("#1EE6B0"),
            Accent = Hex("#7BE5FF"), Accent2 = Hex("#9F8CFF"),
            Preview1 = Hex("#081226"), Preview2 = Hex("#25BDF5"), Preview3 = Hex("#735CFF")
        },
        new()
        {
            Id = "sunset", Name = "暮光", Tagline = "热烈柔和",
            BgTop = Hex("#0D0709"), BgBottom = Hex("#190B12"),
            GlowA = Hex("#FF6A4D"), GlowB = Hex("#FF3F86"), GlowC = Hex("#FFB65C"),
            Accent = Hex("#FFB38C"), Accent2 = Hex("#FF7AA8"),
            Preview1 = Hex("#230B12"), Preview2 = Hex("#FF6047"), Preview3 = Hex("#F43B86")
        },
        new()
        {
            Id = "ocean", Name = "深海", Tagline = "沉静专注",
            BgTop = Hex("#030A14"), BgBottom = Hex("#06152A"),
            GlowA = Hex("#1F7BFF"), GlowB = Hex("#15D3C8"), GlowC = Hex("#4B3DF5"),
            Accent = Hex("#6FE8FF"), Accent2 = Hex("#4AA8FF"),
            Preview1 = Hex("#041121"), Preview2 = Hex("#1C77F2"), Preview3 = Hex("#14CFC4")
        },
        new()
        {
            Id = "amber", Name = "鎏金", Tagline = "温暖典雅",
            BgTop = Hex("#0C0905"), BgBottom = Hex("#171006"),
            GlowA = Hex("#FF9A3C"), GlowB = Hex("#FFD56B"), GlowC = Hex("#C25A1C"),
            Accent = Hex("#FFD58A"), Accent2 = Hex("#FF9D4D"),
            Preview1 = Hex("#1A1006"), Preview2 = Hex("#FF9838"), Preview3 = Hex("#FFD166")
        },
        new()
        {
            Id = "graphite", Name = "石墨", Tagline = "极简克制",
            BgTop = Hex("#090A0C"), BgBottom = Hex("#13151A"),
            GlowA = Hex("#8FA7C7"), GlowB = Hex("#C7B7E8"), GlowC = Hex("#77869C"),
            Accent = Hex("#EBF0F7"), Accent2 = Hex("#A8B8CE"),
            Preview1 = Hex("#101216"), Preview2 = Hex("#77869C"), Preview3 = Hex("#B9ABD8")
        }
    };

    public static IReadOnlyList<ThemePalette> All => Palettes;

    public static ThemePalette Get(string? id)
    {
        return Palettes.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Palettes[0];
    }

    public static ThemePalette Next(string? id)
    {
        var cur = Get(id);
        int idx = Array.IndexOf(Palettes, cur);
        return Palettes[(idx + 1) % Palettes.Length];
    }
}
