using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace QiuZhenPlanner;

public partial class MainWindow : Window
{
    private AppState _st;
    private PlanData _plan;
    private ProgressStore _progress;

    private int _page = -1;
    private DateTime _viewDate = DateTime.Today;
    private int _selectedWeek;
    private string _phaseFilter = "all";
    private bool _aiBusy;

    private readonly List<(Button Btn, TextBlock Icon, TextBlock Label)> _nav = new();
    private readonly string[] _icons = { "◈", "▤", "◷", "▦", "▥", "☀", "✦", "⚙", "◔" };
    private readonly string[] _names = { "总览", "周计划", "今日", "课表", "书库", "假期", "AI 助手", "配置", "进度" };

    private StackPanel _chatPanel;
    private ScrollViewer _chatScroll;
    private TextBox _chatInput;
    private Button _sendBtn;
    private TextBlock _aiStatus;

    private ProgressBar _todayBar;
    private TextBlock _todayPercent;
    private TextBlock _todayDone;

    public MainWindow()
    {
        InitializeComponent();
        Store.Init();
        UpdateService.CleanupOldVersions();
        _st = Store.LoadState();
        _progress = Store.LoadProgress();
        _plan = Planner.Build(_st);
        _navCollapsed = _st.SidebarCollapsed;

        BuildNav();
        ApplyTheme();
        ApplyNavState();
        RebuildAll();
        ShowPage(0);

        Loaded += async (s, e) =>
        {
            ThemeManager.Apply(this, _st.Theme);
            if (_st.AutoCheckUpdate && !string.IsNullOrWhiteSpace(_st.UpdateOwner) && !string.IsNullOrWhiteSpace(_st.UpdateRepo))
                await CheckForUpdates(false, null);
        };
    }

    private Palette P => ThemeManager.P;

    private void ShowBusy(string text)
    {
        if (_busyOverlay != null)
        {
            if (_busyText != null) _busyText.Text = text;
            return;
        }
        if (Content is not Grid root) return;

        var card = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(24, 20, 24, 20),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE3, 0xE8, 0xF2)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(MakeSpinner(34, 3));
        var label = Txt(text, 12.5, "#4A5470", FontWeights.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 14, 0, 0);
        label.TextAlignment = TextAlignment.Center;
        stack.Children.Add(label);
        card.Child = stack;

