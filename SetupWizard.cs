using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace QiuZhenPlanner;

public sealed class SetupWizard : Window
{
    private readonly AppState _st;
    private int _step;
    private Grid _content;
    private TextBlock _stepLabel;
    private Button _back;
    private Button _next;
    private Button _skip;

    private string _goal;
    private DateTime _start;
    private DateTime _end;
    private double _hours;
    private double _holidayHours;
    private int _days;
    private bool _useSample;
    private string _key;
    private string _baseUrl;
    private string _model;
    private string _preset;
    private bool _web;
    private string _accent;
    private bool _acrylic;

    private static readonly string[] Accents = { "#3557D6", "#7C4DFF", "#0EA5A5", "#E8590C", "#D6336C", "#2F9E44", "#495057" };

    public SetupWizard(AppState st)
    {
        _st = st;
        _goal = string.IsNullOrWhiteSpace(st.Goal) ? "我的学习计划" : st.Goal;
        _start = st.Plan.Start;
        _end = st.Plan.End;
        _hours = st.Plan.DailyHours;
        _holidayHours = st.Plan.HolidayHours;
        _days = st.Plan.StudyDaysPerWeek;
        _useSample = Defaults.IsSampleLibrary(st.Library) || st.Library.Count == 0;
        _key = st.DeepSeek.ApiKey;
        _baseUrl = st.DeepSeek.BaseUrl;
        _model = st.DeepSeek.Model;
        _preset = st.DeepSeek.Preset;
        _web = st.DeepSeek.AllowWeb;
        _accent = st.Theme.Accent;
        _acrylic = st.Theme.Acrylic;

        Title = "首次配置 · 学习助手";
        Width = 760;
        Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xFB));
        FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        Icon = new BitmapImage(new Uri("pack://application:,,,/app.png"));

        var root = new Grid { Margin = new Thickness(26) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
        head.Children.Add(new TextBlock { Text = "先花一分钟配置", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x15, 0x1B, 0x2B)) });
        _stepLabel = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)), Margin = new Thickness(0, 6, 0, 0) };
        head.Children.Add(_stepLabel);
        root.Children.Add(head);

        var card = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(24),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE6, 0xEA, 0xF3)),
            BorderThickness = new Thickness(1)
        };
        _content = new Grid();
        card.Child = _content;
        Grid.SetRow(card, 1);
        root.Children.Add(card);

        var footer = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _skip = Ghost("跳过（用默认配置）");
        _skip.HorizontalAlignment = HorizontalAlignment.Left;
        _skip.Click += (s, e) => Finish(skip: true);
        footer.Children.Add(_skip);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _back = Ghost("上一步");
        _back.Margin = new Thickness(0, 0, 8, 0);
        _back.Click += (s, e) => { if (_step > 0) { _step--; BuildStep(); } };
        _next = new Button
        {
            Content = "下一步",
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(0x35, 0x57, 0xD6)),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(22, 10, 22, 10),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        _next.Click += (s, e) => Next();
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;
        BuildStep();
    }

    private Button Ghost(string text) => new()
    {
        Content = text,
        Background = Brushes.Transparent,
        BorderBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xE2, 0xEF)),
        BorderThickness = new Thickness(1),
        Padding = new Thickness(14, 8, 14, 8),
        FontSize = 12,
        Cursor = System.Windows.Input.Cursors.Hand
    };

    public void GoToStepForTest(int step)
    {
        _step = Math.Clamp(step, 0, 4);
        BuildStep();
    }

    public void AdvanceForTest()
    {
        if (_step < 4) Next();
    }

    private void BuildStep()
    {
        _content.Children.Clear();
        _stepLabel.Text = $"第 {_step + 1} / 5 步";
        _back.IsEnabled = _step > 0;
        _skip.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        _next.Content = _step == 4 ? "完成配置" : "下一步";

        switch (_step)
        {
            case 0: BuildWelcome(); break;
            case 1: BuildPlan(); break;
            case 2: BuildLibrary(); break;
            case 3: BuildAi(); break;
            default: BuildTheme(); break;
        }
    }

    private void BuildWelcome()
    {
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = "学习助手由书库驱动：先放书，再排计划。", FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        s.Children.Add(new TextBlock
        {
            Text = "接下来会问你计划目标、日期、书库、DeepSeek（可选）和主题。\n" +
                   "你也可以直接载入之前导出的 config.json，或跳过引导，之后在「配置」里改。",
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 21,
            Margin = new Thickness(0, 12, 0, 18)
        });

        var load = new Button
        {
            Content = "载入已有配置（config.json）…",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(16, 9, 16, 9),
            Background = new SolidColorBrush(Color.FromRgb(0xEE, 0xF3, 0xFF)),
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        load.Click += (s2, e) => LoadConfig();
        s.Children.Add(load);
        s.Children.Add(new TextBlock
        {
            Text = "载入后会复制配置、书库和背景图到本程序目录，并直接进入主界面。",
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB4)),
            Margin = new Thickness(0, 8, 0, 0)
        });
        _content.Children.Add(s);
    }

    private TextBox Input(string text) => new()
    {
        Text = text,
        FontSize = 12.5,
        Padding = new Thickness(8, 6, 8, 6),
        Margin = new Thickness(0, 0, 0, 10)
    };

    private void BuildPlan()
    {
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = "计划名称与节奏", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });

        s.Children.Add(Label("计划名称"));
        var goal = Input(_goal);
        s.Children.Add(goal);

        var dates = new Grid();
        dates.ColumnDefinitions.Add(new ColumnDefinition());
        dates.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        dates.ColumnDefinitions.Add(new ColumnDefinition());
        var d1 = new StackPanel();
        d1.Children.Add(Label("开始日期"));
        var start = new DatePicker { SelectedDate = _start };
        d1.Children.Add(start);
        var d2 = new StackPanel();
        d2.Children.Add(Label("结束日期"));
        var end = new DatePicker { SelectedDate = _end };
        d2.Children.Add(end);
        Grid.SetColumn(d2, 2);
        dates.Children.Add(d1);
        dates.Children.Add(d2);
        s.Children.Add(dates);

        var hoursLabel = new TextBlock { Text = $"{_hours:0.#} 小时/天", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x35, 0x57, 0xD6)) };
        var hours = new Slider { Minimum = 1, Maximum = 12, Value = _hours, TickFrequency = 0.5, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 0) };
        hours.ValueChanged += (s2, e) => hoursLabel.Text = $"{hours.Value:0.#} 小时/天";
        s.Children.Add(Label("每天学习时长"));
        s.Children.Add(hours);
        s.Children.Add(hoursLabel);

        var holidayLabel = new TextBlock { Text = $"{_holidayHours:0.#} 小时/天", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x35, 0x57, 0xD6)) };
        var holiday = new Slider { Minimum = 0, Maximum = 8, Value = _holidayHours, TickFrequency = 0.5, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 0) };
        holiday.ValueChanged += (s2, e) => holidayLabel.Text = $"{holiday.Value:0.#} 小时/天";
        s.Children.Add(Label("法定节假日（通常比平时短）"));
        s.Children.Add(holiday);
        s.Children.Add(holidayLabel);

        var daysBox = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        daysBox.Items.Add("5 天/周");
        daysBox.Items.Add("6 天/周");
        daysBox.Items.Add("7 天/周");
        daysBox.SelectedIndex = Math.Clamp(_days - 5, 0, 2);
        s.Children.Add(Label("每周学习天数"));
        s.Children.Add(daysBox);

        _content.Children.Add(s);
        Tag = (goal, start, end, hours, holiday, daysBox);
    }

    private TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)),
        Margin = new Thickness(0, 8, 0, 4)
    };

    private void BuildLibrary()
    {
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = "书库", FontSize = 16, FontWeight = FontWeights.SemiBold });
        s.Children.Add(new TextBlock
        {
            Text = "默认自带求真预科示例书库，进入主界面后就能看到计划；也可以清空，稍后自己添加或从 PDF 生成。",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 6, 0, 16)
        });
        string emptyText = _st.Library.Count > 0 && !Defaults.IsSampleLibrary(_st.Library)
            ? $"保留当前书库（{_st.Library.Count} 本）"
            : "先空着（稍后自己添加 / 从 PDF 生成）";
        var empty = new RadioButton { Content = emptyText, GroupName = "lib", IsChecked = !_useSample, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 10) };
        var sample = new RadioButton { Content = "载入求真预科示例书库（数学分析 / 代数 / 物理 / 英语 / 通识）", GroupName = "lib", IsChecked = _useSample, FontSize = 12.5 };
        s.Children.Add(empty);
        s.Children.Add(sample);
        s.Children.Add(new TextBlock
        {
            Text = "PDF 导入在进入主界面后，到「书库 → 从 PDF 生成书库」。",
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB4)),
            Margin = new Thickness(0, 14, 0, 0)
        });
        _content.Children.Add(s);
        Tag = (empty, sample);
    }

    private void BuildAi()
    {
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = "DeepSeek（可跳过）", FontSize = 16, FontWeight = FontWeights.SemiBold });
        s.Children.Add(new TextBlock
        {
            Text = "填了 Key 才能用 AI 聊天、PDF 拆书和重新规划；不填也能手动用书库排计划。",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 20,
            Margin = new Thickness(0, 6, 0, 12)
        });

        s.Children.Add(Label("API Key"));
        var key = new PasswordBox { Password = _key, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 10) };
        s.Children.Add(key);
        s.Children.Add(Label("Base URL"));
        var baseUrl = Input(_baseUrl);
        s.Children.Add(baseUrl);
        s.Children.Add(Label("模型"));
        var model = Input(_model);
        s.Children.Add(model);
        s.Children.Add(Label("助手预设"));
        var preset = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var p in AiService.Presets) preset.Items.Add(p.Name);
        int idx = Array.FindIndex(AiService.Presets, p => p.Id == _preset);
        preset.SelectedIndex = idx < 0 ? 0 : idx;
        s.Children.Add(preset);
        var web = new CheckBox { Content = "允许联网（搜索 / 抓取链接）", IsChecked = _web, FontSize = 12, Margin = new Thickness(0, 12, 0, 0) };
        s.Children.Add(web);

        _content.Children.Add(s);
        Tag = (key, baseUrl, model, preset, web);
    }

    private void BuildTheme()
    {
        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = "主题", FontSize = 16, FontWeight = FontWeights.SemiBold });
        s.Children.Add(new TextBlock { Text = "主题色", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85)), Margin = new Thickness(0, 12, 0, 6) });
        var swatches = new WrapPanel();
        foreach (var hex in Accents)
        {
            var color = hex;
            var b = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(2),
                BorderBrush = string.Equals(hex, _accent, StringComparison.OrdinalIgnoreCase) ? new SolidColorBrush(Color.FromRgb(0x15, 0x1B, 0x2B)) : Brushes.Transparent,
                Tag = hex
            };
            b.MouseLeftButtonUp += (s2, e) =>
            {
                _accent = (string)((Border)s2).Tag;
                foreach (var child in swatches.Children.OfType<Border>())
                    child.BorderBrush = (string)child.Tag == _accent ? new SolidColorBrush(Color.FromRgb(0x15, 0x1B, 0x2B)) : Brushes.Transparent;
            };
            swatches.Children.Add(b);
        }
        s.Children.Add(swatches);
        var acrylic = new CheckBox { Content = "亚克力材质（半透明卡片）", IsChecked = _acrylic, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) };
        s.Children.Add(acrylic);
        s.Children.Add(new TextBlock
        {
            Text = "背景图和更多颜色可以在进入主界面后到「配置 → 主题与背景」改。",
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xB4)),
            Margin = new Thickness(0, 14, 0, 0)
        });
        _content.Children.Add(s);
        Tag = acrylic;
    }

    private void Next()
    {
        if (_step == 1 && Tag is ValueTuple<TextBox, DatePicker, DatePicker, Slider, Slider, ComboBox> plan)
        {
            _goal = string.IsNullOrWhiteSpace(plan.Item1.Text) ? "我的学习计划" : plan.Item1.Text.Trim();
            _start = plan.Item2.SelectedDate ?? _start;
            _end = plan.Item3.SelectedDate ?? _end;
            _hours = plan.Item4.Value;
            _holidayHours = plan.Item5.Value;
            _days = plan.Item6.SelectedIndex + 5;
            if (_end <= _start) _end = _start.AddDays(120);
        }
        else if (_step == 2 && Tag is ValueTuple<RadioButton, RadioButton> lib)
        {
            _useSample = lib.Item2.IsChecked == true;
        }
        else if (_step == 3 && Tag is ValueTuple<PasswordBox, TextBox, TextBox, ComboBox, CheckBox> ai)
        {
            _key = ai.Item1.Password.Trim();
            _baseUrl = ai.Item2.Text.Trim();
            _model = ai.Item3.Text.Trim();
            _preset = AiService.Presets[Math.Max(0, ai.Item4.SelectedIndex)].Id;
            _web = ai.Item5.IsChecked == true;
        }
        else if (_step == 4 && Tag is CheckBox acrylic)
        {
            _acrylic = acrylic.IsChecked == true;
            Finish(false);
            return;
        }

        _step++;
        BuildStep();
    }

    private void Finish(bool skip)
    {
        if (!skip)
        {
            _st.Goal = _goal;
            _st.Plan.Start = _start.Date;
            _st.Plan.End = _end.Date;
            _st.Plan.Phase2Start = _start.Date.AddDays(Math.Max(30, (int)((_end - _start).TotalDays * 0.42)));
            _st.Plan.Phase3Start = _start.Date.AddDays(Math.Max(70, (int)((_end - _start).TotalDays * 0.78)));
            _st.Plan.DailyHours = _hours;
            _st.Plan.HolidayHours = _holidayHours;
            _st.Plan.StudyDaysPerWeek = _days;
            _st.Plan.Sanitize();
            _st.DeepSeek.ApiKey = _key;
            _st.DeepSeek.BaseUrl = _baseUrl;
            _st.DeepSeek.Model = _model;
            _st.DeepSeek.Preset = _preset;
            _st.DeepSeek.AllowWeb = _web;
            _st.DeepSeek.Sanitize();
            _st.Theme.Accent = _accent;
            _st.Theme.Acrylic = _acrylic;
            _st.Theme.Sanitize();
            if (_useSample)
            {
                if (!Defaults.IsSampleLibrary(_st.Library)) _st.Library = Defaults.Library();
            }
            else if (Defaults.IsSampleLibrary(_st.Library))
            {
                _st.Library.Clear();
            }
        }
        _st.SetupCompleted = true;
        _st.Sanitize();
        Store.SaveState(_st);
        DialogResult = true;
        Close();
    }

    private void LoadConfig()
    {
        if (ImportConfig(this))
        {
            DialogResult = true;
            Close();
        }
    }

    public static bool ImportConfig(Window owner)
    {
        var dlg = new OpenFileDialog { Filter = "配置文件|config.json;*.json", Title = "选择之前导出的 config.json" };
        if (dlg.ShowDialog(owner) != true) return false;
        try
        {
            string srcDir = Path.GetDirectoryName(dlg.FileName) ?? Store.DataDir;
            File.Copy(dlg.FileName, Store.ConfigPath, true);

            string srcLib = Path.Combine(srcDir, "配置", "学习书库.json");
            Directory.CreateDirectory(Store.ConfigDir);
            if (File.Exists(srcLib)) File.Copy(srcLib, Store.LibraryPath, true);

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(dlg.FileName));
                if (doc.RootElement.TryGetProperty("Theme", out var theme) &&
                    theme.TryGetProperty("BackgroundImage", out var bg))
                {
                    string file = bg.GetString() ?? "";
                    if (!string.IsNullOrWhiteSpace(file))
                    {
                        string from = Path.Combine(srcDir, file);
                        if (File.Exists(from)) File.Copy(from, Path.Combine(Store.DataDir, file), true);
                    }
                }
            }
            catch
            {
            }

            var loaded = Store.LoadState();
            loaded.SetupCompleted = true;
            Store.SaveState(loaded);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "载入配置失败：" + ex.Message, "配置", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }
}
