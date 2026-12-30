using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace YeGoPanel.Models;

public enum WidgetButtonKind
{
    Application,
    Web,
    FullscreenClock
}

public sealed class WidgetButtonConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public WidgetButtonKind Kind { get; set; } = WidgetButtonKind.Application;
    public string? IconFile { get; set; }

    public static WidgetButtonConfig Clock() => new()
    {
        Kind = WidgetButtonKind.FullscreenClock,
        Name = "全屏时钟",
        Target = ""
    };

    public ShortcutConfig ToShortcutConfig() => new()
    {
        Id = Id,
        Name = Name,
        Target = Target,
        Kind = Kind == WidgetButtonKind.Web ? ShortcutKind.Web : ShortcutKind.Application,
        IconFile = IconFile
    };

    public static WidgetButtonConfig Copy(WidgetButtonConfig b) => new()
    {
        Id = b.Id,
        Name = b.Name,
        Target = b.Target,
        Kind = b.Kind,
        IconFile = b.IconFile
    };
}

public sealed class WidgetConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "快捷组件";
    public double Left { get; set; } = 60;
    public double Top { get; set; } = 60;
    public bool Topmost { get; set; } = false;
    public List<WidgetButtonConfig> Buttons { get; set; } = new();

    public static WidgetConfig Copy(WidgetConfig w)
    {
        var copy = new WidgetConfig
        {
            Id = w.Id,
            Title = w.Title,
            Left = w.Left,
            Top = w.Top,
            Topmost = w.Topmost,
            Buttons = new List<WidgetButtonConfig>()
        };
        foreach (var b in w.Buttons) copy.Buttons.Add(WidgetButtonConfig.Copy(b));
        return copy;
    }
}

public sealed class WidgetButtonItem : INotifyPropertyChanged
{
    private ImageSource? _icon;

    public WidgetButtonItem(WidgetButtonConfig config)
    {
        Config = config;
        Monogram = ShortcutItem.BuildMonogram(config.Name);
        TileBrush = ShortcutItem.BuildTileBrush(config.Name + config.Id);
    }

    public WidgetButtonConfig Config { get; }
    public string Name => Config.Kind == WidgetButtonKind.FullscreenClock ? "全屏时钟" : Config.Name;
    public bool IsClock => Config.Kind == WidgetButtonKind.FullscreenClock;
    public string Monogram { get; }
    public Brush TileBrush { get; }
    public string ClockGlyph => "\uE121";
    public string Tooltip => IsClock ? "打开全屏时钟（Esc 返回桌面）" : $"{Name}\n{Config.Target}";

    public ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value)) return;
            _icon = value;
            OnPropertyChanged(nameof(Icon));
            OnPropertyChanged(nameof(HasIcon));
            OnPropertyChanged(nameof(HasMonogram));
            OnPropertyChanged(nameof(IconMargin));
        }
    }

    public bool HasIcon => Icon != null && !IsClock;
    public bool HasMonogram => Icon == null && !IsClock;
    public Thickness IconMargin => Config.Kind == WidgetButtonKind.Web ? new Thickness(13) : new Thickness(4);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