        _busyText = label;
        _busyOverlay = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(86, 8, 14, 28)),
            Child = card
        };
        Panel.SetZIndex(_busyOverlay, 100);
        Grid.SetColumn(_busyOverlay, 0);
        Grid.SetColumnSpan(_busyOverlay, Math.Max(1, root.ColumnDefinitions.Count));
        if (root.RowDefinitions.Count > 0)
            Grid.SetRowSpan(_busyOverlay, root.RowDefinitions.Count);
        root.Children.Add(_busyOverlay);
    }

    private System.Windows.Shapes.Ellipse MakeSpinner(double size, double thickness)
    {
        var spinner = new System.Windows.Shapes.Ellipse
        {
            Width = size,
            Height = size,
            Stroke = Accent,
            StrokeThickness = thickness,
            StrokeDashArray = new DoubleCollection { 2, 2 },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform()
        };
        spinner.RenderTransform.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
        return spinner;
    }

    private void SetBusyText(string text)
    {
        if (_busyText != null) _busyText.Text = text;
    }

    private void HideBusy()
    {
        if (_busyOverlay == null) return;
        if (Content is Grid root) root.Children.Remove(_busyOverlay);
        _busyOverlay = null;
        _busyText = null;
    }

    public async void RunBusyTest(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            ShowBusy("正在让 DeepSeek 识图…");
            await Task.Delay(700);
            var bmp = new RenderTargetBitmap(Math.Max(1, (int)ActualWidth), Math.Max(1, (int)ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            bmp.Render(this);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, "busy.png"));
            enc.Save(fs);
            HideBusy();
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); } catch { }
        }
        Application.Current.Shutdown();
    }

    public async void RunAiThinkTest(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            _aiBusy = true;
            ShowPage(6);
            BuildAiPage();
            await Task.Delay(600);
            var bmp = new RenderTargetBitmap(Math.Max(1, (int)ActualWidth), Math.Max(1, (int)ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            bmp.Render(this);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(dir, "aithink.png"));
            enc.Save(fs);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); } catch { }
        }
        Application.Current.Shutdown();
    }

    private void NavCollapse_Click(object sender, RoutedEventArgs e) => SetNavCollapsed(true);

    private void NavExpand_Click(object sender, RoutedEventArgs e) => SetNavCollapsed(false);

    private void SetNavCollapsed(bool collapsed)
    {
        if (_navCollapsed == collapsed) return;
        _navCollapsed = collapsed;
        _st.SidebarCollapsed = collapsed;
        Store.SaveState(_st);
        ApplyNavState();
    }

    private void ApplyNavState()
    {
        NavColumn.Width = _navCollapsed ? new GridLength(0) : new GridLength(238);
        NavBorder.Visibility = _navCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavExpandButton.Visibility = _navCollapsed ? Visibility.Visible : Visibility.Collapsed;

        // 背景图跟着内容区走：收起侧栏时铺满整窗，展开时只覆盖右侧内容区。
        if (_navCollapsed)
        {
            Grid.SetColumn(Backdrop, 0);
            Grid.SetColumnSpan(Backdrop, 2);
        }
        else
        {
            Grid.SetColumn(Backdrop, 1);
            Grid.SetColumnSpan(Backdrop, 1);
        }
    }

    // ───────────────────────── 通用 ─────────────────────────

    private SolidColorBrush C(string hex) => ThemeManager.Brush(hex);
    private SolidColorBrush Accent => ThemeManager.Brush(P.Accent);

    private TextBlock Txt(string text, double size = 12, string color = "#151B2B", FontWeight? weight = null, double lineHeight = 0)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = size,
            Foreground = C(color),
            TextWrapping = TextWrapping.Wrap,
            FontWeight = weight ?? FontWeights.Normal
        };
        if (lineHeight > 0) t.LineHeight = lineHeight;
        return t;
    }

    private static T M<T>(T element, double top, double bottom, double left = 0, double right = 0) where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    private Border Card(UIElement child) => new() { Style = (Style)FindResource("Card"), Child = child };

    private Border Chip(string text, string fg, string bg, double size = 11)
    {
        return new Border
        {
            Background = C(bg),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(10, 3, 10, 3),
            Margin = new Thickness(0, 0, 8, 8),
            Child = Txt(text, size, fg, FontWeights.SemiBold)
        };
    }

    private Grid SectionHeader(string title, string hint = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(Txt(title, 15.5, "#151B2B", FontWeights.SemiBold));
        if (!string.IsNullOrEmpty(hint))
        {
            var h = Txt(hint, 11.5, "#8A91A6");
            Grid.SetColumn(h, 1);
            g.Children.Add(h);
        }
        return g;
    }

    private Grid Bar(double fraction, string color, double height = 8)
    {
        fraction = double.IsNaN(fraction) ? 0 : Math.Clamp(fraction, 0, 1);
        var g = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Center };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(fraction, 0.0001), GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - fraction, 0.0001), GridUnitType.Star) });
        var track = new Border { Background = C("#EDF0F8"), CornerRadius = new CornerRadius(height / 2.0) };
        Grid.SetColumnSpan(track, 2);
        g.Children.Add(track);
        g.Children.Add(new Border { Background = C(color), CornerRadius = new CornerRadius(height / 2.0) });
        return g;
    }

    private string H(double h) => h.ToString("0.#");

    private (double Done, double Total) ProgressSummary()
    {
        double done = 0, total = 0;
        foreach (var d in _plan.Days)
        foreach (var t in d.Tasks)
        {
            total += t.Hours;
            if (IsDone(t.Id)) done += t.Hours;
        }
        return (done, total);
    }

    private bool IsDone(string id) => _progress.Done.TryGetValue(id, out var v) && v;

    private static string WeekdayCn(DateTime d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => "周一",
        DayOfWeek.Tuesday => "周二",
        DayOfWeek.Wednesday => "周三",
        DayOfWeek.Thursday => "周四",
        DayOfWeek.Friday => "周五",
        DayOfWeek.Saturday => "周六",
        _ => "周日"
    };

    private static string ShortName(string name) => name.Length <= 4 ? name : name[..4];

    // ───────────────────────── 导航与框架 ─────────────────────────

    private void BuildNav()
    {
        for (int i = 0; i < _names.Length; i++)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.ColumnDefinitions.Add(new ColumnDefinition());

            var accent = new Border { Width = 3.5, CornerRadius = new CornerRadius(2), Background = Brushes.Transparent, Margin = new Thickness(0, 10, 0, 10) };
            var icon = new TextBlock
            {
                Text = _icons[i],
                FontSize = 15,
                Foreground = C("#8FA0C8"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var label = new TextBlock
            {
                Text = _names[i],
                FontSize = 13.5,
                Foreground = C("#AAB6D6"),
                VerticalAlignment = VerticalAlignment.Center
            };
            g.Children.Add(accent);
            g.Children.Add(icon);
            g.Children.Add(label);
            Grid.SetColumn(icon, 1);
            Grid.SetColumn(label, 2);

            var btn = new Button
            {
                Content = g,
                Style = (Style)FindResource("NavBtn"),
                Tag = i,
                Margin = new Thickness(0, 0, 0, 3),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            btn.Click += (s, e) => ShowPage((int)((Button)s).Tag);
            NavPanel.Children.Add(btn);
            _nav.Add((btn, icon, label));
        }
    }

    private FrameworkElement[] Pages => new FrameworkElement[]
    {
        PageOverview, PageWeeks, PageToday, PageCourses, PageLibrary, PageHoliday, PageAi, PageConfig, PageProgress
    };

    private void ShowPage(int index)
    {
        _page = index;
        var pages = Pages;
        for (int i = 0; i < pages.Length; i++)
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;

        string[] titles = { "总览", "周计划", "今日", "课表", "书库", "假期", "AI 助手", "配置", "进度" };
        string[] subs =
        {
            $"{_st.Plan.Start:yyyy.MM.dd} – {_st.Plan.End:yyyy.MM.dd} · 共 {_plan.Weeks.Count} 周",
            "按周查看课时与内容，点击任意一行查看每日安排",
            "今天的课程、任务与进度（勾选自动保存）",
            "课程表可以图片识别、文字解析，也可以手动增删改",
            "科目与单元决定计划内容；改完后计划自动重排",
            "法定节假日默认缩短时长；也可以逐天自定义是否学习",
            "基于当前计划与书库和 DeepSeek 对话，或让它重新规划",
            "时间、DeepSeek 接口、主题与数据",
            "投入与完成情况"
        };
        PageTitle.Text = titles[index];
        PageSubtitle.Text = subs[index];

        for (int i = 0; i < _nav.Count; i++)
        {
            bool sel = i == index;
            _nav[i].Btn.Background = sel ? C("#22FFFFFF") : Brushes.Transparent;
            _nav[i].Icon.Foreground = sel ? C("#FFFFFF") : C("#8FA0C8");
            _nav[i].Label.Foreground = sel ? Brushes.White : C("#AAB6D6");
            _nav[i].Label.FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
        }

        if (index == 1) BuildWeeksPage();
        if (index == 2) BuildTodayPage();
        if (index == 6) BuildAiPage();

        MainScroll.ScrollToTop();
    }

    private void RebuildAll()
    {
        _plan = Planner.Build(_st);
        TxtPlanInfo.Text = $"每周 {_st.Plan.StudyDaysPerWeek} 天 · 每天 {_st.Plan.DailyHours:0.#} h\n{_st.Library.Count(b => b.Enabled)} 个科目 · {_st.Courses.Count} 门课";
        BuildOverview();
        BuildWeeksPage();
        BuildTodayPage();
        BuildCoursesPage();
        BuildLibraryPage();
        BuildHolidayPage();
        BuildAiPage();
        BuildConfigPage();
        BuildProgressPage();
    }

    private void ApplyTheme()
    {
        ThemeManager.Apply(this, _st.Theme);
        var navBg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1) };
        navBg.GradientStops.Add(new GradientStop(P.Nav1, 0));
        navBg.GradientStops.Add(new GradientStop(P.Nav2, 1));
        NavBorder.Background = navBg;

        string imagePath = ThemeManager.BackgroundImagePath(_st.Theme);
        bool imageMode = imagePath != null;
        Backdrop.Visibility = imageMode || _st.Theme.Acrylic ? Visibility.Visible : Visibility.Collapsed;

        if (imageMode)
        {
            try
            {
                var frame = BitmapFrame.Create(new Uri(imagePath), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(imagePath);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                if (frame.PixelWidth > 2200) bmp.DecodePixelWidth = 2200;
                bmp.EndInit();
                bmp.Freeze();
                BackdropImage.Fill = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(BackdropImage, BitmapScalingMode.LowQuality);
                BackdropImage.Effect = null;
            }
            catch
            {
                BackdropImage.Fill = null;
                imageMode = false;
            }
        }
        else
        {
            BackdropImage.Fill = null;
            BackdropImage.Effect = null;
        }

        byte overlay = imageMode ? (byte)(_st.Theme.Acrylic ? 120 : 160) : (byte)0;
        BackdropOverlay.Fill = new SolidColorBrush(Color.FromArgb(overlay, 255, 255, 255));
    }

    private void SaveAndRefresh(bool rebuild = true)
    {
        _st.Sanitize();
        Store.SaveState(_st);
        if (rebuild)
        {
            RebuildAll();
            ShowPage(_page);
        }
    }

    // ───────────────────────── 总览 ─────────────────────────

    private bool HasBooks => _st.Library.Any(b => b.Enabled && b.Units.Count > 0);

    private void BuildOverview()
    {
        PageOverview.Children.Clear();
        PageOverview.Children.Add(BuildHero());
        if (!HasBooks)
        {
            PageOverview.Children.Add(BuildNoBooksCard());
            return;
        }
        PageOverview.Children.Add(BuildStats());

        var two = new Grid();
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = BuildPhasesCard();
        Grid.SetColumn(left, 0);
        two.Children.Add(left);
        var right = BuildBooksCard();
        Grid.SetColumn(right, 2);
        two.Children.Add(right);
        PageOverview.Children.Add(two);

        PageOverview.Children.Add(BuildMilestoneCard());
        PageOverview.Children.Add(BuildHolidayPreviewCard());
    }

    private Border BuildNoBooksCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(Txt("先添加书目，学习计划才会生成", 18, "#151B2B", FontWeights.SemiBold));
        stack.Children.Add(M(Txt("这个工具由「书库」驱动：书名、章节（单元）和权重决定周计划与每日任务。\n" +
                                  "在「书库」添加第一本书后，计划会自动生成；之后随时可以加新书，或让 AI 重新规划。",
            12.5, "#6B7385", lineHeight: 21), 10, 16));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var add = new Button { Content = "去书库添加第一本书", Style = (Style)FindResource("PrimaryButton") };
        add.Click += (s, e) => ShowPage(4);
        var sample = new Button { Content = "载入求真预科示例书库", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(10, 0, 0, 0) };
        sample.Click += (s, e) => LoadSampleLibrary();
        var ai = new Button { Content = "让 AI 帮我列书", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(10, 0, 0, 0) };
        ai.Click += (s, e) => ShowPage(6);
        buttons.Children.Add(add);
        buttons.Children.Add(sample);
        buttons.Children.Add(ai);
        stack.Children.Add(buttons);

        stack.Children.Add(M(Txt("书库保存在程序目录的「配置」文件夹里（配置\\学习书库.json），可以备份或手动编辑。", 10.5, "#9AA1B4"), 14, 0));
        return Card(stack);
    }

    private void LoadSampleLibrary()    {
        if (_st.Library.Count > 0 &&
            MessageBox.Show(this, "将用求真预科示例书库替换当前书库，继续？", "载入示例",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _st.Library = Defaults.Library();
        SaveAndRefresh();
        MessageBox.Show(this, "已载入示例书库，学习计划已生成。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task ImportPdfs()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "PDF 文件|*.pdf",
            Multiselect = true,
            Title = "选择教材或讲义 PDF（可多选）"
        };
        if (dlg.ShowDialog(this) != true) return;

        ShowBusy($"正在读取 {dlg.FileNames.Length} 个 PDF…");
        try
        {
            var digests = await Task.Run(() =>
            {
                var list = new List<PdfDigest>();
                foreach (var file in dlg.FileNames)
                {
                    try
                    {
                        list.Add(PdfService.Extract(file));
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException($"{Path.GetFileName(file)}：{ex.Message}", ex);
                    }
                }
                return list;
            });
            HideBusy();
            if (digests.Count == 0) return;

            if (!_st.DeepSeek.IsConfigured)
            {
                if (MessageBox.Show(this, "还没有配置 DeepSeek Key。要按 PDF 目录/页数直接生成书库吗？（不调用 AI）",
                        "未配置 DeepSeek", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    ApplyLocalPdfBooks(digests);
                return;
            }

            try
            {
                ShowBusy("正在让 DeepSeek 拆书…");
                var client = new DeepSeekClient();
                string content = await client.ChatAsync(_st.DeepSeek, AiService.SystemPrompt(_st, includePdf: false), _st.Chat,
                    AiService.BooksFromPdfPrompt(_st, digests), jsonMode: true);
                HideBusy();

                var dto = JsonSerializer.Deserialize<AiBooksEnvelope>(DeepSeekClient.ExtractJson(content),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                var books = dto?.books?.Where(b => !string.IsNullOrWhiteSpace(b.name) && b.units != null && b.units.Count > 0).ToList();
                if (books == null || books.Count == 0)
                    throw new InvalidOperationException("DeepSeek 没有返回可用书目。");

                if (Dialogs.ConfirmBooks(this, dto.summary, books))
                    ApplyPdfBooks(books, digests);
            }
            catch (Exception ex)
            {
                HideBusy();
                if (MessageBox.Show(this, "DeepSeek 处理失败：" + ex.Message + "\n\n改用 PDF 目录本地生成书库？",
                        "PDF 生成书库", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    ApplyLocalPdfBooks(digests);
            }
        }
        catch (Exception ex)
        {
            HideBusy();
            MessageBox.Show(this, "读取 PDF 失败：" + ex.Message, "PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            HideBusy();
            Mouse.OverrideCursor = null;
        }
    }

    private void ApplyPdfBooks(List<AiBookDto> dtos, List<PdfDigest> digests)
    {
        int added = 0, updated = 0;
        foreach (var dto in dtos)
        {
            var units = dto.units
                .Where(u => !string.IsNullOrWhiteSpace(u.title))
                .Select(u => new BookUnit
                {
                    Title = u.title.Trim(),
                    Detail = u.detail ?? "",
                    Phase = u.phase is int ph ? Math.Clamp(ph, 0, 2) : -1
                }).ToList();
            if (units.Count == 0) continue;

            string source = dto.source;
            var digest = digests.FirstOrDefault(d => d.FileName == source)
                         ?? digests.FirstOrDefault(d => d.DisplayName == dto.name)
                         ?? digests.FirstOrDefault(d => Path.GetFileNameWithoutExtension(d.FileName) == dto.name);
            if (string.IsNullOrWhiteSpace(source) && digest != null) source = digest.FileName;
            string pdfPath = digest?.Path ?? "";
            string color = string.IsNullOrWhiteSpace(dto.color) || !dto.color.StartsWith("#") ? "#3557D6" : dto.color;

            var existing = _st.Library.FirstOrDefault(b => b.Name.Trim() == dto.name.Trim());
            if (existing != null)
            {
                existing.Units = units;
                if (dto.weight.HasValue) existing.Weight = Math.Clamp(dto.weight.Value, 0, 1);
                if (!string.IsNullOrEmpty(source)) existing.SourcePdf = source;
                if (!string.IsNullOrEmpty(pdfPath)) existing.PdfPath = pdfPath;
                updated++;
            }
            else
            {
                _st.Library.Add(new BookSubject
                {
                    Id = Guid.NewGuid().ToString("N")[..8],
                    Name = dto.name.Trim(),
                    Color = color,
                    Weight = dto.weight ?? 0.3,
                    Enabled = true,
                    SourcePdf = source,
                    PdfPath = pdfPath,
                    Units = units
                });
                added++;
            }
        }

        SaveAndRefresh();
        MessageBox.Show(this, $"书库已更新：新增 {added} 本，更新 {updated} 本；学习计划已按新书库生成。",
            "完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ApplyLocalPdfBooks(List<PdfDigest> digests)
    {
        var books = PdfService.LocalFallback(digests);
        if (books.Count == 0)
        {
            MessageBox.Show(this, "这些 PDF 没有解析出可用的目录或页数。", "PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int added = 0, updated = 0;
        foreach (var book in books)
        {
            var existing = _st.Library.FirstOrDefault(b => b.Name.Trim() == book.Name.Trim());
            if (existing != null)
            {
                existing.Units = book.Units;
                existing.Weight = book.Weight;
                existing.SourcePdf = book.SourcePdf;
                existing.PdfPath = book.PdfPath;
                updated++;
            }
            else
            {
                _st.Library.Add(book);
                added++;
            }
        }

        SaveAndRefresh();
        MessageBox.Show(this, $"已按 PDF 目录本地生成书库：新增 {added} 本，更新 {updated} 本。可以再让 AI 调整单元与权重。",
            "完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private Border BuildHero()
    {
        var hero = new Border
        {
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(30, 26, 30, 26),
            Margin = new Thickness(0, 0, 0, 18)
        };
        var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        bg.GradientStops.Add(new GradientStop(P.Hero1, 0));
        bg.GradientStops.Add(new GradientStop(P.Hero2, 1));
        hero.Background = bg;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        left.Children.Add(Txt("STUDY ASSISTANT · 书库驱动 · AI 辅助", 10.5, "#C6CDEB", FontWeights.SemiBold));
        left.Children.Add(M(Txt(_st.Goal, 28, "#FFFFFF", FontWeights.Bold, 36), 10, 8));
        left.Children.Add(Txt($"{_st.Plan.Start:yyyy.MM.dd} – {_st.Plan.End:yyyy.MM.dd}   ·   {_st.Plan.Phase1Name} / {_st.Plan.Phase2Name} / {_st.Plan.Phase3Name}", 12, "#D5DBF5"));

        var chips = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        chips.Children.Add(Chip($"每周 {_st.Plan.StudyDaysPerWeek} 天", "#EDF0FF", "#26FFFFFF"));
        chips.Children.Add(Chip($"每天 {_st.Plan.DailyHours:0.#} h", "#EDF0FF", "#26FFFFFF"));
        chips.Children.Add(Chip($"节假日 {_st.Plan.HolidayHours:0.#} h", "#EDF0FF", "#26FFFFFF"));
        chips.Children.Add(Chip($"{_st.Library.Count(b => b.Enabled)} 个科目", "#EDF0FF", "#26FFFFFF"));
        if (_st.Courses.Count > 0) chips.Children.Add(Chip($"{_st.Courses.Count} 门课", "#EDF0FF", "#26FFFFFF"));
        left.Children.Add(chips);

        int days = (int)(_st.Plan.End.Date - DateTime.Today).TotalDays;
        var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
        right.Children.Add(new TextBlock
        {
            Text = days >= 0 ? days.ToString() : "已结束",
            FontSize = 44,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Right
        });
        right.Children.Add(new TextBlock
        {
            Text = days >= 0 ? "距计划结束（天）" : "计划已结束",
            FontSize = 11,
            Foreground = C("#C9D2F2"),
            HorizontalAlignment = HorizontalAlignment.Right
        });

        double elapsed = Math.Clamp((DateTime.Today - _st.Plan.Start).TotalDays / Math.Max(1, (_st.Plan.End - _st.Plan.Start).TotalDays), 0, 1);
        right.Children.Add(new ProgressBar
        {
            Style = (Style)FindResource("SlimBar"),
            Minimum = 0,
            Maximum = 100,
            Value = elapsed * 100,
            Width = 170,
            Margin = new Thickness(0, 16, 0, 4),
            Background = C("#33FFFFFF"),
            Foreground = C("#8FB0FF")
        });
        right.Children.Add(new TextBlock
        {
            Text = $"计划进度 {elapsed * 100:0}%",
            FontSize = 10.5,
            Foreground = C("#AEB9E0"),
            HorizontalAlignment = HorizontalAlignment.Right
        });

        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        hero.Child = grid;
        return hero;
    }

    private Grid BuildStats()
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        for (int i = 0; i < 4; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (i < 3) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        }

        var (done, total) = ProgressSummary();
        double pct = total > 0 ? done / total * 100 : 0;
        var cw = _plan.CurrentWeek ?? _plan.Weeks.FirstOrDefault();
        var items = new (string Label, string Value, string Sub)[]
        {
            ("计划周数", $"{_plan.Weeks.Count} 周", $"至 {_st.Plan.End:yyyy.MM.dd}"),
            ("总学时", $"{_plan.GrandTotalHours:0} h", $"周均 {(_plan.Weeks.Count > 0 ? _plan.GrandTotalHours / _plan.Weeks.Count : 0):0.#} h"),
            ("节假日", $"{_plan.HolidayDays} 天", $"默认 {_st.Plan.HolidayHours:0.#} h/天"),
            ("任务完成", $"{pct:0}%", $"已投入 {done:0.#} / {total:0} h")
        };

        for (int i = 0; i < items.Length; i++)
        {
            var stack = new StackPanel();
            stack.Children.Add(Txt(items[i].Label, 11.5, "#8A91A6"));
            stack.Children.Add(M(Txt(items[i].Value, 23, "#151B2B", FontWeights.SemiBold), 6, 0));
            stack.Children.Add(M(Txt(items[i].Sub, 10.5, "#9AA1B4"), 4, 0));
            var card = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(18), Margin = new Thickness(0), Child = stack };
            Grid.SetColumn(card, i * 2);
            grid.Children.Add(card);
        }
        return grid;
    }

    private Border BuildPhasesCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(M(SectionHeader("阶段安排", "在「配置」里改阶段名与目标"), 0, 14));

        foreach (var ph in _plan.Phases)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new Border { Width = 5, CornerRadius = new CornerRadius(3), Background = C(ph.Color) });

            var content = new StackPanel();
            var titleLine = new TextBlock { TextWrapping = TextWrapping.Wrap };
            titleLine.Inlines.Add(new System.Windows.Documents.Run($"{ph.Name}  ") { FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = C("#151B2B") });
            titleLine.Inlines.Add(new System.Windows.Documents.Run($"{ph.Start:MM.dd} – {ph.End:MM.dd}") { FontSize = 11.5, Foreground = C("#8A91A6") });
            content.Children.Add(titleLine);
            content.Children.Add(M(Txt(ph.Focus, 11.5, "#6B7385", lineHeight: 18), 6, 8));

            double frac = ph.End > ph.Start ? Math.Clamp((DateTime.Today - ph.Start).TotalDays / (ph.End - ph.Start).TotalDays, 0, 1) : 0;
            content.Children.Add(Bar(frac, ph.Color, 5));

            Grid.SetColumn(content, 2);
            row.Children.Add(content);
            var badge = Txt($"{ph.Weeks} 周", 11, ph.Color, FontWeights.SemiBold);
            badge.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(badge, 3);
            row.Children.Add(badge);

            stack.Children.Add(row);
        }

        return Card(stack);
    }

    private Border BuildBooksCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(M(SectionHeader("科目投入", "当前每周"), 0, 14));

        var week = _plan.CurrentWeek ?? _plan.Weeks.FirstOrDefault();
        double max = 0.1;
        foreach (var b in _st.Library.Where(b => b.Enabled))
            max = Math.Max(max, week?.Hours.GetValueOrDefault(b.Id) ?? 0);

        foreach (var b in _st.Library.Where(b => b.Enabled))
        {
            double hours = week?.Hours.GetValueOrDefault(b.Id) ?? 0;
            var row = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });

            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = C(b.Color), VerticalAlignment = VerticalAlignment.Center });
            name.Children.Add(M(Txt(b.Name, 12, "#4A5470"), 0, 0, 8, 0));
            row.Children.Add(name);

            var bar = Bar(hours / max, b.Color, 8);
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);

            var h = Txt($"{H(hours)} h", 12, "#4A5470", FontWeights.SemiBold);
            h.HorizontalAlignment = HorizontalAlignment.Right;
            h.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(h, 2);
            row.Children.Add(h);
            stack.Children.Add(row);
        }

        stack.Children.Add(M(Txt("权重在「书库」里修改，程序自动归一化。", 10.5, "#9AA1B4"), 4, 0));
        return Card(stack);
    }

    private Border BuildMilestoneCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(M(SectionHeader("关键节点", "按时间先后"), 0, 6));

        foreach (var m in _plan.Milestones.Take(8))
        {
            bool past = m.Date.Date < DateTime.Today;
            var row = new Grid { Margin = new Thickness(0, 10, 0, 0), Opacity = past ? 0.55 : 1.0 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            row.Children.Add(Txt($"{m.Date:MM.dd} {WeekdayCn(m.Date)}", 11.5, "#8A91A6"));
            var title = Txt(m.Title, 12.5, "#151B2B", FontWeights.SemiBold);
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            var detail = Txt(m.Detail, 11.5, "#8A91A6");
            Grid.SetColumn(detail, 2);
            row.Children.Add(detail);
            stack.Children.Add(row);
        }
        return Card(stack);
    }

    private Border BuildHolidayPreviewCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(M(SectionHeader("接下来", "节假日与调休"), 0, 8));

        var upcoming = _st.Holidays.Where(h => h.End >= DateTime.Today).OrderBy(h => h.Start).Take(4).ToList();
        if (upcoming.Count == 0)
        {
            stack.Children.Add(Txt("没有即将到来的节假日。", 12, "#8A91A6"));
        }
        else
        {
            foreach (var h in upcoming)
            {
                var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
                row.ColumnDefinitions.Add(new ColumnDefinition());

                row.Children.Add(Txt($"{h.Start:MM.dd} – {h.End:MM.dd}", 11.5, "#8A91A6"));
                var badge = Chip(h.Makeup ? "调休上班" : h.Name, h.Makeup ? "#B45309" : P.Accent.ToString(), h.Makeup ? "#FFF4E5" : "#EEF3FF");
                Grid.SetColumn(badge, 1);
                row.Children.Add(badge);
                var note = Txt(h.Makeup ? "按正常学习日" : $"默认 {_st.Plan.HolidayHours:0.#} h/天", 11.5, "#8A91A6");
                Grid.SetColumn(note, 2);
                row.Children.Add(note);
                stack.Children.Add(row);
            }
        }

        return Card(stack);
    }

    // ───────────────────────── 周计划 ─────────────────────────

    private StackPanel _weekRows;

    private static double BookColWidth(int count) => count <= 4 ? 56 : count <= 6 ? 48 : 42;

    private void BuildWeeksPage()
    {
        WeekTableHost.Children.Clear();
        _selectedWeek = 0;
        if (!HasBooks)
        {
            WeekTableHost.Children.Add(BuildNoBooksCard());
            return;
        }

        var toolbar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.Children.Add(Txt("周次明细", 14, "#151B2B", FontWeights.SemiBold));

        var filter = new ComboBox { Width = 122, VerticalAlignment = VerticalAlignment.Center };
        filter.Items.Add("全部阶段");
        filter.Items.Add(_st.Plan.Phase1Name);
        filter.Items.Add(_st.Plan.Phase2Name);
        filter.Items.Add(_st.Plan.Phase3Name);
        filter.SelectedIndex = _phaseFilter switch { "p0" => 1, "p1" => 2, "p2" => 3, _ => 0 };
        filter.SelectionChanged += (s, e) =>
        {
            _phaseFilter = ((ComboBox)s).SelectedIndex switch { 1 => "p0", 2 => "p1", 3 => "p2", _ => "all" };
            BuildWeekRows();
        };

        var csv = new Button { Content = "导出 CSV", Style = (Style)FindResource("GhostButton"), VerticalAlignment = VerticalAlignment.Center };
        csv.Click += (s, e) => ExportCsv();
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        tools.Children.Add(filter);
        tools.Children.Add(M(csv, 0, 0, 8, 0));
        Grid.SetColumn(tools, 1);
        toolbar.Children.Add(tools);
        WeekTableHost.Children.Add(toolbar);

        var stack = new StackPanel();
        stack.Children.Add(BuildWeekTableHeader());
        stack.Children.Add(new Border { Height = 1, Background = C("#EEF1F8"), Margin = new Thickness(0, 4, 0, 2) });
        _weekRows = new StackPanel();
        stack.Children.Add(_weekRows);

        var card = Card(stack);
        card.Padding = new Thickness(14, 10, 14, 6);
        var scroll = new ScrollViewer
        {
            Content = card,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        WeekTableHost.Children.Add(scroll);

        var initial = _plan.CurrentWeek ?? _plan.Weeks.FirstOrDefault();
        _selectedWeek = initial?.Index ?? 0;
        BuildWeekRows();
        if (initial != null) ShowWeekDetail(initial);
    }

    private void AddWeekColumns(Grid g, int bookCount)
    {
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
        for (int i = 0; i < bookCount; i++)
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BookColWidth(bookCount)) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    }

    private Grid BuildWeekTableHeader()
    {
        var books = _st.Library.Where(b => b.Enabled).ToList();
        var header = new Grid { Height = 30 };
        AddWeekColumns(header, books.Count);
        var labels = new List<string> { "周次", "日期", "阶段" };
        labels.AddRange(books.Select(b => ShortName(b.Name)));
        labels.Add("合计");
        labels.Add("本周重点");
        for (int i = 0; i < labels.Count; i++)
        {
            var t = Txt(labels[i], 10.5, "#8A91A6", FontWeights.SemiBold);
            if (i >= 3 && i < labels.Count - 1) t.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(t, i);
            header.Children.Add(t);
        }
        return header;
    }

    private void BuildWeekRows()
    {
        if (_weekRows == null) return;
        _weekRows.Children.Clear();

        var weeks = _phaseFilter == "all"
            ? _plan.Weeks
            : _plan.Weeks.Where(w => w.Phase.Index == (_phaseFilter[1] - '0')).ToList();

        foreach (var week in weeks)
            _weekRows.Children.Add(BuildWeekRow(week));
    }

    private Border BuildWeekRow(WeekPlan week)
    {
        bool current = DateTime.Today >= week.Start && DateTime.Today <= week.End;
        bool selected = week.Index == _selectedWeek;
        var books = _st.Library.Where(b => b.Enabled).ToList();

        var row = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(0, 1, 0, 1),
            Background = selected ? C("#EEF3FF") : current ? C("#F7FAFF") : Brushes.Transparent,
            Cursor = Cursors.Hand
        };

        var g = new Grid { Height = 38 };
        AddWeekColumns(g, books.Count);

        var num = Txt(week.Index.ToString(), 12, selected ? P.Accent.ToString() : "#4A5470", FontWeights.SemiBold);
        num.HorizontalAlignment = HorizontalAlignment.Center;
        num.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(num);

        var date = Txt($"{week.Start:MM.dd} – {week.End:MM.dd}", 11, "#6B7385");
        date.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(date, 1);
        g.Children.Add(date);

        bool hasHoliday = _st.Holidays.Any(h => !h.Makeup && h.Start <= week.End && h.End >= week.Start);
        var phase = new Border
        {
            Background = C("#F2F5FF"),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(7, 2, 7, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Txt(week.Phase.Name + (hasHoliday ? " · 假" : ""), 10, hasHoliday ? "#B45309" : week.Phase.Color, FontWeights.SemiBold)
        };
        Grid.SetColumn(phase, 2);
        g.Children.Add(phase);

        for (int i = 0; i < books.Count; i++)
        {
            double h = week.Hours.GetValueOrDefault(books[i].Id);
            var t = Txt(h > 0 ? H(h) : "–", 11, h > 0 ? "#4A5470" : "#C3C9D8");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(t, 3 + i);
            g.Children.Add(t);
        }

        var total = Txt(H(week.TotalHours), 11.5, "#151B2B", FontWeights.SemiBold);
        total.HorizontalAlignment = HorizontalAlignment.Center;
        total.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(total, 3 + books.Count);
        g.Children.Add(total);

        var focus = Txt(week.PrimaryUnit.Values.FirstOrDefault()?.Title ?? "", 10.5, "#8A91A6");
        focus.VerticalAlignment = VerticalAlignment.Center;
        focus.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(focus, 4 + books.Count);
        g.Children.Add(focus);

        row.Child = g;
        row.MouseEnter += (s, e) => { if (week.Index != _selectedWeek) row.Background = C("#F6F8FE"); };
        row.MouseLeave += (s, e) => { if (week.Index != _selectedWeek) row.Background = current ? C("#F7FAFF") : Brushes.Transparent; };
        row.MouseLeftButtonUp += (s, e) =>
        {
            _selectedWeek = week.Index;
            BuildWeekRows();
            ShowWeekDetail(week);
        };
        return row;
    }

    private void ShowWeekDetail(WeekPlan week)
    {
        WeekDetailHost.Children.Clear();

        var head = new StackPanel();
        head.Children.Add(Chip(week.Phase.Name, week.Phase.Color, "#F2F5FF"));
        head.Children.Add(M(Txt($"第 {week.Index} 周", 20, "#151B2B", FontWeights.Bold), 6, 4));
        head.Children.Add(Txt($"{week.Start:yyyy.MM.dd} – {week.End:yyyy.MM.dd} · {H(week.TotalHours)} 学时", 11.5, "#8A91A6"));
        WeekDetailHost.Children.Add(head);
        WeekDetailHost.Children.Add(new Border { Height = 1, Background = C("#EEF1F8"), Margin = new Thickness(0, 14, 0, 12) });

        foreach (var b in _st.Library.Where(b => b.Enabled))
        {
            double h = week.Hours.GetValueOrDefault(b.Id);
            if (h <= 0) continue;
            if (!week.PrimaryUnit.TryGetValue(b.Id, out var unit) || unit == null) continue;

            var block = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(new Border { Width = 4, Height = 14, CornerRadius = new CornerRadius(2), Background = C(b.Color), VerticalAlignment = VerticalAlignment.Center });
            var name = Txt(b.Name, 11.5, "#6B7385");
            name.Margin = new Thickness(8, 0, 8, 0);
            line.Children.Add(name);
            line.Children.Add(Txt($"{H(h)} h", 10.5, "#9AA1B4"));
            block.Children.Add(line);
            block.Children.Add(M(Txt(unit.Title, 12.5, "#151B2B", FontWeights.SemiBold), 4, 2));
            block.Children.Add(Txt(unit.Detail, 10.5, "#8A91A6", lineHeight: 16));
            WeekDetailHost.Children.Add(block);
        }

        WeekDetailHost.Children.Add(new Border { Height = 1, Background = C("#EEF1F8"), Margin = new Thickness(0, 2, 0, 12) });
        WeekDetailHost.Children.Add(M(Txt("本周每日安排", 12.5, "#151B2B", FontWeights.SemiBold), 0, 8));

        for (int i = 0; i < 7; i++)
        {
            var date = week.Start.AddDays(i);
            if (date < _st.Plan.Start || date > _st.Plan.End) continue;
            var info = Planner.DayInfo(_st, date);
            if (info.Hours <= 0 && info.Holiday == null) continue;

            var row = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            row.Children.Add(Txt(WeekdayCn(date), 11, "#4A5470", FontWeights.SemiBold));
            var dt = Txt(date.ToString("MM/dd"), 10.5, "#9AA1B4");
            Grid.SetColumn(dt, 1);
            row.Children.Add(dt);

            string desc;
            if (info.Hours <= 0)
                desc = info.Holiday != null ? $"休息 · {info.Holiday.Name}" : "休息";
            else
            {
                var parts = new List<string>();
                foreach (var b in _st.Library.Where(b => b.Enabled))
                {
                    double h = week.Hours.GetValueOrDefault(b.Id);
                    if (h <= 0) continue;
                    parts.Add($"{b.Name} {H(h * info.Hours / Math.Max(0.1, week.DayHours.Values.Sum()))}");
                }
                desc = $"{H(info.Hours)} h  " + string.Join(" · ", parts);
            }
            if (info.Holiday != null) desc = $"[{info.Holiday.Name}] " + desc;
            var line = Txt(desc, 10.5, info.Holiday != null ? "#B45309" : "#6B7385", lineHeight: 16);
            Grid.SetColumn(line, 2);
            row.Children.Add(line);
            WeekDetailHost.Children.Add(row);
        }

        if (week.Milestones.Count > 0)
        {
            WeekDetailHost.Children.Add(new Border
            {
                Background = C("#FFF8EC"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 10, 0, 0),
                Child = Txt("★ " + string.Join(" · ", week.Milestones.Select(m => m.Title)), 11, "#B45309")
            });
        }
    }

    // ───────────────────────── 今日 ─────────────────────────

    private void BuildTodayPage()
    {
        PageToday.Children.Clear();
        if (!HasBooks)
        {
            PageToday.Children.Add(BuildNoBooksCard());
            return;
        }
        var date = _viewDate.Date;
        var day = _plan.Days.FirstOrDefault(d => d.Date == date);
        var week = _plan.Weeks.FirstOrDefault(w => date >= w.Start && date <= w.End);
        var info = Planner.DayInfo(_st, date);
        bool inPlan = date >= _st.Plan.Start && date <= _st.Plan.End;

        var head = Card(new StackPanel());
        var headGrid = new Grid();
        headGrid.ColumnDefinitions.Add(new ColumnDefinition());
        headGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel();
        titleStack.Children.Add(Txt($"{date:yyyy年M月d日}  {WeekdayCn(date)}", 24, "#151B2B", FontWeights.Bold));
        string subtitle = week != null ? $"{week.Phase.Name} · 第 {week.Index} 周" : (inPlan ? "计划范围外" : "不在计划范围内");
        titleStack.Children.Add(Txt(subtitle, 11.5, "#8A91A6"));

        var badges = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (info.Holiday != null) badges.Children.Add(Chip(info.Holiday.Name, "#B45309", "#FFF4E5"));
        if (info.Makeup) badges.Children.Add(Chip("调休上班", "#B45309", "#FFF4E5"));
        string key = date.ToString("yyyy-MM-dd");
        if (_st.DayOverrides.ContainsKey(key)) badges.Children.Add(Chip("已自定义这一天", P.Accent.ToString(), "#EEF3FF"));
        if (info.Hours <= 0 && inPlan) badges.Children.Add(Chip("休息日", "#6B7385", "#F1F3F9"));
        if (badges.Children.Count > 0) titleStack.Children.Add(badges);
        headGrid.Children.Add(titleStack);

        var nav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var prev = new Button { Content = "‹ 前一天", Style = (Style)FindResource("GhostButton") };
        prev.Click += (s, e) => { _viewDate = date.AddDays(-1); BuildTodayPage(); };
        var today = new Button { Content = "今天", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 8, 0) };
        today.Click += (s, e) => { _viewDate = DateTime.Today; BuildTodayPage(); };
        var next = new Button { Content = "后一天 ›", Style = (Style)FindResource("GhostButton") };
        next.Click += (s, e) => { _viewDate = date.AddDays(1); BuildTodayPage(); };
        var edit = new Button { Content = "调整这一天", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        edit.Click += (s, e) => EditDayOverride(date);
        nav.Children.Add(prev);
        nav.Children.Add(today);
        nav.Children.Add(next);
        nav.Children.Add(edit);
        Grid.SetColumn(nav, 1);
        headGrid.Children.Add(nav);
        ((StackPanel)head.Child).Children.Add(headGrid);
        PageToday.Children.Add(head);

        // 当天课程
        var courses = _st.Courses.Where(c => c.Day == Planner.DayIndex(date)).OrderBy(c => c.Start).ToList();
        if (courses.Count > 0)
        {
            var cs = new StackPanel();
            cs.Children.Add(M(SectionHeader("今天的课", $"{courses.Count} 门"), 0, 8));
            foreach (var c in courses)
            {
                var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.Children.Add(Txt($"{c.Start:hh\\:mm} – {c.End:hh\\:mm}", 11.5, P.Accent.ToString(), FontWeights.SemiBold));
                var nm = Txt(c.Name, 12.5, "#151B2B", FontWeights.SemiBold);
                Grid.SetColumn(nm, 1);
                row.Children.Add(nm);
                var rm = Txt(string.IsNullOrEmpty(c.Room) ? "" : c.Room, 11, "#8A91A6");
                Grid.SetColumn(rm, 2);
                row.Children.Add(rm);
                cs.Children.Add(row);
            }
            PageToday.Children.Add(Card(cs));
        }

        if (day == null || day.Tasks.Count == 0)
        {
            var rest = new StackPanel { Margin = new Thickness(0, 20, 0, 20) };
            string reason;
            if (!inPlan) reason = $"这一天在计划区间（{_st.Plan.Start:yyyy.MM.dd} – {_st.Plan.End:yyyy.MM.dd}）之外。";
            else if (info.Holiday != null) reason = $"{info.Holiday.Name}：默认不安排学习（可在「配置」里把节假日时长改为大于 0）。";
            else if (info.Hours <= 0) reason = "休息日：补觉、散步、整理本周错题。";
            else reason = "今天没有任务。";
            rest.Children.Add(Txt("今天不安排学习", 17, "#4A5470", FontWeights.SemiBold));
            rest.Children.Add(M(Txt(reason, 12, "#8A91A6"), 8, 0));
            PageToday.Children.Add(Card(rest));
            return;
        }

        var stack = new StackPanel();
        var titleRow = new Grid();
        titleRow.ColumnDefinitions.Add(new ColumnDefinition());
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleRow.Children.Add(Txt("今日任务", 15.5, "#151B2B", FontWeights.SemiBold));
        _todayDone = Txt("", 11.5, "#8A91A6");
        _todayDone.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_todayDone, 1);
        titleRow.Children.Add(_todayDone);
        stack.Children.Add(titleRow);

        _todayBar = new ProgressBar { Style = (Style)FindResource("SlimBar"), Height = 6, Margin = new Thickness(0, 12, 0, 2), Minimum = 0, Maximum = 100 };
        stack.Children.Add(_todayBar);
        _todayPercent = Txt("", 10.5, "#9AA1B4");
        stack.Children.Add(_todayPercent);

        foreach (var task in day.Tasks)
        {
            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });

            var check = new CheckBox { Style = (Style)FindResource("TaskCheck"), IsChecked = IsDone(task.Id), Tag = task, VerticalAlignment = VerticalAlignment.Top };
            check.Checked += TaskToggle;
            check.Unchecked += TaskToggle;
            row.Children.Add(check);
            var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = C(task.Color), Margin = new Thickness(0, 2, 0, 2) };
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);

            var text = new StackPanel();
            text.Children.Add(Txt(task.Title, 13, "#151B2B", FontWeights.SemiBold, 19));
            text.Children.Add(Txt($"{task.BookName} · {task.Detail}", 11, "#8A91A6", null, 17));
            Grid.SetColumn(text, 2);
            row.Children.Add(text);

            var hours = Txt($"{H(task.Hours)} h", 13, "#4A5470", FontWeights.SemiBold);
            hours.HorizontalAlignment = HorizontalAlignment.Right;
            hours.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(hours, 3);
            row.Children.Add(hours);
            stack.Children.Add(row);
        }

        stack.Children.Add(M(Txt("勾选即保存进度；需要调整今天的学习量就点右上角「调整这一天」。", 10.5, "#9AA1B4"), 18, 0));
        PageToday.Children.Add(Card(stack));
        UpdateTodaySummary();
    }

    private void TaskToggle(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox cb || cb.Tag is not DayTask task) return;
        if (cb.IsChecked == true) _progress.Done[task.Id] = true;
        else _progress.Done.Remove(task.Id);
        Store.SaveProgress(_progress);
        UpdateTodaySummary();
    }

    private void UpdateTodaySummary()
    {
        if (_todayBar == null) return;
        var day = _plan.Days.FirstOrDefault(d => d.Date == _viewDate.Date);
        if (day == null) return;
        double done = day.Tasks.Where(t => IsDone(t.Id)).Sum(t => t.Hours);
        double total = day.TotalHours;
        _todayBar.Value = total > 0 ? done / total * 100 : 0;
        _todayPercent.Text = $"完成 {done:0.#} / {total:0.#} 小时";
        _todayDone.Text = $"{day.Tasks.Count(t => IsDone(t.Id))} / {day.Tasks.Count} 项";
    }

    private void EditDayOverride(DateTime date)
    {
        string key = date.ToString("yyyy-MM-dd");
        _st.DayOverrides.TryGetValue(key, out var existing);
        var (ok, remove, value) = Dialogs.EditDay(this, date, existing);
        if (ok)
        {
            _st.DayOverrides[key] = value;
            SaveAndRefresh();
        }
        else if (remove && existing != null)
        {
            _st.DayOverrides.Remove(key);
            SaveAndRefresh();
        }
    }

    // ───────────────────────── 课表 ─────────────────────────

    private void BuildCoursesPage()
    {
        PageCourses.Children.Clear();

        var toolbar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.Children.Add(Txt("每周课程", 15.5, "#151B2B", FontWeights.SemiBold));

        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        var add = new Button { Content = "+ 添加课程", Style = (Style)FindResource("PrimaryButton") };
        add.Click += (s, e) => AddCourse();
        var importImg = new Button { Content = "图片导入", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        importImg.Click += (s, e) => ImportImage();
        var importTxt = new Button { Content = "文字导入", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        importTxt.Click += (s, e) => ImportText();
        var clear = new Button { Content = "清空", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        clear.Click += (s, e) =>
        {
            if (MessageBox.Show(this, "清空全部课程？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _st.Courses.Clear();
            SaveAndRefresh();
        };
        tools.Children.Add(add);
        tools.Children.Add(importImg);
        tools.Children.Add(importTxt);
        tools.Children.Add(clear);
        Grid.SetColumn(tools, 1);
        toolbar.Children.Add(tools);
        PageCourses.Children.Add(toolbar);

        var grid = new Grid();
        for (int d = 0; d < 7; d++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (d < 6) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        }

        string[] days = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
        for (int d = 0; d < 7; d++)
        {
            var col = new StackPanel();
            col.Children.Add(M(Txt(days[d], 12.5, "#4A5470", FontWeights.SemiBold), 0, 8));

            var list = _st.Courses.Where(c => c.Day == d).OrderBy(c => c.Start).ToList();
            if (list.Count == 0)
            {
                col.Children.Add(new Border
                {
                    Height = 92,
                    CornerRadius = new CornerRadius(12),
                    Background = C("#F7F9FE"),
                    Child = new TextBlock
                    {
                        Text = "—",
                        Foreground = C("#C3C9D8"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                });
            }
            else
            {
                foreach (var c in list)
                {
                    var card = new Border
                    {
                        Background = C("#F8FAFF"),
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(10),
                        Margin = new Thickness(0, 0, 0, 8),
                        Cursor = Cursors.Hand,
                        Tag = c
                    };
                    var stack = new StackPanel();
                    stack.Children.Add(Txt($"{c.Start:hh\\:mm}–{c.End:hh\\:mm}", 10, P.Accent.ToString(), FontWeights.SemiBold));
                    stack.Children.Add(M(Txt(c.Name, 12, "#151B2B", FontWeights.SemiBold), 3, 0));
                    if (!string.IsNullOrEmpty(c.Room)) stack.Children.Add(M(Txt(c.Room, 10, "#8A91A6"), 2, 0));
                    card.Child = stack;

                    var menu = new ContextMenu();
                    var del = new MenuItem { Header = "删除课程" };
                    del.Click += (s, e) =>
                    {
                        _st.Courses.RemoveAll(x => x.Id == c.Id);
                        SaveAndRefresh();
                    };
                    menu.Items.Add(del);
                    card.ContextMenu = menu;

                    card.MouseLeftButtonUp += (s, e) =>
                    {
                        var edited = Dialogs.EditCourse(this, c);
                        if (edited == null) return;
                        int idx = _st.Courses.FindIndex(x => x.Id == c.Id);
                        if (idx >= 0) _st.Courses[idx] = edited;
                        SaveAndRefresh();
                    };
                    col.Children.Add(card);
                }
            }

            Grid.SetColumn(col, d * 2);
            grid.Children.Add(col);
        }

        PageCourses.Children.Add(Card(grid));
        var note = new StackPanel();
        note.Children.Add(SectionHeader("导入说明"));
        note.Children.Add(M(Txt("· 图片导入会把截图直接发给 DeepSeek 识图（deepseek-flash）。", 11.5, "#8A91A6", lineHeight: 19), 8, 0));
        note.Children.Add(M(Txt("· 没配置 Key、模型不支持图片或调用失败时，才会回退到 Windows OCR + 文字解析。", 11.5, "#8A91A6", lineHeight: 19), 4, 0));
        note.Children.Add(M(Txt("· 点击课程卡片可修改；右键可删除。课程默认只做展示，若要让计划扣除上课时间，去「配置」勾选「扣除当天课程时间」。", 11.5, "#8A91A6", lineHeight: 19), 4, 0));
        PageCourses.Children.Add(Card(note));
    }

    private void AddCourse()
    {
        var c = Dialogs.EditCourse(this, null);
        if (c == null) return;
        _st.Courses.Add(c);
        SaveAndRefresh();
    }

    private async void ImportImage()
    {
        var dlg = new OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
        if (dlg.ShowDialog() != true) return;

        if (!_st.DeepSeek.IsConfigured)
        {
            if (MessageBox.Show(this, "DeepSeek 识图需要先配置 API Key。\n是否改用本地 Windows OCR？", "需要 API Key",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                await ImportImageOcr(dlg.FileName);
            return;
        }

        try
        {
            ShowBusy("正在让 DeepSeek 识图…");
            var client = new DeepSeekClient();
            string content = await client.ChatVisionAsync(_st.DeepSeek, "你是课程表识图助手。只输出 JSON。",
                AiService.CoursesImagePrompt, dlg.FileName);
            SetBusyText("正在解析课程…");

            var dto = JsonSerializer.Deserialize<AiCoursesDto>(DeepSeekClient.ExtractJson(content),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var parsed = AiService.ToCourses(dto);
            if (parsed.Count == 0)
            {
                HideBusy();
                if (MessageBox.Show(this, "DeepSeek 没有从图片里读出课程。\n是否改用本地 OCR 再试？", "识图结果",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    await ImportImageOcr(dlg.FileName);
                return;
            }

            SetBusyText("正在写入课表…");
            foreach (var c in parsed) _st.Courses.Add(c);
            SaveAndRefresh();
            HideBusy();
            MessageBox.Show(this, $"DeepSeek 识图添加了 {parsed.Count} 门课程。", "完成",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            HideBusy();
            if (MessageBox.Show(this, "DeepSeek 识图失败：" + ex.Message + "\n\n是否改用 Windows OCR + 文字解析？",
                    "识图失败", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                await ImportImageOcr(dlg.FileName);
        }
        finally
        {
            HideBusy();
        }
    }

    private async Task ImportImageOcr(string path)
    {
        try
        {
            ShowBusy("正在用 Windows OCR 识别…");
            string text = await Ocr.RecognizeAsync(path);
            HideBusy();
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show(this, "OCR 没有识别到文字，换一张更清晰的图片试试。", "OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string edited = Dialogs.EditText(this, "OCR 结果（可先修改，再解析）", text);
            if (edited == null) return;
            ShowBusy("正在解析课程…");
            await ParseScheduleText(edited);
        }
        catch (Exception ex)
        {
            HideBusy();
            MessageBox.Show(this, "OCR 失败：" + ex.Message, "OCR", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            HideBusy();
        }
    }

    private async void ImportText()
    {
        string text = Dialogs.EditText(this, "粘贴课程表文字", "周一 数学分析 08:00-09:40 三教2101\n周二 大学物理 10:00-11:40 六教6A201", false);
        if (text == null) return;
        await ParseScheduleText(text);
    }

    private async Task ParseScheduleText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        List<CourseEntry> parsed = null;
        string error = null;

        if (_st.DeepSeek.IsConfigured)
        {
            try
            {
                var client = new DeepSeekClient();
                string content = await client.ChatAsync(_st.DeepSeek, "你是课程表解析器。只输出 JSON。", new List<ChatTurn>(), AiService.CoursesPrompt(text), true);
                var dto = JsonSerializer.Deserialize<AiCoursesDto>(DeepSeekClient.ExtractJson(content),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                parsed = AiService.ToCourses(dto);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        if (parsed == null || parsed.Count == 0)
        {
            parsed = LocalCourseParser.Parse(text);
            if (parsed.Count == 0)
            {
                MessageBox.Show(this, "没有解析出课程。" + (error != null ? "\nDeepSeek 报错：" + error : "\n可以手动点「添加课程」。"),
                    "解析结果", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        foreach (var c in parsed) _st.Courses.Add(c);
        SaveAndRefresh();
        MessageBox.Show(this, $"已添加 {parsed.Count} 门课程。" + (error != null ? "\n（DeepSeek 调用失败，使用了本地解析：" + error + "）" : ""),
            "完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ───────────────────────── 书库 ─────────────────────────

    private void BuildLibraryPage()
    {
        PageLibrary.Children.Clear();

        var toolbar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        toolbar.ColumnDefinitions.Add(new ColumnDefinition());
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.Children.Add(Txt("书目与单元", 15.5, "#151B2B", FontWeights.SemiBold));
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        var pdf = new Button { Content = "从 PDF 生成书库", Style = (Style)FindResource("PrimaryButton") };
        pdf.Click += async (s, e) => await ImportPdfs();
        var add = new Button { Content = "+ 添加科目", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        add.Click += (s, e) =>
        {
            var b = Dialogs.EditBook(this, null);
            if (b == null) return;
            bool first = !HasBooks;
            _st.Library.Add(b);
            SaveAndRefresh();
            if (first && HasBooks)
                MessageBox.Show(this, "已添加第一本书，学习计划已生成。可以继续添加，或去「AI 助手」重新规划。",
                    "书库", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        var reset = new Button { Content = "载入示例书库", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        reset.Click += (s, e) => LoadSampleLibrary();
        var ai = new Button { Content = "让 AI 调整书库", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        ai.Click += (s, e) => { ShowPage(6); _chatInput?.Focus(); };
        tools.Children.Add(pdf);
        tools.Children.Add(add);
        tools.Children.Add(reset);
        tools.Children.Add(ai);
        Grid.SetColumn(tools, 1);
        toolbar.Children.Add(tools);
        PageLibrary.Children.Add(toolbar);

        if (_st.Library.Count == 0)
        {
            var hint = new StackPanel();
            hint.Children.Add(Txt("书库为空", 17, "#151B2B", FontWeights.SemiBold));
            hint.Children.Add(M(Txt("点右上角「+ 添加科目」创建第一本书：填名称、颜色、权重，以及章节单元（每行：标题 | 说明 | 阶段）。\n" +
                                      "添加后程序会自动生成学习计划；也可以先载入示例书库看看效果。",
                12, "#6B7385", lineHeight: 20), 8, 12));
            var sample = new Button { Content = "载入求真预科示例书库", Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left };
            sample.Click += (s, e) => LoadSampleLibrary();
            hint.Children.Add(sample);
            PageLibrary.Children.Add(Card(hint));
        }

        foreach (var b in _st.Library)
        {
            var card = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 14, 16, 14) };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new Border { Width = 5, CornerRadius = new CornerRadius(3), Background = C(b.Color) });

            var content = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Txt(b.Name, 14.5, "#151B2B", FontWeights.SemiBold));
            title.Children.Add(M(Txt($"权重 {b.Weight * 100:0}% · {b.Units.Count} 个单元", 10.5, "#9AA1B4"), 0, 0, 10, 0));
            content.Children.Add(title);
            var preview = string.Join(" · ", b.Units.Take(4).Select(u => u.Title));
            if (b.Units.Count > 4) preview += " …";
            content.Children.Add(M(Txt(string.IsNullOrEmpty(preview) ? "还没有单元" : preview, 11, "#8A91A6", lineHeight: 17), 5, 0));
            if (!string.IsNullOrWhiteSpace(b.PdfPath) || !string.IsNullOrWhiteSpace(b.SourcePdf))
            {
                string pdfName = !string.IsNullOrWhiteSpace(b.SourcePdf) ? b.SourcePdf : Path.GetFileName(b.PdfPath);
                bool pdfExists = !string.IsNullOrWhiteSpace(b.PdfPath) && File.Exists(b.PdfPath);
                var pdfRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                if (pdfExists)
                {
                    var openPdf = new Button
                    {
                        Content = "打开 PDF：" + pdfName,
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(0),
                        Foreground = Accent,
                        Cursor = Cursors.Hand,
                        FontSize = 10.5,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    openPdf.Click += (s, e) =>
                    {
                        try { Process.Start(new ProcessStartInfo(b.PdfPath) { UseShellExecute = true }); }
                        catch (Exception ex) { MessageBox.Show(this, "打不开 PDF：" + ex.Message, "PDF", MessageBoxButton.OK, MessageBoxImage.Warning); }
                    };
                    pdfRow.Children.Add(openPdf);
                }
                else
                {
                    pdfRow.Children.Add(Txt("PDF：" + pdfName + (string.IsNullOrWhiteSpace(b.PdfPath) ? "（未关联文件）" : "（文件不存在）"), 10, "#9AA1B4"));
                    var attach = new Button
                    {
                        Content = "关联…",
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(4, 0, 0, 0),
                        Foreground = Accent,
                        Cursor = Cursors.Hand,
                        FontSize = 10.5
                    };
                    attach.Click += (s, e) =>
                    {
                        var dlg = new OpenFileDialog { Filter = "PDF|*.pdf", Title = "选择这本书对应的 PDF" };
                        if (dlg.ShowDialog(this) != true) return;
                        b.PdfPath = dlg.FileName;
                        b.SourcePdf = Path.GetFileName(dlg.FileName);
                        SaveAndRefresh();
                    };
                    pdfRow.Children.Add(attach);
                }
                content.Children.Add(M(pdfRow, 2, 0));
            }
            Grid.SetColumn(content, 2);
            g.Children.Add(content);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            var enabled = new CheckBox { Content = "启用", IsChecked = b.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            enabled.Checked += (s, e) => { b.Enabled = true; SaveAndRefresh(); };
            enabled.Unchecked += (s, e) => { b.Enabled = false; SaveAndRefresh(); };
            actions.Children.Add(enabled);

            var edit = new Button { Content = "编辑", Style = (Style)FindResource("GhostButton") };
            edit.Click += (s, e) =>
            {
                var edited = Dialogs.EditBook(this, b);
                if (edited == null) return;
                int idx = _st.Library.FindIndex(x => x.Id == b.Id);
                if (idx >= 0) _st.Library[idx] = edited;
                SaveAndRefresh();
            };
            var del = new Button { Content = "删除", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
            del.Click += (s, e) =>
            {
                if (MessageBox.Show(this, $"删除科目「{b.Name}」？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                _st.Library.RemoveAll(x => x.Id == b.Id);
                SaveAndRefresh();
            };
            actions.Children.Add(edit);
            actions.Children.Add(del);
            Grid.SetColumn(actions, 3);
            g.Children.Add(actions);

            card.Child = g;
            PageLibrary.Children.Add(card);
        }
    }

    // ───────────────────────── 假期 ─────────────────────────

    private void BuildHolidayPage()
    {
        PageHoliday.Children.Clear();

        var top = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(Txt("法定节假日", 15.5, "#151B2B", FontWeights.SemiBold));
        var add = new Button { Content = "+ 添加假期", Style = (Style)FindResource("PrimaryButton") };
        add.Click += (s, e) =>
        {
            var h = Dialogs.EditHoliday(this, null);
            if (h == null) return;
            _st.Holidays.Add(h);
            SaveAndRefresh();
        };
        Grid.SetColumn(add, 1);
        top.Children.Add(add);
        PageHoliday.Children.Add(top);

        var holCard = new StackPanel();
        holCard.Children.Add(Txt("2027 年安排来自国务院办公厅通知（国办发明电〔2026〕10 号）。节假日默认每天 " + $"{_st.Plan.HolidayHours:0.#} 小时。", 11, "#8A91A6"));
        foreach (var h in _st.Holidays.Where(h => !h.Makeup).OrderBy(h => h.Start))
        {
            var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Txt($"{h.Start:MM.dd} – {h.End:MM.dd}", 11.5, "#6B7385"));
            var hname = Txt(h.Name, 12.5, "#151B2B", FontWeights.SemiBold);
            Grid.SetColumn(hname, 1);
            row.Children.Add(hname);
            var badge = Chip($"{(h.End - h.Start).Days + 1} 天", "#B45309", "#FFF4E5");
            Grid.SetColumn(badge, 2);
            row.Children.Add(badge);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var edit = new Button { Content = "编辑", Style = (Style)FindResource("GhostButton") };
            edit.Click += (s, e) =>
            {
                var edited = Dialogs.EditHoliday(this, h);
                if (edited == null) return;
                int idx = _st.Holidays.FindIndex(x => x.Id == h.Id);
                if (idx >= 0) _st.Holidays[idx] = edited;
                SaveAndRefresh();
            };
            var del = new Button { Content = "删除", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
            del.Click += (s, e) =>
            {
                if (MessageBox.Show(this, $"删除「{h.Name}」？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                _st.Holidays.RemoveAll(x => x.Id == h.Id);
                SaveAndRefresh();
            };
            actions.Children.Add(edit);
            actions.Children.Add(del);
            Grid.SetColumn(actions, 3);
            row.Children.Add(actions);
            holCard.Children.Add(row);
        }
        PageHoliday.Children.Add(Card(holCard));

        var makeup = new StackPanel();
        makeup.Children.Add(M(SectionHeader("调休上班日", "按正常学习日安排"), 0, 8));
        var makeupList = _st.Holidays.Where(h => h.Makeup).OrderBy(h => h.Start).ToList();
        if (makeupList.Count == 0) makeup.Children.Add(Txt("无", 11.5, "#8A91A6"));
        foreach (var h in makeupList)
        {
            var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Txt($"{h.Start:MM.dd} {WeekdayCn(h.Start)}", 11.5, "#8A91A6"));
            var t = Txt(h.Name, 12, "#151B2B");
            Grid.SetColumn(t, 1);
            row.Children.Add(t);
            makeup.Children.Add(row);
        }
        PageHoliday.Children.Add(Card(makeup));

        var custom = new StackPanel();
        var customHead = SectionHeader("逐天自定义", "优先级最高：可设休息、0–16 小时、备注");
        var addDay = new Button { Content = "+ 添加", Style = (Style)FindResource("GhostButton") };
        addDay.Click += (s, e) =>
        {
            var d = Dialogs.PickDate(this, DateTime.Today);
            if (d == null) return;
            _st.DayOverrides.TryGetValue(d.Value.ToString("yyyy-MM-dd"), out var ov);
            var (ok, remove, value) = Dialogs.EditDay(this, d.Value, ov);
            if (ok) _st.DayOverrides[d.Value.ToString("yyyy-MM-dd")] = value;
            else if (remove) _st.DayOverrides.Remove(d.Value.ToString("yyyy-MM-dd"));
            else return;
            SaveAndRefresh();
        };
        var hg = new Grid();
        hg.ColumnDefinitions.Add(new ColumnDefinition());
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hg.Children.Add(customHead);
        Grid.SetColumn(addDay, 1);
        hg.Children.Add(addDay);
        custom.Children.Add(M(hg, 0, 8));

        if (_st.DayOverrides.Count == 0) custom.Children.Add(Txt("还没有自定义的日期。", 11.5, "#8A91A6"));
        foreach (var kv in _st.DayOverrides.OrderBy(k => k.Key))
        {
            if (!DateTime.TryParse(kv.Key, out var d)) continue;
            var row = new Grid { Margin = new Thickness(0, 7, 0, 7) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(Txt($"{d:yyyy.MM.dd} {WeekdayCn(d)}", 11.5, "#4A5470", FontWeights.SemiBold));
            var mode = Txt(kv.Value.Study ? "学习" : "休息", 11.5, kv.Value.Study ? "#2F9E44" : "#D6336C", FontWeights.SemiBold);
            Grid.SetColumn(mode, 1);
            row.Children.Add(mode);
            var hours = Txt(kv.Value.Hours.HasValue ? $"{kv.Value.Hours:0.#} h" : "默认时长", 11.5, "#6B7385");
            Grid.SetColumn(hours, 2);
            row.Children.Add(hours);
            var note = Txt(kv.Value.Note ?? "", 11, "#8A91A6");
            Grid.SetColumn(note, 3);
            row.Children.Add(note);

            var del = new Button { Content = "删除", Style = (Style)FindResource("GhostButton") };
            del.Click += (s, e) => { _st.DayOverrides.Remove(kv.Key); SaveAndRefresh(); };
            Grid.SetColumn(del, 4);
            row.Children.Add(del);
            custom.Children.Add(row);
        }
        PageHoliday.Children.Add(Card(custom));
    }

    // ───────────────────────── AI 助手 ─────────────────────────

    private void BuildAiPage()
    {
        PageAi.Children.Clear();

        var statusCard = new StackPanel();
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(Txt("DeepSeek 助手", 15.5, "#151B2B", FontWeights.SemiBold));
        var chip = Chip(_st.DeepSeek.IsConfigured ? $"已配置 · {_st.DeepSeek.Model}" : "未配置 API Key",
            _st.DeepSeek.IsConfigured ? "#2F9E44" : "#B45309",
            _st.DeepSeek.IsConfigured ? "#EAF7EF" : "#FFF4E5");
        chip.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(chip, 1);
        head.Children.Add(chip);
        statusCard.Children.Add(head);
        statusCard.Children.Add(M(Txt("它可以读到你当前的计划、书库、课表和节假日。点「重新规划」会生成一份完整的新计划，应用前会先给你预览。",
            11.5, "#8A91A6", lineHeight: 18), 8, 10));

        // AI 预设 + 联网开关
        var presetRow = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        presetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        presetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        presetRow.ColumnDefinitions.Add(new ColumnDefinition());
        presetRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var presetLabel = Txt("助手预设", 11.5, "#8A91A6");
        presetLabel.VerticalAlignment = VerticalAlignment.Center;
        presetRow.Children.Add(presetLabel);

        var presetCombo = new ComboBox { Width = 150, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
        foreach (var p in AiService.Presets) presetCombo.Items.Add(p.Name);
        int presetIndex = Array.FindIndex(AiService.Presets, p => p.Id == _st.DeepSeek.Preset);
        presetCombo.SelectedIndex = presetIndex < 0 ? 0 : presetIndex;
        var presetDesc = Txt(AiService.Presets[presetCombo.SelectedIndex].Desc, 10.5, "#9AA1B4");
        presetDesc.VerticalAlignment = VerticalAlignment.Center;
        presetDesc.TextTrimming = TextTrimming.CharacterEllipsis;
        presetCombo.SelectionChanged += (s, e) =>
        {
            int i = presetCombo.SelectedIndex;
            if (i < 0 || i >= AiService.Presets.Length) return;
            _st.DeepSeek.Preset = AiService.Presets[i].Id;
            Store.SaveState(_st);
            presetDesc.Text = AiService.Presets[i].Desc;
        };
        Grid.SetColumn(presetCombo, 1);
        presetRow.Children.Add(presetCombo);
        Grid.SetColumn(presetDesc, 2);
        presetRow.Children.Add(presetDesc);

        var webCheck = new CheckBox
        {
            Content = "允许联网（搜索 / 抓取链接）",
            IsChecked = _st.DeepSeek.AllowWeb,
            VerticalAlignment = VerticalAlignment.Center
        };
        webCheck.Checked += (s, e) => { _st.DeepSeek.AllowWeb = true; Store.SaveState(_st); };
        webCheck.Unchecked += (s, e) => { _st.DeepSeek.AllowWeb = false; Store.SaveState(_st); };
        Grid.SetColumn(webCheck, 3);
        presetRow.Children.Add(webCheck);
        statusCard.Children.Add(presetRow);
        statusCard.Children.Add(Txt("预设只影响之后的对话；重新规划仍按学习规划师的 JSON 约定。联网开启后，每条消息会先搜索或抓取你给的链接。",
            10.5, "#9AA1B4", lineHeight: 17));

        var pdfCheck = new CheckBox
        {
            Content = "读取书库关联的 PDF（目录 + 正文摘录）",
            IsChecked = _st.DeepSeek.IncludeLibraryPdf,
            VerticalAlignment = VerticalAlignment.Center
        };
        pdfCheck.Checked += (s, e) => { _st.DeepSeek.IncludeLibraryPdf = true; Store.SaveState(_st); };
        pdfCheck.Unchecked += (s, e) => { _st.DeepSeek.IncludeLibraryPdf = false; Store.SaveState(_st); };
        statusCard.Children.Add(M(pdfCheck, 4, 0));

        var quick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        var replan = new Button { Content = "✦ 重新规划", Style = (Style)FindResource("PrimaryButton") };
        replan.Click += (s, e) => RunReplan();
        var risk = new Button { Content = "检查计划风险", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        risk.Click += (s, e) => SendChat("请检查我当前的学习计划、课表与书库安排，指出 3 个最可能出问题的地方，并给出具体调整建议。");
        var adjust = new Button { Content = "只调整时间", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        adjust.Click += (s, e) => SendChat("在不改变书库的前提下，根据我的课程表和节假日，重新分配每天的学习时长与各科比例，并说明理由。");
        var pdfPlan = new Button { Content = "按 PDF 细化计划", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        pdfPlan.Click += (s, e) => SendChat("请读取书库关联 PDF 的目录与正文，把当前学习计划细化到具体章节和阅读范围；逐周说明每本书读哪几节、做什么题、达到什么程度。");
        var clear = new Button { Content = "清空对话", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        clear.Click += (s, e) =>
        {
            if (MessageBox.Show(this, "清空对话记录？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _st.Chat.Clear();
            Store.SaveState(_st);
            BuildAiPage();
        };
        quick.Children.Add(replan);
        quick.Children.Add(risk);
        quick.Children.Add(adjust);
        quick.Children.Add(pdfPlan);
        quick.Children.Add(clear);
        statusCard.Children.Add(quick);
        PageAi.Children.Add(Card(statusCard));

        _chatPanel = new StackPanel();
        if (_st.Chat.Count == 0)
        {
            _chatPanel.Children.Add(new Border
            {
                Background = C("#F7F9FE"),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 10),
                Child = Txt("你好，我是你的学习规划助手。可以问我：\n· 这周的安排是否合理？\n· 分析-0 和代数-0 的时间怎么分？\n· 春节 9 天假怎么安排？\n或者直接点上面的「重新规划」。", 12, "#4A5470", lineHeight: 20)
            });
        }
        foreach (var turn in _st.Chat) _chatPanel.Children.Add(BuildBubble(turn));
        if (_aiBusy) _chatPanel.Children.Add(BuildThinkingBubble());

        _chatScroll = new ScrollViewer
        {
            Height = 420,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _chatPanel,
            Padding = new Thickness(0, 4, 8, 4)
        };
        PageAi.Children.Add(Card(_chatScroll));

        var inputRow = new Grid();
        inputRow.ColumnDefinitions.Add(new ColumnDefinition());
        inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _chatInput = new TextBox
        {
            Height = 44,
            FontSize = 12.5,
            Padding = new Thickness(10, 10, 10, 10),
            VerticalContentAlignment = VerticalAlignment.Center,
            IsEnabled = !_aiBusy
        };
        _chatInput.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                SendChat(_chatInput.Text);
            }
        };
        inputRow.Children.Add(_chatInput);

        _sendBtn = new Button
        {
            Content = _aiBusy ? "思考中…" : "发送",
            Style = (Style)FindResource("PrimaryButton"),
            Margin = new Thickness(10, 0, 0, 0),
            IsEnabled = !_aiBusy,
            Height = 44
        };
        _sendBtn.Click += (s, e) => SendChat(_chatInput.Text);
        Grid.SetColumn(_sendBtn, 1);
        inputRow.Children.Add(_sendBtn);
        PageAi.Children.Add(Card(inputRow));

        _aiStatus = Txt(_aiBusy ? "DeepSeek 正在思考，请稍候…" : "", 11, "#8A91A6");
        PageAi.Children.Add(_aiStatus);

        Dispatcher.BeginInvoke(new Action(() => _chatScroll.ScrollToEnd()), System.Windows.Threading.DispatcherPriority.Background);
    }

    private Border BuildBubble(ChatTurn turn)
    {
        bool user = turn.Role != "assistant";
        var bubble = new Border
        {
            Background = user ? C("#E9F0FF") : C("#FFFFFF"),
            BorderBrush = C("#E7EAF3"),
            BorderThickness = new Thickness(user ? 0 : 1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 0, 6),
            MaxWidth = 640,
            HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Child = Txt(turn.Content, 12.5, "#151B2B", lineHeight: 20)
        };
        return bubble;
    }

    private Border BuildThinkingBubble()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(MakeSpinner(17, 2));
        var label = Txt("AI 正在思考…", 12, "#6B7385");
        label.Margin = new Thickness(9, 0, 2, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        return new Border
        {
            Background = C("#F7F9FE"),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = row
        };
    }

    private void SetAiBusy(bool busy)
    {
        _aiBusy = busy;
        if (_sendBtn != null) { _sendBtn.IsEnabled = !busy; _sendBtn.Content = busy ? "思考中…" : "发送"; }
        if (_chatInput != null) _chatInput.IsEnabled = !busy;
        if (_aiStatus != null) _aiStatus.Text = busy ? "DeepSeek 正在思考，请稍候…" : "";
    }

    private async void SendChat(string text)
    {
        if (_aiBusy) return;
        if (!_st.DeepSeek.IsConfigured)
        {
            if (MessageBox.Show(this, "还没有配置 DeepSeek API Key，现在去配置页填写？", "需要 API Key",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                ShowPage(7);
            return;
        }
        text = (text ?? "").Trim();
        if (text.Length == 0) return;

        _st.Chat.Add(new ChatTurn { Role = "user", Content = text });
        Store.SaveState(_st);
        SetAiBusy(true);
        BuildAiPage();

        try
        {
            string payload = text;
            if (_st.DeepSeek.AllowWeb)
            {
                if (_aiStatus != null) _aiStatus.Text = "联网检索中…";
                string url = WebSearch.ExtractFirstUrl(text);
                if (!string.IsNullOrEmpty(url))
                {
                    string page = await WebSearch.FetchAsync(url);
                    payload += "\n\n[网页内容] " + url + "\n" + page;
                    if (_aiStatus != null) _aiStatus.Text = "已抓取网页内容";
                }
                else
                {
                    var results = await WebSearch.SearchAsync(text);
                    if (results.Count > 0)
                    {
                        payload += "\n\n[联网搜索结果]\n" + WebSearch.FormatResults(results);
                        if (_aiStatus != null) _aiStatus.Text = $"已联网检索 {results.Count} 条结果";
                    }
                    else if (_aiStatus != null)
                    {
                        _aiStatus.Text = "联网检索没有结果，按模型知识回答";
                    }
                }
            }

            var client = new DeepSeekClient();
            var history = _st.Chat.Take(Math.Max(0, _st.Chat.Count - 1)).ToList();
            string system = await Task.Run(() => AiService.SystemPrompt(_st));
            string reply = await client.ChatAsync(_st.DeepSeek, system, history, payload);
            _st.Chat.Add(new ChatTurn { Role = "assistant", Content = reply });
        }
        catch (Exception ex)
        {
            _st.Chat.Add(new ChatTurn { Role = "assistant", Content = "（调用失败）" + ex.Message });
        }
        finally
        {
            _aiBusy = false;
            Store.SaveState(_st);
            BuildAiPage();
        }
    }

    private async void RunReplan()
    {
        if (_aiBusy) return;
        if (!_st.DeepSeek.IsConfigured)
        {
            if (MessageBox.Show(this, "还没有配置 DeepSeek API Key，现在去配置页填写？", "需要 API Key",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                ShowPage(7);
            return;
        }

        _aiBusy = true;
        SetAiBusy(true);
        BuildAiPage();
        try
        {
            var client = new DeepSeekClient();
            string system = await Task.Run(() => AiService.SystemPrompt(_st));
            string content = await client.ChatAsync(_st.DeepSeek, system, _st.Chat,
                AiService.ReplanPrompt(_st), jsonMode: true);
            var dto = JsonSerializer.Deserialize<AiPlanEnvelope>(DeepSeekClient.ExtractJson(content),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (dto?.plan == null || dto.plan.books == null || dto.plan.books.Count == 0)
                throw new InvalidOperationException("DeepSeek 没有返回可用的计划 JSON。");

            _aiBusy = false;
            SetAiBusy(false);
            if (Dialogs.ConfirmReplan(this, dto.summary, dto.plan))
                ApplyAiPlan(dto.plan);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "重新规划失败：" + ex.Message, "DeepSeek", MessageBoxButton.OK, MessageBoxImage.Warning);
            _aiBusy = false;
            SetAiBusy(false);
        }
        finally
        {
            BuildAiPage();
        }
    }

    private void ApplyAiPlan(AiPlanDto dto)
    {
        var p = _st.Plan;
        DateTime Get(string s, DateTime fallback) => DateTime.TryParse(s, out var d) ? d.Date : fallback;

        p.Start = Get(dto.start, p.Start);
        p.End = Get(dto.end, p.End);
        p.Phase2Start = Get(dto.phase2Start, p.Phase2Start);
        p.Phase3Start = Get(dto.phase3Start, p.Phase3Start);
        if (dto.dailyHours is double dh) p.DailyHours = dh;
        if (dto.holidayHours is double hh) p.HolidayHours = hh;
        if (dto.studyDaysPerWeek is int sd) p.StudyDaysPerWeek = sd;
        if (dto.restDay is int rd) p.RestDay = rd;

        if (dto.phases != null && dto.phases.Count >= 3)
        {
            p.Phase1Name = dto.phases[0].name;
            p.Phase1Focus = dto.phases[0].focus;
            p.Phase2Name = dto.phases[1].name;
            p.Phase2Focus = dto.phases[1].focus;
            p.Phase3Name = dto.phases[2].name;
            p.Phase3Focus = dto.phases[2].focus;
        }

        var books = new List<BookSubject>();
        foreach (var b in dto.books)
        {
            if (string.IsNullOrWhiteSpace(b.name)) continue;
            var existing = _st.Library.FirstOrDefault(x => x.Name == b.name.Trim());
            var book = new BookSubject
            {
                Id = existing?.Id ?? Guid.NewGuid().ToString("N")[..8],
                Name = b.name.Trim(),
                Color = string.IsNullOrWhiteSpace(b.color) || !b.color.StartsWith("#") ? "#3557D6" : b.color,
                Weight = b.weight ?? 0.2,
                Enabled = true,
                Units = (b.units ?? new List<AiUnitDto>())
                    .Where(u => !string.IsNullOrWhiteSpace(u.title))
                    .Select(u => new BookUnit { Title = u.title.Trim(), Detail = u.detail ?? "", Phase = u.phase ?? -1 })
                    .ToList()
            };
            books.Add(book);
        }

        if (books.Count > 0)
        {
            double sum = books.Sum(x => Math.Max(0, x.Weight));
            if (sum > 0)
                foreach (var b in books) b.Weight = b.Weight / sum;
            _st.Library = books;
        }

        _st.Sanitize();
        Store.SaveState(_st);
        RebuildAll();
        ShowPage(0);
        MessageBox.Show(this, "已按 AI 建议更新计划与书库。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ───────────────────────── 配置 ─────────────────────────

    private DatePicker _cfgStart, _cfgEnd, _cfgP2, _cfgP3;
    private TextBox _cfgP1n, _cfgP2n, _cfgP3n, _cfgP1f, _cfgP2f, _cfgP3f;
    private TextBox _cfgBase, _cfgModel, _cfgAccentHex, _cfgBgHex, _cfgGoal;
    private Slider _cfgHours, _cfgHolidayHours;
    private ComboBox _cfgDays, _cfgRest;
    private CheckBox _cfgDeduct, _cfgAcrylic;
    private PasswordBox _cfgKey;
    private TextBlock _cfgSaveStatus;
    private TextBlock _cfgBgImageLabel;
    private TextBox _cfgUpdateOwner, _cfgUpdateRepo;
    private CheckBox _cfgAutoUpdate;
    private bool _navCollapsed;
    private Border _busyOverlay;
    private TextBlock _busyText;
    private bool _updating;
    private bool _cfgReady;

    private void BuildConfigPage()
    {
        PageConfig.Children.Clear();
        _cfgReady = false;

        var form = new Grid { Width = 780, HorizontalAlignment = HorizontalAlignment.Left };
        form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        form.ColumnDefinitions.Add(new ColumnDefinition());
        int row = 0;

        void AddRow(string label, string hint, FrameworkElement control)
        {
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = Txt(label, 12, "#4A5470", FontWeights.SemiBold);
            l.Margin = new Thickness(0, 0, 0, 20);
            l.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(l, row);
            form.Children.Add(l);

            var right = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            right.Children.Add(control);
            if (!string.IsNullOrEmpty(hint)) right.Children.Add(M(Txt(hint, 10.5, "#9AA1B4"), 3, 0));
            Grid.SetRow(right, row);
            Grid.SetColumn(right, 1);
            form.Children.Add(right);
            row++;
        }

        _cfgGoal = new TextBox { Text = _st.Goal, Width = 600, HorizontalAlignment = HorizontalAlignment.Left };
        AddRow("计划名称", "显示在总览标题，可以改成任何学习目标", _cfgGoal);

        _cfgStart = new DatePicker { SelectedDate = _st.Plan.Start, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };        _cfgEnd = new DatePicker { SelectedDate = _st.Plan.End, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        _cfgP2 = new DatePicker { SelectedDate = _st.Plan.Phase2Start, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        _cfgP3 = new DatePicker { SelectedDate = _st.Plan.Phase3Start, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };

        AddRow("计划开始", "建议从周一开始", _cfgStart);
        AddRow("计划结束", "", _cfgEnd);
        AddRow("阶段二分界", "第二个阶段的开始日期", _cfgP2);
        AddRow("阶段三分界", "第三个阶段的开始日期", _cfgP3);

        _cfgP1n = new TextBox { Text = _st.Plan.Phase1Name, Width = 120 };
        _cfgP2n = new TextBox { Text = _st.Plan.Phase2Name, Width = 120 };
        _cfgP3n = new TextBox { Text = _st.Plan.Phase3Name, Width = 120 };
        _cfgP1f = new TextBox { Text = _st.Plan.Phase1Focus, Width = 600 };
        _cfgP2f = new TextBox { Text = _st.Plan.Phase2Focus, Width = 600 };
        _cfgP3f = new TextBox { Text = _st.Plan.Phase3Focus, Width = 600 };

        var phase = new StackPanel();
        for (int i = 0; i < 3; i++)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var nameBox = i == 0 ? _cfgP1n : i == 1 ? _cfgP2n : _cfgP3n;
            var focusBox = i == 0 ? _cfgP1f : i == 1 ? _cfgP2f : _cfgP3f;
            g.Children.Add(nameBox);
            Grid.SetColumn(focusBox, 1);
            g.Children.Add(focusBox);
            phase.Children.Add(g);
        }
        AddRow("阶段名与目标", "名称 + 这一阶段要达成的目标", phase);

        var hourLabel = Txt($"{_st.Plan.DailyHours:0.#} h/天", 12, P.Accent.ToString(), FontWeights.SemiBold);
        var hourSlider = new Slider { Minimum = 1, Maximum = 12, Value = _st.Plan.DailyHours, TickFrequency = 0.5, IsSnapToTickEnabled = true, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        hourSlider.ValueChanged += (s, e) => hourLabel.Text = $"{hourSlider.Value:0.#} h/天";
        var hourRow = new StackPanel { Orientation = Orientation.Horizontal };
        hourRow.Children.Add(hourSlider);
        hourRow.Children.Add(M(hourLabel, 0, 0, 10, 0));
        _cfgHours = hourSlider;
        AddRow("每天学习时长", "", hourRow);

        var holLabel = Txt($"{_st.Plan.HolidayHours:0.#} h/天", 12, P.Accent.ToString(), FontWeights.SemiBold);
        var holSlider = new Slider { Minimum = 0, Maximum = 8, Value = _st.Plan.HolidayHours, TickFrequency = 0.5, IsSnapToTickEnabled = true, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        holSlider.ValueChanged += (s, e) => holLabel.Text = $"{holSlider.Value:0.#} h/天";
        var holRow = new StackPanel { Orientation = Orientation.Horizontal };
        holRow.Children.Add(holSlider);
        holRow.Children.Add(M(holLabel, 0, 0, 10, 0));
        _cfgHolidayHours = holSlider;
        AddRow("法定节假日", "默认比平时短；设 0 表示假期休息", holRow);

        _cfgDays = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        _cfgDays.Items.Add("5 天（周一至周五）");
        _cfgDays.Items.Add("6 天");
        _cfgDays.Items.Add("7 天");
        _cfgDays.SelectedIndex = Math.Clamp(_st.Plan.StudyDaysPerWeek - 5, 0, 2);
        AddRow("每周学习天数", "剩余天数休息", _cfgDays);

        _cfgRest = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var d in new[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" }) _cfgRest.Items.Add(d);
        _cfgRest.SelectedIndex = _st.Plan.RestDay;
        AddRow("额外休息日", "仅 6 天/周时生效", _cfgRest);

        _cfgDeduct = new CheckBox { Content = "从每天学习时长中扣除当天的课程时间", IsChecked = _st.Plan.DeductCourses, HorizontalAlignment = HorizontalAlignment.Left };
        AddRow("课程占用", "", _cfgDeduct);

        var timeCard = new StackPanel();
        timeCard.Children.Add(SectionHeader("时间与阶段", "保存后立即重排"));
        timeCard.Children.Add(M(form, 14, 0));
        PageConfig.Children.Add(Card(timeCard));

        // DeepSeek
        var ds = new Grid { Width = 700, HorizontalAlignment = HorizontalAlignment.Left };
        ds.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        ds.ColumnDefinitions.Add(new ColumnDefinition());
        int drow = 0;
        void DsRow(string label, FrameworkElement control)
        {
            ds.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = Txt(label, 12, "#4A5470", FontWeights.SemiBold);
            l.Margin = new Thickness(0, 0, 0, 18);
            l.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(l, drow);
            ds.Children.Add(l);
            var right = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            right.Children.Add(control);
            Grid.SetRow(right, drow);
            Grid.SetColumn(right, 1);
            ds.Children.Add(right);
            drow++;
        }

        _cfgKey = new PasswordBox { Password = _st.DeepSeek.ApiKey, Width = 520, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 6, 8, 6) };
        _cfgBase = new TextBox { Text = _st.DeepSeek.BaseUrl, Width = 520, HorizontalAlignment = HorizontalAlignment.Left };
        _cfgModel = new TextBox { Text = _st.DeepSeek.Model, Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        DsRow("API Key", _cfgKey);
        DsRow("Base URL", _cfgBase);
        DsRow("模型", _cfgModel);

        var testBtn = new Button { Content = "测试连接", Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left };
        var testStatus = Txt("", 11, "#8A91A6");
        var testRow = new StackPanel { Orientation = Orientation.Horizontal };
        testRow.Children.Add(testBtn);
        testRow.Children.Add(M(testStatus, 0, 0, 10, 0));
        DsRow("连接", testRow);
        testBtn.Click += async (s, e) =>
        {
            testStatus.Text = "正在连接…";
            try
            {
                var settings = new DeepSeekSettings
                {
                    ApiKey = _cfgKey.Password.Trim(),
                    BaseUrl = _cfgBase.Text.Trim(),
                    Model = _cfgModel.Text.Trim()
                };
                await new DeepSeekClient().TestAsync(settings);
                testStatus.Text = "✓ 连接成功";
                testStatus.Foreground = C("#2F9E44");
            }
            catch (Exception ex)
            {
                testStatus.Text = "✗ " + ex.Message;
                testStatus.Foreground = C("#D6336C");
            }
        };

        var balanceBtn = new Button { Content = "查询余额", Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left };
        var balanceStatus = Txt("", 11, "#8A91A6");
        balanceStatus.TextWrapping = TextWrapping.Wrap;
        balanceStatus.MaxWidth = 620;
        var balanceRow = new StackPanel { Orientation = Orientation.Horizontal };
        balanceRow.Children.Add(balanceBtn);
        balanceRow.Children.Add(M(balanceStatus, 0, 0, 10, 0));
        DsRow("余额", balanceRow);
        balanceBtn.Click += async (s, e) =>
        {
            balanceStatus.Text = "查询中…";
            balanceStatus.Foreground = C("#8A91A6");
            try
            {
                var settings = new DeepSeekSettings
                {
                    ApiKey = _cfgKey.Password.Trim(),
                    BaseUrl = _cfgBase.Text.Trim(),
                    Model = _cfgModel.Text.Trim()
                };
                balanceStatus.Text = await new DeepSeekClient().GetBalanceAsync(settings);
                balanceStatus.Foreground = C("#2F9E44");
            }
            catch (Exception ex)
            {
                balanceStatus.Text = "✗ " + ex.Message;
                balanceStatus.Foreground = C("#D6336C");
            }
        };

        var dsCard = new StackPanel();
        dsCard.Children.Add(SectionHeader("DeepSeek 接口", "Key 只保存在本机 config.json"));
        dsCard.Children.Add(M(ds, 14, 0));
        dsCard.Children.Add(Txt("提示：DeepSeek 官方地址是 https://api.deepseek.com，模型可用 deepseek-chat 或 deepseek-reasoner。助手预设与「允许联网」开关在 AI 助手页。", 10.5, "#9AA1B4"));
        PageConfig.Children.Add(Card(dsCard));

        // 主题
        var theme = new StackPanel();
        theme.Children.Add(SectionHeader("主题与背景", "即时生效"));
        theme.Children.Add(M(Txt("主题色", 12, "#4A5470", FontWeights.SemiBold), 14, 6));
        var accents = new WrapPanel();
        foreach (var hex in Defaults.AccentPresets)
        {
            var color = hex;
            var b = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(9),
                Background = C(hex), Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand, Tag = hex,
                BorderThickness = new Thickness(2),
                BorderBrush = string.Equals(hex, _st.Theme.Accent, StringComparison.OrdinalIgnoreCase) ? C("#151B2B") : Brushes.Transparent,
                ToolTip = hex
            };
            b.MouseLeftButtonUp += (s, e) => ApplyThemeChange(accent: color);
            accents.Children.Add(b);
        }
        theme.Children.Add(accents);

        theme.Children.Add(M(Txt("背景色", 12, "#4A5470", FontWeights.SemiBold), 8, 6));
        var bgs = new WrapPanel();
        foreach (var hex in Defaults.BackgroundPresets)
        {
            var color = hex;
            var b = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(9),
                Background = C(hex), Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand, Tag = hex,
                BorderThickness = new Thickness(2),
                BorderBrush = string.Equals(hex, _st.Theme.Background, StringComparison.OrdinalIgnoreCase) ? C("#151B2B") : Brushes.Transparent,
                ToolTip = hex
            };
            b.MouseLeftButtonUp += (s, e) => ApplyThemeChange(background: color);
            bgs.Children.Add(b);
        }
        theme.Children.Add(bgs);

        theme.Children.Add(M(Txt("十六进制自定义（支持 #RRGGBB 或 RRGGBB）", 12, "#4A5470", FontWeights.SemiBold), 6, 6));
        _cfgAccentHex = new TextBox { Text = _st.Theme.Accent, Width = 100, Margin = new Thickness(0, 0, 6, 0) };
        _cfgBgHex = new TextBox { Text = _st.Theme.Background, Width = 100, Margin = new Thickness(0, 0, 8, 0) };
        var applyHex = new Button { Content = "应用颜色", Style = (Style)FindResource("GhostButton") };
        applyHex.Click += (s, e) =>
        {
            var a = (_cfgAccentHex.Text ?? "").Trim();
            var bg = (_cfgBgHex.Text ?? "").Trim();
            try
            {
                ThemeManager.Parse(a);
                ThemeManager.Parse(bg);
            }
            catch
            {
                MessageBox.Show(this, "颜色格式应为 #RRGGBB 或 RRGGBB。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ApplyThemeChange(accent: a, background: bg);
        };
        var hexRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        hexRow.Children.Add(M(Txt("主题色", 11.5, "#8A91A6"), 0, 0, 0, 6));
        hexRow.Children.Add(_cfgAccentHex);
        hexRow.Children.Add(M(Txt("背景色", 11.5, "#8A91A6"), 0, 0, 0, 6));
        hexRow.Children.Add(_cfgBgHex);
        hexRow.Children.Add(applyHex);
        theme.Children.Add(M(hexRow, 2, 0));

        // 背景：纯色 / 图片
        theme.Children.Add(M(Txt("背景样式", 12, "#4A5470", FontWeights.SemiBold), 10, 6));
        var bgMode = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var rbSolid = new RadioButton { Content = "纯色", IsChecked = !_st.Theme.UseImage, GroupName = "bgmode", Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        var rbImage = new RadioButton { Content = "图片", IsChecked = _st.Theme.UseImage, GroupName = "bgmode", Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        var pick = new Button { Content = "选择图片…", Style = (Style)FindResource("GhostButton") };
        var clearImg = new Button { Content = "清除", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 10, 0) };
        _cfgBgImageLabel = Txt(_st.Theme.UseImage ? _st.Theme.BackgroundImage : "未选择", 10.5, "#9AA1B4");
        _cfgBgImageLabel.VerticalAlignment = VerticalAlignment.Center;
        bgMode.Children.Add(rbSolid);
        bgMode.Children.Add(rbImage);
        bgMode.Children.Add(pick);
        bgMode.Children.Add(clearImg);
        bgMode.Children.Add(_cfgBgImageLabel);
        theme.Children.Add(bgMode);
        theme.Children.Add(M(Txt("图片会复制到数据目录，换机时连同 background.* 一起复制即可。", 10.5, "#9AA1B4"), 4, 0));

        rbSolid.Checked += (s, e) =>
        {
            if (!_cfgReady) return;
            if (!_st.Theme.UseImage) return;
            _st.Theme.UseImage = false;
            Store.SaveState(_st);
            ApplyTheme();
            Dispatcher.BeginInvoke(new Action(() => { RebuildAll(); ShowPage(7); }));
        };
        rbImage.Checked += (s, e) =>
        {
            if (!_cfgReady) return;
            if (string.IsNullOrEmpty(_st.Theme.BackgroundImage))
            {
                if (!ChooseBackgroundImage()) rbSolid.IsChecked = true;
                return;
            }
            _st.Theme.UseImage = true;
            Store.SaveState(_st);
            ApplyTheme();
            Dispatcher.BeginInvoke(new Action(() => { RebuildAll(); ShowPage(7); }));
        };
        pick.Click += (s, e) => ChooseBackgroundImage();
        clearImg.Click += (s, e) =>
        {
            DeleteThemeBackground();
            _st.Theme.BackgroundImage = "";
            _st.Theme.UseImage = false;
            Store.SaveState(_st);
            ApplyTheme();
            Dispatcher.BeginInvoke(new Action(() => { RebuildAll(); ShowPage(7); }));
        };

        _cfgAcrylic = new CheckBox { Content = "亚克力材质（半透明卡片，背景会透出来）", IsChecked = _st.Theme.Acrylic, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        _cfgAcrylic.Checked += (s, e) => ApplyThemeChange(acrylic: true);
        _cfgAcrylic.Unchecked += (s, e) => ApplyThemeChange(acrylic: false);
        theme.Children.Add(_cfgAcrylic);
        theme.Children.Add(M(Txt("关闭后卡片与页面回到不透明；背景图片仍保留。", 10.5, "#9AA1B4"), 4, 0));
        PageConfig.Children.Add(Card(theme));

        // 更新与自检
        var updateStack = new StackPanel();
        updateStack.Children.Add(SectionHeader("更新与自检", "可选 · 基于 GitHub Releases"));
        var repoRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 6) };
        repoRow.Children.Add(M(Txt("仓库", 11.5, "#8A91A6"), 0, 0, 0, 6));
        _cfgUpdateOwner = new TextBox { Text = _st.UpdateOwner, Width = 130, Margin = new Thickness(0, 0, 4, 0) };
        _cfgUpdateRepo = new TextBox { Text = _st.UpdateRepo, Width = 170, Margin = new Thickness(0, 0, 8, 0) };
        repoRow.Children.Add(_cfgUpdateOwner);
        repoRow.Children.Add(Txt("/", 12, "#8A91A6"));
        repoRow.Children.Add(_cfgUpdateRepo);
        _cfgAutoUpdate = new CheckBox { Content = "启动时检查更新", IsChecked = _st.AutoCheckUpdate, VerticalAlignment = VerticalAlignment.Center };
        repoRow.Children.Add(_cfgAutoUpdate);
        updateStack.Children.Add(repoRow);

        var checkUpdate = new Button { Content = "检查更新", Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left };
        var updateStatus = Txt("", 10.5, "#8A91A6");
        checkUpdate.Click += async (s, e) =>
        {
            if (_cfgUpdateOwner != null) _st.UpdateOwner = _cfgUpdateOwner.Text.Trim();
            if (_cfgUpdateRepo != null) _st.UpdateRepo = _cfgUpdateRepo.Text.Trim();
            if (_cfgAutoUpdate != null) _st.AutoCheckUpdate = _cfgAutoUpdate.IsChecked == true;
            Store.SaveState(_st);
            await CheckForUpdates(true, updateStatus);
        };
        var updateRow = new StackPanel { Orientation = Orientation.Horizontal };
        updateRow.Children.Add(checkUpdate);
        updateRow.Children.Add(M(updateStatus, 0, 0, 10, 0));
        updateStack.Children.Add(updateRow);
        updateStack.Children.Add(M(Txt("仓库填 GitHub 的 owner/repo；发布时把 学习助手.exe 作为 Release 附件。", 10.5, "#9AA1B4"), 6, 0));
        PageConfig.Children.Add(Card(updateStack));

        // 数据与保存
        _cfgSaveStatus = Txt("", 11.5, "#2F9E44");
        var save = new Button { Content = "保存设置", Style = (Style)FindResource("PrimaryButton") };
        save.Click += (s, e) =>
        {
            ReadConfig();
            Store.SaveState(_st);
            _plan = Planner.Build(_st);
            TxtPlanInfo.Text = $"每周 {_st.Plan.StudyDaysPerWeek} 天 · 每天 {_st.Plan.DailyHours:0.#} h\n{_st.Library.Count(b => b.Enabled)} 个科目 · {_st.Courses.Count} 门课";
            BuildOverview();
            BuildWeeksPage();
            BuildTodayPage();
            BuildProgressPage();
            _cfgSaveStatus.Text = "已保存，计划已更新。";
        };
        var reset = new Button { Content = "恢复默认（保留 API Key）", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        reset.Click += (s, e) =>
        {
            if (MessageBox.Show(this, "恢复默认计划、书库、节假日与主题？API Key 会保留。", "确认",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var key = _st.DeepSeek.ApiKey;
            var baseUrl = _st.DeepSeek.BaseUrl;
            var model = _st.DeepSeek.Model;
            _st = Defaults.NewState();
            _st.DeepSeek.ApiKey = key;
            _st.DeepSeek.BaseUrl = baseUrl;
            _st.DeepSeek.Model = model;
            SaveAndRefresh();
            ShowPage(7);
        };
        var open = new Button { Content = "打开数据目录", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        open.Click += (s, e) => Process.Start(new ProcessStartInfo("explorer.exe", Store.DataDir) { UseShellExecute = true });

        var import = new Button { Content = "导入配置", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        import.Click += (s, e) =>
        {
            if (!SetupWizard.ImportConfig(this)) return;
            _st = Store.LoadState();
            _progress = Store.LoadProgress();
            RebuildAll();
            ShowPage(7);
            MessageBox.Show(this, "配置已导入。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        var rerun = new Button { Content = "重新运行引导", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        rerun.Click += (s, e) =>
        {
            var wiz = new SetupWizard(_st);
            if (wiz.ShowDialog() == true)
            {
                _st = Store.LoadState();
                _progress = Store.LoadProgress();
                RebuildAll();
                ShowPage(7);
            }
        };
        var selfCheck = new Button { Content = "运行自检", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(8, 0, 0, 0) };
        selfCheck.Click += (s, e) => RunUiSelfCheck();

        var actions = new WrapPanel();
        actions.Children.Add(save);
        actions.Children.Add(reset);
        actions.Children.Add(open);
        actions.Children.Add(import);
        actions.Children.Add(rerun);
        actions.Children.Add(selfCheck);
        var dataCard = new StackPanel();
        dataCard.Children.Add(SectionHeader("数据", "配置与进度都在本机"));
        dataCard.Children.Add(M(actions, 12, 0));
        dataCard.Children.Add(M(_cfgSaveStatus, 10, 0));
        PageConfig.Children.Add(Card(dataCard));

        var notes = new StackPanel();
        notes.Children.Add(SectionHeader("说明"));
        notes.Children.Add(M(Txt("· 界面使用 WPF 自绘；书库、课表、假期都可以随时改，计划按加权时长自动重排。", 11, "#8A91A6", lineHeight: 18), 8, 0));
        notes.Children.Add(M(Txt("· 进度按「日期 + 科目」记录，改书库后旧进度可能对不上新任务，这是正常现象。", 11, "#8A91A6", lineHeight: 18), 4, 0));
        notes.Children.Add(M(Txt("· DeepSeek Key 以明文存在 config.json，分享配置前记得删除。", 11, "#8A91A6", lineHeight: 18), 4, 0));
        PageConfig.Children.Add(Card(notes));

        _cfgReady = true;
    }

    private void ReadConfig()
    {
        if (!_cfgReady) return;
        var p = _st.Plan;
        if (!string.IsNullOrWhiteSpace(_cfgGoal.Text)) _st.Goal = _cfgGoal.Text.Trim();
        if (_cfgStart.SelectedDate != null) p.Start = _cfgStart.SelectedDate.Value;
        if (_cfgEnd.SelectedDate != null) p.End = _cfgEnd.SelectedDate.Value;
        if (_cfgP2.SelectedDate != null) p.Phase2Start = _cfgP2.SelectedDate.Value;
        if (_cfgP3.SelectedDate != null) p.Phase3Start = _cfgP3.SelectedDate.Value;
        p.Phase1Name = _cfgP1n.Text;
        p.Phase2Name = _cfgP2n.Text;
        p.Phase3Name = _cfgP3n.Text;
        p.Phase1Focus = _cfgP1f.Text;
        p.Phase2Focus = _cfgP2f.Text;
        p.Phase3Focus = _cfgP3f.Text;
        p.DailyHours = _cfgHours.Value;
        p.HolidayHours = _cfgHolidayHours.Value;
        p.StudyDaysPerWeek = _cfgDays.SelectedIndex + 5;
        p.RestDay = Math.Max(0, _cfgRest.SelectedIndex);
        p.DeductCourses = _cfgDeduct.IsChecked == true;

        _st.DeepSeek.ApiKey = _cfgKey.Password.Trim();
        _st.DeepSeek.BaseUrl = _cfgBase.Text.Trim();
        _st.DeepSeek.Model = _cfgModel.Text.Trim();
        if (_cfgUpdateOwner != null) _st.UpdateOwner = _cfgUpdateOwner.Text.Trim();
        if (_cfgUpdateRepo != null) _st.UpdateRepo = _cfgUpdateRepo.Text.Trim();
        if (_cfgAutoUpdate != null) _st.AutoCheckUpdate = _cfgAutoUpdate.IsChecked == true;
        _st.Sanitize();
    }

    private async Task CheckForUpdates(bool manual, TextBlock status)
    {
        if (_updating) return;
        if (string.IsNullOrWhiteSpace(_st.UpdateOwner) || string.IsNullOrWhiteSpace(_st.UpdateRepo))
        {
            if (manual) MessageBox.Show(this, "先在配置页填写 GitHub 仓库的 owner/repo。", "更新", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _updating = true;
        if (status != null) status.Text = "检查中…";
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var info = await UpdateService.CheckAsync(_st.UpdateOwner, _st.UpdateRepo);
            Mouse.OverrideCursor = null;

            if (info.Version.CompareTo(UpdateService.CurrentVersion) <= 0)
            {
                if (status != null) status.Text = $"已是最新版本（v{UpdateService.CurrentVersion}）";
                if (manual) MessageBox.Show(this, $"当前已是最新版本（v{UpdateService.CurrentVersion}）。", "更新", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (status != null) status.Text = $"发现新版本 {info.Tag}";
            string notes = string.IsNullOrWhiteSpace(info.Notes) ? "" : "\n\n" + (info.Notes.Length > 600 ? info.Notes[..600] : info.Notes);
            if (string.IsNullOrWhiteSpace(info.AssetUrl))
            {
                if (MessageBox.Show(this, $"发现新版本 {info.Tag}，但 release 没有 exe 附件。\n打开 GitHub 页面？{notes}",
                        "更新", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes && !string.IsNullOrWhiteSpace(info.HtmlUrl))
                    Process.Start(new ProcessStartInfo(info.HtmlUrl) { UseShellExecute = true });
                return;
            }

            if (MessageBox.Show(this, $"发现新版本 {info.Tag}（当前 v{UpdateService.CurrentVersion}）。\n是否下载并安装？{notes}",
                    "更新", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                if (status != null) status.Text = "已跳过本次更新";
                return;
            }

            if (status != null) status.Text = "下载中…";
            Mouse.OverrideCursor = Cursors.Wait;
            string file = await UpdateService.DownloadAsync(info.AssetUrl);
            Mouse.OverrideCursor = null;
            if (status != null) status.Text = "下载完成，等待重启";
            if (MessageBox.Show(this, "下载完成。现在关闭程序并替换为新版本？", "更新",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                UpdateService.ApplyAndRestart(file);
            }
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;
            if (status != null) status.Text = "检查失败";
            if (manual) MessageBox.Show(this, "检查更新失败：" + ex.Message, "更新", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _updating = false;
            Mouse.OverrideCursor = null;
        }
    }

    private void RunUiSelfCheck()
    {
        var lines = new List<string>();
        bool ok = true;
        try
        {
            var plan = Planner.Build(_st);
            bool hasBooks = _st.Library.Any(b => b.Enabled && b.Units.Count > 0);
            lines.Add($"书库：{_st.Library.Count} 本（启用 {_st.Library.Count(b => b.Enabled)}）");
            lines.Add($"计划：{plan.Weeks.Count} 周 / {plan.GrandTotalHours:0.#} 学时 / {plan.Days.Count} 个学习日");
            if (hasBooks)
            {
                double taskHours = plan.Days.Sum(d => d.TotalHours);
                lines.Add($"任务学时：{taskHours:0.#}（与计划相差 {Math.Abs(taskHours - plan.GrandTotalHours):0.#}）");
                if (plan.Weeks.Count == 0 || plan.Days.Count == 0) { ok = false; lines.Add("✗ 计划为空"); }
                if (Math.Abs(taskHours - plan.GrandTotalHours) > Math.Max(4, plan.GrandTotalHours * 0.02))
                { ok = false; lines.Add("✗ 任务学时与总学时偏差过大"); }
            }
            else
            {
                lines.Add("书库为空：计划应为 0 学时。");
                if (plan.GrandTotalHours != 0) { ok = false; lines.Add("✗ 空书库却生成了学时"); }
            }
            string prompt = AiService.SystemPrompt(_st, includePdf: false);
            if (!prompt.Contains(AiService.TodayText())) { ok = false; lines.Add("✗ AI 提示缺少日期"); }
            else lines.Add("✓ AI 提示包含今天日期");
            lines.Add($"文件：config.json {(File.Exists(Store.ConfigPath) ? "存在" : "缺失")}，学习书库.json {(File.Exists(Store.LibraryPath) ? "存在" : "缺失")}");
            lines.Add(ok ? "SELFTEST_OK" : "SELFTEST_FAIL");
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add("异常：" + ex.Message);
        }
        MessageBox.Show(this, string.Join("\n", lines), ok ? "自检通过" : "自检发现问题",
            MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void ApplyThemeChange(string accent = null, string background = null, bool? acrylic = null)
    {
        ReadConfig();
        if (accent != null) _st.Theme.Accent = accent;
        if (background != null) _st.Theme.Background = background;
        if (acrylic != null) _st.Theme.Acrylic = acrylic.Value;
        _st.Theme.Sanitize();
        Store.SaveState(_st);
        ApplyTheme();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            RebuildAll();
            ShowPage(7);
        }));
    }

    private bool ChooseBackgroundImage()
    {
        var dlg = new OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp" };
        if (dlg.ShowDialog(this) != true) return false;
        try
        {
            string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            if (ext == ".jpeg") ext = ".jpg";
            string name = "background" + ext;
            string dest = Path.Combine(Store.DataDir, name);
            DeleteThemeBackground();
            File.Copy(dlg.FileName, dest, true);
            _st.Theme.BackgroundImage = name;
            _st.Theme.UseImage = true;
            Store.SaveState(_st);
            ApplyTheme();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RebuildAll();
                ShowPage(7);
            }));
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "读取背景图片失败：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void DeleteThemeBackground()
    {
        try
        {
            string current = _st.Theme.BackgroundImage;
            if (string.IsNullOrWhiteSpace(current)) return;
            string p = Path.Combine(Store.DataDir, current);
            if (File.Exists(p)) File.Delete(p);
        }
        catch
        {
        }
    }

    // ───────────────────────── 进度 ─────────────────────────

    private void BuildProgressPage()
    {
        PageProgress.Children.Clear();
        if (!HasBooks)
        {
            PageProgress.Children.Add(BuildNoBooksCard());
            return;
        }
        var (done, total) = ProgressSummary();
        double pct = total > 0 ? done / total * 100 : 0;

        var summary = new StackPanel();
        summary.Children.Add(SectionHeader("总体完成度", "按勾选任务累计"));
        var big = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        big.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        big.ColumnDefinitions.Add(new ColumnDefinition());
        big.Children.Add(Txt($"{pct:0}%", 40, P.Accent.ToString(), FontWeights.Bold));
        var detail = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
        detail.Children.Add(Txt($"已完成 {done:0.#} 学时 / 计划 {total:0} 学时", 13, "#4A5470"));
        detail.Children.Add(M(Txt($"计划共 {_plan.Weeks.Count} 周，平均 {(_plan.Weeks.Count > 0 ? _plan.GrandTotalHours / _plan.Weeks.Count : 0):0.#} 学时/周", 11.5, "#8A91A6"), 4, 0));
        Grid.SetColumn(detail, 1);
        big.Children.Add(detail);
        summary.Children.Add(big);
        summary.Children.Add(M(Bar(pct / 100, P.Accent.ToString(), 10), 16, 0));
        PageProgress.Children.Add(Card(summary));

        var subjects = new StackPanel();
        subjects.Children.Add(SectionHeader("分科完成度", "已完成 / 计划"));
        foreach (var b in _st.Library.Where(b => b.Enabled))
        {
            double planned = _plan.BookTotalHours.GetValueOrDefault(b.Id);
            double d = 0;
            foreach (var day in _plan.Days)
            foreach (var t in day.Tasks.Where(t => t.BookId == b.Id && IsDone(t.Id)))
                d += t.Hours;

            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });

            var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = C(b.Color), VerticalAlignment = VerticalAlignment.Center });
            name.Children.Add(M(Txt(b.Name, 12, "#4A5470"), 0, 0, 8, 0));
            row.Children.Add(name);
            var bar = Bar(planned > 0 ? d / planned : 0, b.Color, 8);
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);
            var value = Txt($"{d:0.#} / {planned:0} h", 11.5, "#6B7385");
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 2);
            row.Children.Add(value);
            subjects.Children.Add(row);
        }
        PageProgress.Children.Add(Card(subjects));

        var weeksCard = new StackPanel();
        weeksCard.Children.Add(SectionHeader("最近 8 周", "计划 vs 实际"));
        var recent = _plan.Weeks.Where(w => w.Start <= DateTime.Today).TakeLast(8).ToList();
        if (recent.Count == 0)
            weeksCard.Children.Add(M(Txt("计划尚未开始；完成并勾选任务后，这里会按周统计。", 11.5, "#8A91A6"), 12, 0));
        foreach (var w in recent)
        {
            double d = 0;
            foreach (var day in _plan.Days.Where(dd => dd.Date >= w.Start && dd.Date <= w.End))
            foreach (var t in day.Tasks.Where(t => IsDone(t.Id)))
                d += t.Hours;

            var row = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.Children.Add(Txt($"第 {w.Index} 周", 11, "#4A5470", FontWeights.SemiBold));
            var dt = Txt($"{w.Start:MM.dd} – {w.End:MM.dd}", 10.5, "#9AA1B4");
            dt.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(dt, 1);
            row.Children.Add(dt);
            var bar = Bar(w.TotalHours > 0 ? d / w.TotalHours : 0, P.Accent.ToString(), 7);
            Grid.SetColumn(bar, 2);
            row.Children.Add(bar);
            var value = Txt($"{d:0.#} / {H(w.TotalHours)} h", 10.5, "#6B7385");
            value.HorizontalAlignment = HorizontalAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 3);
            row.Children.Add(value);
            weeksCard.Children.Add(row);
        }
        weeksCard.Children.Add(M(Txt("进度保存在 progress.json；换机时连同 config.json 一起复制即可。", 10.5, "#9AA1B4"), 16, 0));
        PageProgress.Children.Add(Card(weeksCard));
    }

    // ───────────────────────── 导出与工具 ─────────────────────────

    private void ExportCsv()
    {
        if (!HasBooks)
        {
            MessageBox.Show(this, "书库还是空的，先在「书库」添加书目再导出。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new SaveFileDialog { Filter = "CSV 文件|*.csv", FileName = $"学习计划_{DateTime.Now:yyyyMMdd}.csv" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, Export.BuildCsv(_plan), new UTF8Encoding(true));
            Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导出失败：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
    {
        if (!HasBooks)
        {
            MessageBox.Show(this, "书库还是空的，先在「书库」添加书目再导出计划表。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new SaveFileDialog { Filter = "HTML 文件|*.html", FileName = "学习计划表.html" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, Export.BuildHtml(_plan), new UTF8Encoding(true));
            Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导出失败：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnOpenData_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", Store.DataDir) { UseShellExecute = true });
    }

    public async void RunDialogTest(string dir)
    {
        var results = new List<string>();
        void Test(string name, Action open)
        {
            try
            {
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    var dlg = Application.Current.Windows.OfType<Window>().LastOrDefault(w => w != this);
                    dlg?.Close();
                };
                timer.Start();
                open();
                results.Add(name + " OK");
            }
            catch (Exception ex)
            {
                results.Add(name + " FAIL " + ex.Message);
            }
        }

        try
        {
            Directory.CreateDirectory(dir);
            await Task.Delay(600);
            ShowPage(4);
            Test("book", () => Dialogs.EditBook(this, _st.Library[0]));
            Test("course", () => Dialogs.EditCourse(this, new CourseEntry { Name = "测试课", Day = 1, Start = new TimeSpan(8, 0, 0), End = new TimeSpan(9, 40, 0) }));
            Test("holiday", () => Dialogs.EditHoliday(this, _st.Holidays[0]));
            Test("day", () => Dialogs.EditDay(this, new DateTime(2027, 2, 6), null));
            Test("text", () => Dialogs.EditText(this, "测试文本", "abc", false));
            Test("date", () => Dialogs.PickDate(this, DateTime.Today));
            Test("replan", () => Dialogs.ConfirmReplan(this, "测试摘要", new AiPlanDto
            {
                start = "2027-01-01",
                end = "2027-03-01",
                dailyHours = 5,
                holidayHours = 2,
                books = new List<AiBookDto> { new() { name = "数学", weight = 1, units = new List<AiUnitDto> { new() { title = "u1" } } } }
            }));

            _st.Theme.Accent = "#D6336C";
            ApplyThemeChange(accent: "#D6336C");
            await Task.Delay(900);
            results.Add("theme OK");
        }
        catch (Exception ex)
        {
            results.Add("EXCEPTION " + ex);
        }

        File.WriteAllText(Path.Combine(dir, "dialogtest.txt"), string.Join(Environment.NewLine, results));
        Close();
    }

    public async void RenderPages(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            await Task.Delay(700);
            for (int i = 0; i < 9; i++)
            {
                ShowPage(i);
                UpdateLayout();
                await Task.Delay(180);
                int w = Math.Max(1, (int)ActualWidth);
                int h = Math.Max(1, (int)ActualHeight);
                var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(this);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using var fs = File.Create(Path.Combine(dir, $"page{i}.png"));
                enc.Save(fs);

                if (i == 7 || i == 5)
                {
                    MainScroll.ScrollToVerticalOffset(620);
                    UpdateLayout();
                    await Task.Delay(150);
                    var bmp2 = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    bmp2.Render(this);
                    var enc2 = new PngBitmapEncoder();
                    enc2.Frames.Add(BitmapFrame.Create(bmp2));
                    using var fs2 = File.Create(Path.Combine(dir, $"page{i}_scrolled.png"));
                    enc2.Save(fs2);
                    MainScroll.ScrollToTop();
                }
            }
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); } catch { }
        }
        Close();
    }
}

