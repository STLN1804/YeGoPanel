using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using YeGoPanel.Models;
using YeGoPanel.Services;

namespace YeGoPanel.Views;

public sealed class WidgetButtonDialog : Window
{
    private readonly RadioButton _appRadio;
    private readonly RadioButton _webRadio;
    private readonly RadioButton _clockRadio;
    private readonly TextBox _nameBox;
    private readonly TextBox _targetBox;
    private readonly Grid _targetRow;
    private readonly TextBlock _targetLabel;
    private readonly Button _browseButton;
    private readonly TextBlock _errorText;

    public WidgetButtonConfig? Result { get; private set; }

    public WidgetButtonDialog(Window? owner)
    {
        Owner = owner;
        Title = "添加按钮";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        Background = new SolidColorBrush(Color.FromRgb(18, 22, 32));
        FontFamily = (FontFamily)Application.Current.FindResource("FontUI");

        var root = new Border
        {
            Padding = new Thickness(26, 22, 26, 22),
            BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20)
        };
        var stack = new StackPanel();
        root.Child = stack;
        Content = root;

        stack.Children.Add(new TextBlock
        {
            Text = "添加桌面按钮",
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("TextPrimary"),
            Margin = new Thickness(0, 0, 0, 16)
        });

        var kindPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        _appRadio = MakeChip("应用程序", "kind", true, kindPanel);
        _webRadio = MakeChip("网页", "kind", false, kindPanel);
        _clockRadio = MakeChip("全屏时钟", "kind", false, kindPanel);
        _appRadio.Checked += KindChanged;
        _webRadio.Checked += KindChanged;
        _clockRadio.Checked += KindChanged;
        stack.Children.Add(kindPanel);

        stack.Children.Add(MakeLabel("按钮名称"));
        _nameBox = MakeTextBox("例如：微信 / 哔哩哔哩");
        stack.Children.Add(_nameBox);

        _targetLabel = MakeLabel("程序路径或程序名");
        stack.Children.Add(_targetLabel);
        _targetRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        _targetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _targetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _targetBox = MakeTextBox("程序路径，或点击右侧浏览选择");
        _browseButton = new Button
        {
            Content = "浏览…",
            Style = (Style)Application.Current.FindResource("PillButton"),
            Height = 38,
            Padding = new Thickness(14, 0, 14, 0),
            FontSize = 14,
            Margin = new Thickness(10, 0, 0, 0)
        };
        _browseButton.Click += Browse_Click;
        Grid.SetColumn(_targetBox, 0);
        Grid.SetColumn(_browseButton, 1);
        _targetRow.Children.Add(_targetBox);
        _targetRow.Children.Add(_browseButton);
        stack.Children.Add(_targetRow);

        _errorText = new TextBlock
        {
            Foreground = (Brush)Application.Current.FindResource("DangerBrush"),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = Visibility.Collapsed
        };
        stack.Children.Add(_errorText);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        var cancel = new Button
        {
            Content = "取消",
            Style = (Style)Application.Current.FindResource("PillButton"),
            Height = 38,
            FontSize = 14,
            Padding = new Thickness(20, 0, 20, 0),
            Margin = new Thickness(0, 0, 12, 0),
            IsCancel = true
        };
        var ok = new Button
        {
            Content = "添加",
            Style = (Style)Application.Current.FindResource("AccentButton"),
            Height = 38,
            FontSize = 14,
            Padding = new Thickness(22, 0, 22, 0),
            IsDefault = true
        };
        ok.Click += Ok_Click;
        footer.Children.Add(cancel);
        footer.Children.Add(ok);
        stack.Children.Add(footer);

