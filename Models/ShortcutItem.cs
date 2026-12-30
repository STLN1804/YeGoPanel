using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace YeGoPanel.Models;

/// <summary>Runtime, bindable view of a shortcut.</summary>
public sealed class ShortcutItem : INotifyPropertyChanged
{
    private static readonly (string A, string B)[] TileGradients =
    {
        ("#4F8CFF", "#7B5CFF"), ("#FF7A59", "#FF3F86"), ("#16C7B6", "#1D8CFF"),
        ("#FFB347", "#FF6A3D"), ("#8E6CFF", "#D65CFF"), ("#29B6F6", "#00D4A8"),
        ("#F25F8B", "#B95CFF"), ("#5C7CFA", "#22B8CF")
    };

    private ImageSource? _icon;
    private bool _canMoveUp;
    private bool _canMoveDown;

    public ShortcutItem(ShortcutConfig config)
    {
        Config = config;
        Monogram = BuildMonogram(config.Name);
        TileBrush = BuildTileBrush(config.Name + config.Id);
    }

    public ShortcutConfig Config { get; }
    public string Id => Config.Id;
    public string Name => Config.Name;
    public string Target => Config.Target;
    public ShortcutKind Kind => Config.Kind;
    public string Monogram { get; }
    public Brush TileBrush { get; }

    /// <summary>Favicons sit inset on their tile; application icons fill more of it.</summary>
    public Thickness IconMargin => Kind == ShortcutKind.Web ? new Thickness(13) : new Thickness(4);

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value)) return;
            _icon = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasIcon));
            OnPropertyChanged(nameof(IconVisibility));
            OnPropertyChanged(nameof(MonogramVisibility));
        }
    }

    public bool HasIcon => _icon != null;
    public Visibility IconVisibility => _icon != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MonogramVisibility => _icon == null ? Visibility.Visible : Visibility.Collapsed;

    public bool CanMoveUp
    {
        get => _canMoveUp;
        set { if (_canMoveUp != value) { _canMoveUp = value; OnPropertyChanged(); } }
    }

    public bool CanMoveDown
    {
        get => _canMoveDown;
        set { if (_canMoveDown != value) { _canMoveDown = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    internal static string BuildMonogram(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        string trimmed = name.Trim();
        string element = StringInfo.GetNextTextElement(trimmed);
        if (element.Length == 1 && char.IsLetter(element[0]))
            return element.ToUpperInvariant();
        return element;
    }

    internal static Brush BuildTileBrush(string key)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in key)
            {
                hash ^= c;
                hash *= 16777619;
            }
            var pair = TileGradients[(int)(hash % (uint)TileGradients.Length)];
            var a = (Color)ColorConverter.ConvertFromString(pair.A)!;
            var b = (Color)ColorConverter.ConvertFromString(pair.B)!;
            var brush = new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1));
            brush.Freeze();
            return brush;
        }
    }
}
