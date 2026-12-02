using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace QiuZhenPlanner;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Store.Init();
        bool cli = e.Args.Length > 0;

        DispatcherUnhandledException += (s, args) =>
        {
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "crash.txt"), args.Exception.ToString()); } catch { }
            if (!cli) MessageBox.Show(args.Exception.Message, "程序错误");
            args.Handled = false;
        };
        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "crash.txt"), args.ExceptionObject.ToString()); } catch { }
        };

        if (e.Args.Length >= 1 && e.Args[0] == "--init")
        {
            Store.SaveState(Defaults.NewState());
            Shutdown(0);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--export")
        {
            var st = Store.LoadState();
            var plan = Planner.Build(st);
            File.WriteAllText(e.Args[1], Export.BuildHtml(plan), new UTF8Encoding(true));
            Shutdown(0);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--csv")
        {
            var st = Store.LoadState();
            var plan = Planner.Build(st);
            File.WriteAllText(e.Args[1], Export.BuildCsv(plan), new UTF8Encoding(true));
            Shutdown(0);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--aitest")
        {
            RunAiTest(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--webtest")
        {
            RunWebTest(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--contexttest")
        {
            try
            {
                var st = Defaults.NewState();
                st.Library = Defaults.Library();
                st.Library[0].PdfPath = e.Args[1];
                st.Library[0].Name = "测试书";
                var ctx = PdfService.LibraryContext(st);
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "contexttest.txt"),
                    $"len={ctx.Length}\n{ctx}");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "contexttest.txt"), ex.ToString());
                Shutdown(1);
            }
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--aithinktest")
        {
            var winThink = new MainWindow();
            MainWindow = winThink;
            winThink.Show();
            winThink.RunAiThinkTest(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--busytest")
        {
            var winBusy = new MainWindow();
            MainWindow = winBusy;
            winBusy.Show();
            winBusy.RunBusyTest(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--applyupdatetest")
        {
            try
            {
                UpdateService.ApplyAndRestart(e.Args[1]);
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "update.log"), ex.ToString()); } catch { }
                Shutdown(1);
            }
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--wizardtest")
        {
            RunWizardTest(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--pdftest")
        {
            try
            {
                var d = PdfService.Extract(e.Args[1]);
                var report = new System.Text.StringBuilder();
                report.AppendLine($"file={d.FileName}");
                report.AppendLine($"title={d.Title}");
                report.AppendLine($"author={d.Author}");
                report.AppendLine($"pages={d.Pages}");
                report.AppendLine($"toc={d.Toc.Count}");
                foreach (var t in d.Toc.Take(15)) report.AppendLine("  " + t);
                report.AppendLine($"text_len={d.Text.Length}");
                if (d.Text.Length > 0) report.AppendLine(d.Text[..Math.Min(300, d.Text.Length)]);
                var local = PdfService.LocalFallback(new[] { d });
                report.AppendLine($"local_books={local.Count} units={(local.Count > 0 ? local[0].Units.Count : 0)}");
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "pdfdigest.txt"), report.ToString());
                Shutdown(0);
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "pdfdigest.txt"), ex.ToString());
                Shutdown(1);
            }
            return;
        }

        if (e.Args.Length >= 1 && e.Args[0] == "--selftest")
        {
            RunSelfTest();
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--ocrtest")
        {
            RunOcrTest(e.Args[1]);
            return;
        }

        if (e.Args.Length >= 2 && e.Args[0] == "--dialogtest")
        {
            var win2 = new MainWindow();
            MainWindow = win2;
            win2.Show();
            win2.RunDialogTest(e.Args[1]);
            return;
        }

        bool isRender = e.Args.Length >= 2 && e.Args[0] == "--render";
        if (!isRender)
        {
            var boot = Store.LoadState();
            if (!boot.SetupCompleted)
            {
                var wizard = new SetupWizard(boot);
                if (wizard.ShowDialog() != true)
                {
                    Shutdown();
                    return;
                }
            }
        }

        var win = new MainWindow();
        MainWindow = win;
        win.Show();

        if (isRender)
        {
            win.RenderPages(e.Args[1]);
        }
    }

    private async void RunWizardTest(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var wiz = new SetupWizard(Defaults.NewState());
            wiz.Show();
            await Task.Delay(500);
            for (int i = 0; i < 5; i++)
            {
                if (i > 0) wiz.AdvanceForTest();
                await Task.Delay(150);
                wiz.UpdateLayout();
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    Math.Max(1, (int)wiz.ActualWidth), Math.Max(1, (int)wiz.ActualHeight), 96, 96,
                    System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(wiz);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var fs = File.Create(Path.Combine(dir, $"wizard{i}.png"));
                enc.Save(fs);
            }
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); } catch { }
        }
        Shutdown(0);
    }

    private async void RunWebTest(string query)
    {
        try
        {
            var results = await WebSearch.SearchAsync(query, 6);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("query=" + query);
            sb.AppendLine("count=" + results.Count);
            sb.AppendLine(WebSearch.FormatResults(results));
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "websearch.txt"), sb.ToString());
            Shutdown(0);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "websearch.txt"), ex.ToString()); } catch { }
            Shutdown(1);
        }
    }

    private async void RunAiTest(string key)
    {
        string report;
        try
        {
            var settings = new DeepSeekSettings { ApiKey = key, BaseUrl = "https://api.deepseek.com", Model = "deepseek-chat" };
            await new DeepSeekClient().TestAsync(settings);
            report = "AI_TEST_OK";
        }
        catch (Exception ex)
        {
            report = "AI_TEST_FAIL: " + ex.Message;
        }
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "aitest.txt"), report);
        Shutdown(0);
    }

    private void RunSelfTest()
    {
        var lines = new System.Collections.Generic.List<string>();
        bool ok = true;
        try
        {
            var st = Store.LoadState();
            if (!st.Library.Any(b => b.Enabled && b.Units.Count > 0))
            {
                var emptyPlan = Planner.Build(st);
                lines.Add($"empty_library_weeks={emptyPlan.Weeks.Count}");
                lines.Add($"empty_library_hours={emptyPlan.GrandTotalHours:0.##}");
                if (emptyPlan.Weeks.Count == 0 || emptyPlan.GrandTotalHours != 0 || emptyPlan.Days.Count != 0)
                { ok = false; lines.Add("EMPTY_LIBRARY_PLAN_FAIL"); }
                st.Library = Defaults.Library();
                st.Sanitize();
                lines.Add("loaded_sample_library_for_tests");
            }

            var plan = Planner.Build(st);
            lines.Add($"weeks={plan.Weeks.Count}");
            lines.Add($"hours={plan.GrandTotalHours:0.##}");
            lines.Add($"days={plan.Days.Count}");
            lines.Add($"tasks={plan.Days.Sum(d => d.Tasks.Count)}");
            lines.Add($"holiday_days={plan.HolidayDays}");
            double taskHours = plan.Days.Sum(d => d.TotalHours);
            lines.Add($"task_hours={taskHours:0.##}");
            if (Math.Abs(taskHours - plan.GrandTotalHours) > Math.Max(4, plan.GrandTotalHours * 0.02))
            { ok = false; lines.Add($"TASK_HOURS_MISMATCH {taskHours:0.#} vs {plan.GrandTotalHours:0.#}"); }

            var courseJson = """{"courses":[{"name":"数学分析","day":"周一","start":"08:00","end":"09:40","room":"三教2101"}]}""";
            var parsedCourses = AiService.ToCourses(System.Text.Json.JsonSerializer.Deserialize<AiCoursesDto>(courseJson,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
            if (parsedCourses.Count != 1 || parsedCourses[0].Day != 0) { ok = false; lines.Add("AI_COURSE_PARSE_FAIL"); }

            var planJson = """
{"summary":"test","plan":{"start":"2027-01-04","end":"2027-06-20","phase2Start":"2027-02-22","phase3Start":"2027-05-01","dailyHours":5,"holidayHours":1.5,"studyDaysPerWeek":6,"restDay":0,"phases":[{"name":"A","focus":"a"},{"name":"B","focus":"b"},{"name":"C","focus":"c"}],"books":[{"name":"数学分析","weight":0.6,"units":[{"title":"u1","detail":"d1","phase":0},{"title":"u2","detail":"d2","phase":1}]},{"name":"英语阅读","weight":0.4,"units":[{"title":"e1","detail":"ed","phase":0}]}]}}
""";
            var planDto = System.Text.Json.JsonSerializer.Deserialize<AiPlanEnvelope>(planJson,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (planDto?.plan?.books == null || planDto.plan.books.Count != 2 || planDto.plan.dailyHours != 5)
            { ok = false; lines.Add("AI_PLAN_PARSE_FAIL"); }

            if (plan.Weeks.Count == 0 || plan.Days.Count == 0) { ok = false; lines.Add("EMPTY_PLAN"); }
            foreach (var w in plan.Weeks)
            {
                if (w.TotalHours < 0) { ok = false; lines.Add($"NEG_WEEK {w.Index}"); }
                foreach (var kv in w.Hours)
                    if (kv.Value < 0) { ok = false; lines.Add($"NEG_HOURS {w.Index} {kv.Key}"); }
            }
            foreach (var d in plan.Days)
            {
                if (d.Tasks.Count == 0) { ok = false; lines.Add($"EMPTY_DAY {d.Date:yyyy-MM-dd}"); }
                if (d.TotalHours > st.Plan.DailyHours + 3) { ok = false; lines.Add($"OVER_DAY {d.Date:yyyy-MM-dd} {d.TotalHours:0.#}"); }
                if (d.Hours <= 0) { ok = false; lines.Add($"ZERO_DAY {d.Date:yyyy-MM-dd}"); }
            }
            if (plan.Phases.Sum(p => p.Weeks) != plan.Weeks.Count) { ok = false; lines.Add("PHASE_WEEKS_MISMATCH"); }

            // 节假日逻辑
            var spring = new DateTime(2027, 2, 6);
            var info = Planner.DayInfo(st, spring);
            lines.Add($"spring_festival_hours={info.Hours:0.#}");
            if (Math.Abs(info.Hours - st.Plan.HolidayHours) > 0.01) { ok = false; lines.Add("HOLIDAY_HOURS_FAIL"); }
            if (info.Holiday == null) { ok = false; lines.Add("HOLIDAY_MISS"); }

            string prompt = AiService.SystemPrompt(st, includePdf: false);
            lines.Add($"prompt_has_today={prompt.Contains(AiService.TodayText())}");
            if (!prompt.Contains(AiService.TodayText())) { ok = false; lines.Add("PROMPT_DATE_FAIL"); }

            // 单日覆盖
            var key = spring.ToString("yyyy-MM-dd");
            st.DayOverrides[key] = new DayOverride { Study = false };
            if (Planner.DayInfo(st, spring).Hours != 0) { ok = false; lines.Add("OVERRIDE_FAIL"); }
            st.DayOverrides.Remove(key);

            // 配置往返（书库单独存文件，不参与 config 序列化）
            var json = System.Text.Json.JsonSerializer.Serialize(st);
            var back = System.Text.Json.JsonSerializer.Deserialize<AppState>(json);
            if (back == null || back.Plan.DailyHours != st.Plan.DailyHours || back.Theme.Accent != st.Theme.Accent)
            { ok = false; lines.Add("STATE_ROUNDTRIP_FAIL"); }
        }
        catch (Exception ex)
        {
            ok = false;
            lines.Add("EXCEPTION " + ex);
        }

        lines.Add(ok ? "SELFTEST_OK" : "SELFTEST_FAIL");
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "selftest.txt"), string.Join(Environment.NewLine, lines));
        Shutdown(ok ? 0 : 1);
    }

    private async void RunOcrTest(string image)
    {
        try
        {
            string text = await Ocr.RecognizeAsync(image);
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "ocr.txt"), text, new UTF8Encoding(false));
            var courses = LocalCourseParser.Parse(text);
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "ocr.txt"),
                "\n--- parsed ---\n" + string.Join("\n", courses.Select(c => $"周{c.Day + 1} {c.Start:hh\\:mm}-{c.End:hh\\:mm} {c.Name} {c.Room}")),
                new UTF8Encoding(false));
            Shutdown(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "ocr.txt"), ex.ToString());
            Shutdown(1);
        }
    }
}