        UpdateKindUi();
    }

    private static RadioButton MakeChip(string text, string group, bool selected, Panel parent)
    {
        var rb = new RadioButton
        {
            Content = text,
            GroupName = group,
            IsChecked = selected,
            Style = (Style)Application.Current.FindResource("ChoiceChip"),
            Height = 36,
            FontSize = 13,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(0, 0, 8, 8)
        };
        parent.Children.Add(rb);
        return rb;
    }

    private static TextBlock MakeLabel(string text) => new()
    {
        Text = text,
        FontSize = 13,
        Foreground = (Brush)Application.Current.FindResource("TextSecondary"),
        Margin = new Thickness(2, 4, 0, 6)
    };

    private static TextBox MakeTextBox(string tooltip) => new()
    {
        Style = (Style)Application.Current.FindResource("YeGoPanelTextBox"),
        Height = 38,
        FontSize = 14,
        Padding = new Thickness(12, 0, 12, 0),
        ToolTip = tooltip,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private void KindChanged(object sender, RoutedEventArgs e) => UpdateKindUi();

    private void UpdateKindUi()
    {
        if (_clockRadio == null || _targetRow == null) return;
        bool isClock = _clockRadio.IsChecked == true;
        bool isWeb = _webRadio.IsChecked == true;
        _targetLabel.Visibility = isClock ? Visibility.Collapsed : Visibility.Visible;
        _targetRow.Visibility = isClock ? Visibility.Collapsed : Visibility.Visible;
        _targetLabel.Text = isWeb ? "网址（http/https）" : "程序路径或程序名";
        _targetBox.ToolTip = isWeb ? "例如 https://www.bilibili.com" : "程序路径，或点击右侧浏览选择";
        _targetBox.Text = isClock ? "" : (isWeb && !_targetBox.Text.Contains("://", StringComparison.Ordinal) && _targetBox.Text.Length == 0 ? "" : _targetBox.Text);
        if (isClock)
        {
            _nameBox.Text = "全屏时钟";
            _nameBox.IsEnabled = false;
        }
        else
        {
            if (_nameBox.Text == "全屏时钟") _nameBox.Text = "";
            _nameBox.IsEnabled = true;
        }
        _errorText.Visibility = Visibility.Collapsed;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要打开的程序",
            Filter = "可执行程序 (*.exe)|*.exe|快捷方式 (*.lnk)|*.lnk|所有文件 (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) == true)
        {
            _targetBox.Text = dlg.FileName;
            if (string.IsNullOrWhiteSpace(_nameBox.Text))
            {
                _nameBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
            }
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!TryValidateAndBuild(out var cfg, out string? error))
        {
            ShowError(error ?? "输入无效");
            return;
        }
        Result = cfg;
        DialogResult = true;
        Close();
    }

    public bool TryValidateAndBuild(out WidgetButtonConfig? cfg, out string? error)
    {
        cfg = null;
        error = null;
        string name = _nameBox.Text.Trim();
        if (name.Length == 0) { error = "请输入按钮名称"; return false; }
        if (name.Length > 24) { error = "名称最多 24 个字符"; return false; }

        if (_clockRadio.IsChecked == true)
        {
            cfg = WidgetButtonConfig.Clock();
            cfg.Name = name;
        }
        else if (_webRadio.IsChecked == true)
        {
            if (!ShortcutLauncher.TryNormalizeWebUrl(_targetBox.Text, out string url, out string? err))
            {
                error = err ?? "请输入有效的网址";
                return false;
            }
            cfg = new WidgetButtonConfig { Kind = WidgetButtonKind.Web, Name = name, Target = url };
        }
        else
        {
            string target = _targetBox.Text.Trim().Trim('"');
            if (target.Length == 0 || target.Contains("://", StringComparison.Ordinal))
            {
                error = "请输入程序路径或程序名（不是网址）";
                return false;
            }
            string resolved = ShortcutLauncher.ResolveExecutable(target);
            if (!File.Exists(resolved) && !Directory.Exists(resolved))
            {
                error = $"找不到程序“{target}”，请点击“浏览”选择程序文件";
                return false;
            }
            cfg = new WidgetButtonConfig { Kind = WidgetButtonKind.Application, Name = name, Target = target };
        }
        return true;
    }

    private void ShowError(string message)
    {
        _errorText.Text = message;
        _errorText.Visibility = Visibility.Visible;
    }
}
