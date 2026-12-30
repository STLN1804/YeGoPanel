using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using YeGoPanel.Models;

namespace YeGoPanel.Views;

public partial class ShortcutDock : UserControl
{
    private Brush _defaultBorderBrush = null!;

    public ShortcutDock()
    {
        InitializeComponent();
        _defaultBorderBrush = DockShell.BorderBrush;
    }

    public event Action<ShortcutItem>? ShortcutActivated;

    public void SetItemsSource(ObservableCollection<ShortcutItem> items)
    {
        DockItems.ItemsSource = items;
    }

    /// <summary>Tints the dock border with the current theme accent.</summary>
    public void ApplyPalette(ThemePalette palette)
    {
        Color c = palette.Accent;
        var brush = new SolidColorBrush(Color.FromArgb(58, c.R, c.G, c.B));
        brush.Freeze();
        DockShell.BorderBrush = brush;
        _defaultBorderBrush = brush;
    }

    private void Shortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ShortcutItem item })
            ShortcutActivated?.Invoke(item);
    }
}
