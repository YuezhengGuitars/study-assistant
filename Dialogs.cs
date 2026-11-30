using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace QiuZhenPlanner;

public static class Dialogs
{
    private static Window Base(string title, double w, double h, Window owner)
    {
        return new Window
        {
            Title = title,
            Width = w,
            Height = h,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = ThemeManager.Brush(ThemeManager.P.Page),
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI"),
            Icon = owner?.Icon
        };
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = ThemeManager.Brush("#6B7385"),
        Margin = new Thickness(0, 10, 0, 5)
    };

    private static TextBox Input(string text = "") => new()
    {
        Text = text,
        FontSize = 12.5,
        Padding = new Thickness(8, 6, 8, 6),
        Margin = new Thickness(0, 0, 0, 4)
    };

    private static Button Primary(string text) => new()
    {
        Content = text,
        Style = (Style)Application.Current.FindResource("PrimaryButton"),
        HorizontalAlignment = HorizontalAlignment.Right,
        MinWidth = 92
    };

    private static Button Ghost(string text) => new()
    {
        Content = text,
        Style = (Style)Application.Current.FindResource("GhostButton"),
        HorizontalAlignment = HorizontalAlignment.Right,
        MinWidth = 80
    };

    public static BookSubject EditBook(Window owner, BookSubject src)
    {
        var w = Base(src == null ? "添加科目" : "编辑科目", 620, 700, owner);
        var root = new StackPanel { Margin = new Thickness(22) };

        var name = Input(src?.Name ?? "");
        name.Text = src?.Name ?? "";
        root.Children.Add(Label("科目名称"));
        root.Children.Add(name);

        string color = src?.Color ?? "#2F6BFF";
        root.Children.Add(Label("颜色"));
        var colors = new[] { "#2F6BFF", "#7C4DFF", "#F59E0B", "#10B981", "#EC4899", "#0EA5A5", "#E8590C", "#64748B" };
        var swatches = new WrapPanel();
        var swatchBorders = new List<Border>();
        foreach (var c in colors)
        {
            var b = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(8),
                Background = ThemeManager.Brush(c),
                Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = c
            };
            b.MouseLeftButtonUp += (s, e) =>
            {
                color = (string)((Border)s).Tag;
                foreach (var x in swatchBorders)
                    x.BorderBrush = x.Tag as string == color ? ThemeManager.Brush(ThemeManager.P.Accent) : Brushes.Transparent;
            };
            swatchBorders.Add(b);
            swatches.Children.Add(b);
        }
        foreach (var b in swatchBorders)
            b.BorderBrush = (string)b.Tag == color ? ThemeManager.Brush(ThemeManager.P.Accent) : Brushes.Transparent;
        root.Children.Add(swatches);

