using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidget.Services;

namespace DeskWidget;

/// <summary>
/// 여러 뉴스 주제를 모니터 전체에 열 단위로 깔아 보여주는 전체화면 창.
/// MainWindow의 우클릭 메뉴 "뉴스 그리드 보기"에서 연다.
/// </summary>
public partial class NewsGridWindow : Window
{
    private readonly NewsService _newsService = new();
    private readonly WeatherService _weatherService = new();
    private readonly List<string> _topics;
    private readonly Dictionary<string, ItemsControl> _columnLists = new();

    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMinutes(30) };

    private TextBlock? _clockText;
    private TextBlock? _dateText;
    private TextBlock? _weatherText;

    public NewsGridWindow(NewsSettings settings, Window owner)
    {
        InitializeComponent();

        _topics = settings.GridTopics.Take(10).ToList();

        PositionOnScreenOf(owner);
        BuildGrid();

        _clockTimer.Tick += (_, _) => UpdateClock();
        _refreshTimer.Tick += async (_, _) => await RefreshAllAsync();

        // 닫기는 실제로 창을 없애지 않고 숨긴다 — 사용자가 드래그로 맞춘 칸 비율이
        // 다시 켰을 때도 그대로 유지되게 하려는 것. 숨겨진 동안은 타이머도 멈춘다.
        IsVisibleChanged += async (_, _) =>
        {
            if (IsVisible)
            {
                _clockTimer.Start();
                _refreshTimer.Start();
                UpdateClock();
                await RefreshAllAsync();
            }
            else
            {
                _clockTimer.Stop();
                _refreshTimer.Stop();
            }
        };
        Closed += (_, _) =>
        {
            _clockTimer.Stop();
            _refreshTimer.Stop();
        };
    }

    // owner(작은 위젯)가 떠 있는 모니터를 찾아 그 화면 전체를 채운다.
    private void PositionOnScreenOf(Window owner)
    {
        var handle = new WindowInteropHelper(owner).Handle;
        var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (GetMonitorInfo(monitor, ref info))
        {
            var dpi = VisualTreeHelper.GetDpi(owner);
            Left = info.rcMonitor.Left / dpi.DpiScaleX;
            Top = info.rcMonitor.Top / dpi.DpiScaleY;
            Width = (info.rcMonitor.Right - info.rcMonitor.Left) / dpi.DpiScaleX;
            Height = (info.rcMonitor.Bottom - info.rcMonitor.Top) / dpi.DpiScaleY;
        }
        WindowState = WindowState.Maximized;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public Rect rcMonitor;
        public Rect rcWork;
        public uint dwFlags;
    }

    // 셀 사이에 GridSplitter를 끼워 넣어 사용자가 드래그로 열/행 비율을 조절할 수 있게 한다.
    // 열 폭은 행마다 독립적으로 조절된다 (행별로 별도의 안쪽 Grid를 둔다).
    // 시계/날씨는 따로 칸을 차지하지 않고, 첫 행 맨 오른쪽 칸(주제 하나) 위에 얹는다
    // — 그래야 주제 10개가 정확히 5x2로 꽉 채워진다.
    private void BuildGrid()
    {
        var columns = Math.Min(5, _topics.Count);
        var clockCellIndex = columns - 1;

        var cells = _topics
            .Select((topic, i) => i == clockCellIndex ? BuildTopicCellWithClock(topic) : BuildTopicCell(topic))
            .Cast<UIElement>()
            .ToList();

        var rows = cells
            .Select((cell, i) => (cell, row: i / columns))
            .GroupBy(x => x.row)
            .Select(g => g.Select(x => x.cell).ToList())
            .ToList();

        for (var r = 0; r < rows.Count; r++)
        {
            if (r > 0)
            {
                NewsRootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var rowSplitter = new GridSplitter
                {
                    Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch,
                    Cursor = Cursors.SizeNS, Background = Brushes.Transparent,
                    ResizeDirection = GridResizeDirection.Rows,
                };
                Grid.SetRow(rowSplitter, NewsRootGrid.RowDefinitions.Count - 1);
                NewsRootGrid.Children.Add(rowSplitter);
            }

            NewsRootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var rowGrid = BuildRow(rows[r]);
            Grid.SetRow(rowGrid, NewsRootGrid.RowDefinitions.Count - 1);
            NewsRootGrid.Children.Add(rowGrid);
        }
    }

    private static Grid BuildRow(List<UIElement> rowCells)
    {
        var rowGrid = new Grid();
        for (var c = 0; c < rowCells.Count; c++)
        {
            if (c > 0)
            {
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var colSplitter = new GridSplitter
                {
                    Width = 6, HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Cursor = Cursors.SizeWE, Background = Brushes.Transparent,
                    ResizeDirection = GridResizeDirection.Columns,
                };
                Grid.SetColumn(colSplitter, rowGrid.ColumnDefinitions.Count - 1);
                rowGrid.Children.Add(colSplitter);
            }

            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(rowCells[c], rowGrid.ColumnDefinitions.Count - 1);
            rowGrid.Children.Add(rowCells[c]);
        }
        return rowGrid;
    }

    private Border BuildTopicCell(string topic) => WrapCell(BuildTopicCellContent(topic));

    // 첫 행 맨 오른쪽 칸: 시계/날씨를 위에 얹고, 그 아래는 일반 주제 칸과 동일하게 채운다.
    private Border BuildTopicCellWithClock(string topic)
    {
        _clockText = new TextBlock
        {
            FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _dateText = new TextBlock
        {
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xAA, 0xCC)),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0),
        };
        _weatherText = new TextBlock
        {
            FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
        };

        var infoPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        infoPanel.Children.Add(_clockText);
        infoPanel.Children.Add(_dateText);
        infoPanel.Children.Add(_weatherText);
        DockPanel.SetDock(infoPanel, Dock.Top);

        var separator = new Border
        {
            Height = 1, Background = new SolidColorBrush(Color.FromRgb(0x33, 0x2F, 0x2F)),
            Margin = new Thickness(0, 0, 0, 8),
        };
        DockPanel.SetDock(separator, Dock.Top);

        var dock = BuildTopicCellContent(topic);
        dock.Children.Insert(0, separator);
        dock.Children.Insert(0, infoPanel);

        return WrapCell(dock);
    }

    private DockPanel BuildTopicCellContent(string topic)
    {
        var header = new TextBlock
        {
            Text = $"📰 {topic} 뉴스", FontSize = 14, FontWeight = FontWeights.Bold,
            Foreground = Brushes.White, Margin = new Thickness(2, 0, 0, 8),
        };

        var list = new ItemsControl { ItemTemplate = (DataTemplate)Resources["NewsItemTemplate"] };
        _columnLists[topic] = list;

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = list,
        };

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(scroll);

        return dock;
    }

    private static Border WrapCell(UIElement content) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E)),
        CornerRadius = new CornerRadius(10),
        Margin = new Thickness(6),
        Padding = new Thickness(14, 12, 14, 12),
        Child = content,
    };

    private async Task RefreshAllAsync()
    {
        await RefreshWeatherAsync();

        var tasks = _topics.Select(async topic =>
        {
            try
            {
                var items = await _newsService.GetNewsAsync(topic, 10);
                if (_columnLists.TryGetValue(topic, out var list))
                    list.ItemsSource = items;
            }
            catch
            {
                // 조회 실패 시 마지막으로 성공한 목록을 그대로 둔다.
            }
        });
        await Task.WhenAll(tasks);
    }

    private async Task RefreshWeatherAsync()
    {
        try
        {
            var w = await _weatherService.GetWeatherAsync();
            if (_weatherText != null)
                _weatherText.Text = $"{w.Emoji} {w.TemperatureC:0.#}° {w.Description} · {w.City}";
        }
        catch
        {
            // 조회 실패 시 마지막으로 성공한 값을 그대로 둔다.
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        if (_clockText != null) _clockText.Text = now.ToString("HH:mm:ss");
        if (_dateText != null) _dateText.Text = now.ToString("M월 d일 (ddd)", new CultureInfo("ko-KR"));
    }

    private void NewsItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string url } && !string.IsNullOrWhiteSpace(url))
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void CloseButton_Click(object sender, MouseButtonEventArgs e) => Hide();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Hide();
    }
}