        root.Children.Add(Label("权重（占总学习时间的比例，程序会自动归一化）"));
        var weightLabel = new TextBlock
        {
            Text = $"{(src?.Weight ?? 0.2) * 100:0}%",
            FontSize = 12,
            Foreground = ThemeManager.Brush(ThemeManager.P.Accent),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var slider = new Slider { Minimum = 0, Maximum = 0.6, Value = src?.Weight ?? 0.2, TickFrequency = 0.01, Margin = new Thickness(0, 0, 0, 2) };
        slider.ValueChanged += (s, e) => weightLabel.Text = $"{slider.Value * 100:0}%";
        var weightRow = new Grid();
        weightRow.ColumnDefinitions.Add(new ColumnDefinition());
        weightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        weightRow.Children.Add(slider);
        Grid.SetColumn(weightLabel, 1);
        weightRow.Children.Add(weightLabel);
        root.Children.Add(weightRow);

        root.Children.Add(Label("关联 PDF（可选，书库里会显示「打开 PDF」）"));
        var pdfRow = new Grid();
        pdfRow.ColumnDefinitions.Add(new ColumnDefinition());
        pdfRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pdfRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var pdfBox = Input(src?.PdfPath ?? "");
        pdfBox.Margin = new Thickness(0, 0, 8, 0);
        bool pdfCleared = false;
        pdfRow.Children.Add(pdfBox);
        var pdfPick = Ghost("选择…");
        pdfPick.Margin = new Thickness(0, 0, 8, 0);
        pdfPick.Click += (s, e) =>
        {
            var dlg = new OpenFileDialog { Filter = "PDF|*.pdf", Title = "选择这本书对应的 PDF" };
            if (dlg.ShowDialog(w) == true) { pdfBox.Text = dlg.FileName; pdfCleared = false; }
        };
        Grid.SetColumn(pdfPick, 1);
        pdfRow.Children.Add(pdfPick);
        var pdfClear = Ghost("清除");
        pdfClear.Click += (s, e) => { pdfBox.Text = ""; pdfCleared = true; };
        Grid.SetColumn(pdfClear, 2);
        pdfRow.Children.Add(pdfClear);
        root.Children.Add(pdfRow);
        root.Children.Add(new TextBlock
        {
            Text = "只在书库里记录路径，不会复制 PDF；文件移动后可以重新关联。",
            FontSize = 10.5,
            Foreground = ThemeManager.Brush("#9AA1B4"),
            Margin = new Thickness(0, 4, 0, 0)
        });

        root.Children.Add(Label("单元列表（每行：标题 | 说明 | 阶段 1/2/3，阶段可留空）"));
        var units = new TextBox
        {
            Height = 300,
            AcceptsReturn = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Padding = new Thickness(8)
        };
        units.Text = string.Join("\n", (src?.Units ?? new List<BookUnit>()).Select(u =>
            $"{u.Title} | {u.Detail} | {(u.Phase >= 0 ? (u.Phase + 1).ToString() : "")}"));
        root.Children.Add(units);
        root.Children.Add(new TextBlock
        {
            Text = "示例：第 3 章 环与域 | 李文威第 3 章 + 习题 | 1",
            FontSize = 10.5,
            Foreground = ThemeManager.Brush("#9AA1B4"),
            Margin = new Thickness(0, 6, 0, 0)
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("保存");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        w.Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        BookSubject result = null;

        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                MessageBox.Show(w, "请填写科目名称。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var list = new List<BookUnit>();
            foreach (var line in units.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                string title = parts[0].Trim();
                if (title.Length == 0) continue;
                string detail = parts.Length > 1 ? parts[1].Trim() : "";
                int phase = -1;
                if (parts.Length > 2)
                {
                    var pt = parts[2].Trim();
                    if (pt == "1" || pt == "2" || pt == "3") phase = int.Parse(pt) - 1;
                }
                list.Add(new BookUnit { Title = title, Detail = detail, Phase = phase });
            }

            string pdfPath = pdfBox.Text.Trim();
            result = new BookSubject
            {
                Id = src?.Id ?? Guid.NewGuid().ToString("N")[..8],
                Name = name.Text.Trim(),
                Color = color,
                Weight = slider.Value,
                Enabled = src?.Enabled ?? true,
                SourcePdf = pdfPath.Length > 0 ? Path.GetFileName(pdfPath) : (pdfCleared ? "" : (src?.SourcePdf ?? "")),
                PdfPath = pdfPath,
                Units = list
            };
            w.DialogResult = true;
            w.Close();
        };

        w.ShowDialog();
        return result;
    }

    public static CourseEntry EditCourse(Window owner, CourseEntry src)
    {
        var w = Base(src == null ? "添加课程" : "编辑课程", 460, 480, owner);
        var root = new StackPanel { Margin = new Thickness(22) };

        var name = Input(src?.Name ?? "");
        var room = Input(src?.Room ?? "");
        var teacher = Input(src?.Teacher ?? "");
        var day = new ComboBox { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var d in new[] { "周一", "周二", "周三", "周四", "周五", "周六", "周日" }) day.Items.Add(d);
        day.SelectedIndex = src?.Day ?? 0;
        var start = Input(src != null ? src.Start.ToString(@"hh\:mm") : "08:00");
        var end = Input(src != null ? src.End.ToString(@"hh\:mm") : "09:40");

        root.Children.Add(Label("课程名称")); root.Children.Add(name);
        root.Children.Add(Label("星期")); root.Children.Add(day);
        var times = new Grid();
        times.ColumnDefinitions.Add(new ColumnDefinition());
        times.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        times.ColumnDefinitions.Add(new ColumnDefinition());
        var s1 = new StackPanel(); s1.Children.Add(Label("开始（HH:MM）")); s1.Children.Add(start);
        var s2 = new StackPanel(); s2.Children.Add(Label("结束（HH:MM）")); s2.Children.Add(end);
        Grid.SetColumn(s2, 2);
        times.Children.Add(s1); times.Children.Add(s2);
        root.Children.Add(times);
        root.Children.Add(Label("教室")); root.Children.Add(room);
        root.Children.Add(Label("教师（可选）")); root.Children.Add(teacher);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("保存");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        root.Children.Add(buttons);
        w.Content = root;

        CourseEntry result = null;
        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) =>
        {
            var st = AiService.ParseTime(start.Text);
            var en = AiService.ParseTime(end.Text);
            if (string.IsNullOrWhiteSpace(name.Text) || st == null)
            {
                MessageBox.Show(w, "请填写课程名称，并用 HH:MM 填写开始时间。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (en == null || en <= st) en = st.Value.Add(TimeSpan.FromMinutes(90));
            result = new CourseEntry
            {
                Id = src?.Id ?? Guid.NewGuid().ToString("N")[..8],
                Name = name.Text.Trim(),
                Room = room.Text.Trim(),
                Teacher = teacher.Text.Trim(),
                Day = day.SelectedIndex,
                Start = st.Value,
                End = en.Value
            };
            w.Close();
        };
        w.ShowDialog();
        return result;
    }

    public static Holiday EditHoliday(Window owner, Holiday src)
    {
        var w = Base(src == null ? "添加节假日" : "编辑节假日", 460, 440, owner);
        var root = new StackPanel { Margin = new Thickness(22) };
        var name = Input(src?.Name ?? "自定义假期");
        var start = new DatePicker { SelectedDate = src?.Start ?? DateTime.Today, Margin = new Thickness(0, 0, 0, 4) };
        var end = new DatePicker { SelectedDate = src?.End ?? DateTime.Today, Margin = new Thickness(0, 0, 0, 4) };
        var makeup = new CheckBox { Content = "这是调休上班日（按正常学习日）", IsChecked = src?.Makeup ?? false, Margin = new Thickness(0, 8, 0, 0) };

        root.Children.Add(Label("名称")); root.Children.Add(name);
        root.Children.Add(Label("开始日期")); root.Children.Add(start);
        root.Children.Add(Label("结束日期")); root.Children.Add(end);
        root.Children.Add(makeup);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("保存");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        root.Children.Add(buttons);
        w.Content = root;

        Holiday result = null;
        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || start.SelectedDate == null || end.SelectedDate == null)
            {
                MessageBox.Show(w, "请填写名称并选择日期。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var a = start.SelectedDate.Value.Date;
            var b = end.SelectedDate.Value.Date;
            if (b < a) b = a;
            result = new Holiday
            {
                Id = src?.Id ?? Guid.NewGuid().ToString("N")[..8],
                Name = name.Text.Trim(),
                Start = a,
                End = b,
                Makeup = makeup.IsChecked == true
            };
            w.Close();
        };
        w.ShowDialog();
        return result;
    }

    public static (bool Ok, bool Remove, DayOverride Value) EditDay(Window owner, DateTime date, DayOverride src)
    {
        var w = Base("自定义这一天", 440, 460, owner);
        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(new TextBlock
        {
            Text = $"{date:yyyy年M月d日} {WeekdayCn(date)}",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeManager.Brush("#151B2B")
        });
        var study = new CheckBox { Content = "这一天安排学习", IsChecked = src?.Study ?? true, Margin = new Thickness(0, 14, 0, 0) };
        var hours = Input(src?.Hours?.ToString("0.#") ?? "");
        var note = Input(src?.Note ?? "");
        root.Children.Add(study);
        root.Children.Add(Label("学习时长（小时，留空表示用默认值）"));
        root.Children.Add(hours);
        root.Children.Add(Label("备注"));
        root.Children.Add(note);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var remove = Ghost("清除覆盖");
        var cancel = Ghost("取消");
        var ok = Primary("保存");
        buttons.Children.Add(remove);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        root.Children.Add(buttons);
        w.Content = root;

        bool removed = false;
        bool confirmed = false;
        DayOverride result = null;

        cancel.Click += (s, e) => w.Close();
        remove.Click += (s, e) => { removed = true; w.Close(); };
        ok.Click += (s, e) =>
        {
            double? h = null;
            if (!string.IsNullOrWhiteSpace(hours.Text))
            {
                if (!double.TryParse(hours.Text.Trim(), out var v) || v < 0 || v > 16)
                {
                    MessageBox.Show(w, "学习时长请填 0–16 之间的数字。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                h = v;
            }
            result = new DayOverride { Study = study.IsChecked == true, Hours = h, Note = note.Text.Trim() };
            confirmed = true;
            w.Close();
        };

        w.ShowDialog();
        return (confirmed, removed, result);
    }

    public static DateTime? PickDate(Window owner, DateTime initial)
    {
        var w = Base("选择日期", 360, 250, owner);
        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(Label("日期"));
        var dp = new DatePicker { SelectedDate = initial };
        root.Children.Add(dp);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("确定");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        root.Children.Add(buttons);
        w.Content = root;

        DateTime? result = null;
        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) => { if (dp.SelectedDate != null) result = dp.SelectedDate; w.Close(); };
        w.ShowDialog();
        return result;
    }

    public static string EditText(Window owner, string title, string text, bool readOnly = false)
    {
        var w = Base(title, 700, 620, owner);
        var root = new DockPanel { Margin = new Thickness(20) };
        var box = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            IsReadOnly = readOnly,
            Padding = new Thickness(10)
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("确定");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(box);
        w.Content = root;

        string result = null;
        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) => { result = box.Text; w.Close(); };
        w.ShowDialog();
        return result;
    }

    public static bool ConfirmReplan(Window owner, string summary, AiPlanDto plan)
    {
        var w = Base("AI 重新规划 · 预览", 760, 700, owner);
        var root = new DockPanel { Margin = new Thickness(22) };
        var info = new StackPanel();
        info.Children.Add(new TextBlock
        {
            Text = "DeepSeek 给出了新的计划，应用后会覆盖当前的日期、阶段与书库（进度记录保留但可能对不上）。",
            FontSize = 12,
            Foreground = ThemeManager.Brush("#B45309"),
            TextWrapping = TextWrapping.Wrap
        });
        info.Children.Add(new TextBlock
        {
            Text = summary ?? "",
            FontSize = 13,
            Margin = new Thickness(0, 12, 0, 12),
            TextWrapping = TextWrapping.Wrap
        });

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"计划：{plan.start} – {plan.end}");
        sb.AppendLine($"阶段切分：{plan.phase2Start} / {plan.phase3Start}   每天 {plan.dailyHours:0.#} h，节假日 {plan.holidayHours:0.#} h");
        sb.AppendLine();
        sb.AppendLine("书目：");
        foreach (var b in plan.books ?? new List<AiBookDto>())
        {
            sb.AppendLine($"· {b.name}（权重 {b.weight:0.00}，{b.units?.Count ?? 0} 个单元）");
            foreach (var u in (b.units ?? new List<AiUnitDto>()).Take(6))
                sb.AppendLine($"    - {u.title}");
            if ((b.units?.Count ?? 0) > 6) sb.AppendLine("    …");
        }
        var detail = new TextBox
        {
            Text = sb.ToString(),
            IsReadOnly = true,
            AcceptsReturn = true,
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(10),
            Background = ThemeManager.Brush(ThemeManager.P.Acrylic ? Color.FromArgb(0xF2, 255, 255, 255) : Colors.White)
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("应用这份计划");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(info, Dock.Top);
        root.Children.Add(buttons);
        root.Children.Add(info);
        root.Children.Add(detail);
        w.Content = root;

        bool apply = false;
        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) => { apply = true; w.Close(); };
        w.ShowDialog();
        return apply;
    }

    public static bool ConfirmBooks(Window owner, string summary, List<AiBookDto> books)
    {
        var w = Base("PDF 生成书库 · 预览", 760, 700, owner);
        var root = new DockPanel { Margin = new Thickness(22) };
        var info = new StackPanel();
        info.Children.Add(new TextBlock
        {
            Text = $"将根据 PDF 新增或更新 {books.Count} 本书；应用后会立即重新生成计划。",
            FontSize = 12,
            Foreground = ThemeManager.Brush("#B45309"),
            TextWrapping = TextWrapping.Wrap
        });
        info.Children.Add(new TextBlock
        {
            Text = summary ?? "",
            FontSize = 13,
            Margin = new Thickness(0, 10, 0, 10),
            TextWrapping = TextWrapping.Wrap
        });

        var sb = new System.Text.StringBuilder();
        foreach (var b in books)
        {
            sb.AppendLine($"· {b.name}  权重 {b.weight:0.00}  {b.units?.Count ?? 0} 个单元");
            foreach (var u in (b.units ?? new List<AiUnitDto>()).Take(10))
                sb.AppendLine($"    - {u.title}{(u.phase is int p ? $"（阶段 {p + 1}）" : "")}");
            if ((b.units?.Count ?? 0) > 10) sb.AppendLine("    …");
            sb.AppendLine();
        }
        var detail = new TextBox
        {
            Text = sb.ToString(),
            IsReadOnly = true,
            AcceptsReturn = true,
            FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(10),
            Background = ThemeManager.Brush(Color.FromArgb(0xF2, 255, 255, 255))
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = Ghost("取消");
        var ok = Primary("应用并生成计划");
        buttons.Children.Add(cancel);
        buttons.Children.Add(new Border { Width = 8 });
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(info, Dock.Top);
        root.Children.Add(buttons);
        root.Children.Add(info);
        root.Children.Add(detail);
        w.Content = root;

        bool apply = false;
        cancel.Click += (s, e) => w.Close();
        ok.Click += (s, e) => { apply = true; w.Close(); };
        w.ShowDialog();
        return apply;
    }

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
}
