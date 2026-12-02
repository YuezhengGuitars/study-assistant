using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace QiuZhenPlanner;

public sealed class AppState
{
    public int Version { get; set; } = 2;
    public bool SetupCompleted { get; set; } = false;
    public bool SidebarCollapsed { get; set; } = false;
    public string StudentName { get; set; } = "";
    public string Goal { get; set; } = "2027 清华新领军 · 求真书院预科";
    public string UpdateOwner { get; set; } = "YuezhengGuitars";
    public string UpdateRepo { get; set; } = "study-assistant";
    public bool AutoCheckUpdate { get; set; } = false;
    public PlanSettings Plan { get; set; } = new();
    public DeepSeekSettings DeepSeek { get; set; } = new();
    public ThemeSettings Theme { get; set; } = new();
    [JsonIgnore] public List<BookSubject> Library { get; set; } = new();
    public List<CourseEntry> Courses { get; set; } = new();
    public List<Holiday> Holidays { get; set; } = new();
    public Dictionary<string, DayOverride> DayOverrides { get; set; } = new();
    public List<ChatTurn> Chat { get; set; } = new();

    [JsonIgnore] public IEnumerable<BookSubject> ActiveBooks => Library.Where(b => b.Enabled && b.Units.Count > 0);

    public void Sanitize()
    {
        Version = 2;
        Goal = string.IsNullOrWhiteSpace(Goal) ? "我的学习计划" : Goal.Trim();
        UpdateOwner = (UpdateOwner ?? "").Trim();
        UpdateRepo = (UpdateRepo ?? "").Trim();
        Plan.Sanitize();
        DeepSeek.Sanitize();
        Theme.Sanitize();
        Library ??= new();
        Courses ??= new();
        Holidays ??= new();
        DayOverrides ??= new();
        Chat ??= new();

        foreach (var b in Library)
        {
            b.Id = string.IsNullOrWhiteSpace(b.Id) ? Guid.NewGuid().ToString("N")[..8] : b.Id;
            b.Name = string.IsNullOrWhiteSpace(b.Name) ? "未命名科目" : b.Name.Trim();
            b.Weight = Math.Clamp(b.Weight, 0, 1);
            b.Units ??= new();
            foreach (var u in b.Units)
            {
                u.Title = string.IsNullOrWhiteSpace(u.Title) ? "未命名单元" : u.Title.Trim();
                u.Detail ??= "";
                u.Phase = Math.Clamp(u.Phase, -1, 2);
            }
        }

        if (Library == null) Library = new();

        foreach (var c in Courses)
        {
            c.Id = string.IsNullOrWhiteSpace(c.Id) ? Guid.NewGuid().ToString("N")[..8] : c.Id;
            c.Name = string.IsNullOrWhiteSpace(c.Name) ? "课程" : c.Name.Trim();
            c.Day = Math.Clamp(c.Day, 0, 6);
            if (c.End <= c.Start) c.End = c.Start.Add(TimeSpan.FromMinutes(90));
        }

        foreach (var h in Holidays)
        {
            h.Id = string.IsNullOrWhiteSpace(h.Id) ? Guid.NewGuid().ToString("N")[..8] : h.Id;
            h.Name = string.IsNullOrWhiteSpace(h.Name) ? "节假日" : h.Name.Trim();
            if (h.End < h.Start) h.End = h.Start;
        }

        if (Chat.Count > 60) Chat = Chat.TakeLast(60).ToList();
    }
}

public sealed class PlanSettings
{
    public DateTime Start { get; set; } = new(2026, 11, 30);
    public DateTime End { get; set; } = new(2027, 8, 29);
    public DateTime Phase2Start { get; set; } = new(2027, 2, 22);
    public DateTime Phase3Start { get; set; } = new(2027, 6, 21);
    public int StudyDaysPerWeek { get; set; } = 6;
    public int RestDay { get; set; } = 0;          // 0=周日
    public double DailyHours { get; set; } = 6.0;
    public double HolidayHours { get; set; } = 2.0;
    public bool DeductCourses { get; set; } = false;

    public string Phase1Name { get; set; } = "衔接期";
    public string Phase2Name { get; set; } = "预科学期";
    public string Phase3Name { get; set; } = "暑期";
    public string Phase1Focus { get; set; } = "补齐分析、代数基础；用 Axler 英文原版启动英语精读；完成一次阶段自测";
    public string Phase2Focus { get; set; } = "同步分析-0 / 代数-0 / 物理-0；稳住通识课；通过期末（清退考）";
    public string Phase3Focus { get; set; } = "预习分析-1 / 代数-1；完成英文读书报告；把学习节奏带到本科阶段";

    public void Sanitize()
    {
        Start = Start.Date;
        End = End.Date;
        Phase2Start = Phase2Start.Date;
        Phase3Start = Phase3Start.Date;

        if (End <= Start) End = Start.AddDays(180);
        if (Phase2Start <= Start) Phase2Start = Start.AddDays(60);
        if (Phase3Start <= Phase2Start) Phase3Start = Phase2Start.AddDays(90);
        if (Phase3Start > End) Phase3Start = End;
        if (Phase2Start > Phase3Start) Phase2Start = Phase3Start;

        StudyDaysPerWeek = Math.Clamp(StudyDaysPerWeek, 4, 7);
        RestDay = Math.Clamp(RestDay, 0, 6);
        DailyHours = Math.Clamp(DailyHours, 0.5, 16);
        HolidayHours = Math.Clamp(HolidayHours, 0, 12);
        Phase1Name = string.IsNullOrWhiteSpace(Phase1Name) ? "阶段一" : Phase1Name.Trim();
        Phase2Name = string.IsNullOrWhiteSpace(Phase2Name) ? "阶段二" : Phase2Name.Trim();
        Phase3Name = string.IsNullOrWhiteSpace(Phase3Name) ? "阶段三" : Phase3Name.Trim();
        Phase1Focus ??= "";
        Phase2Focus ??= "";
        Phase3Focus ??= "";
    }
}

public sealed class DeepSeekSettings
{
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.deepseek.com";
    public string Model { get; set; } = "deepseek-chat";
    public bool AllowWeb { get; set; } = false;
    public bool IncludeLibraryPdf { get; set; } = true;
    public string Preset { get; set; } = "planner";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public void Sanitize()
    {
        ApiKey = (ApiKey ?? "").Trim();
        BaseUrl = string.IsNullOrWhiteSpace(BaseUrl) ? "https://api.deepseek.com" : BaseUrl.Trim().TrimEnd('/');
        Model = string.IsNullOrWhiteSpace(Model) ? "deepseek-chat" : Model.Trim();
        if (Preset != "math" && Preset != "library" && Preset != "english") Preset = "planner";
    }
}

public sealed class ThemeSettings
{
    public string Accent { get; set; } = "#3557D6";
    public string Background { get; set; } = "#F3F5FA";
    public bool Acrylic { get; set; } = true;
    public string BackgroundImage { get; set; } = "";
    public bool UseImage { get; set; } = false;

    public void Sanitize()
    {
        Accent = NormalizeHex(Accent, "#3557D6");
        Background = NormalizeHex(Background, "#F3F5FA");
        BackgroundImage = (BackgroundImage ?? "").Trim();
        if (BackgroundImage.Contains("/") || BackgroundImage.Contains("\\"))
            BackgroundImage = BackgroundImage.Split('/', '\\')[^1];
        UseImage = UseImage && !string.IsNullOrEmpty(BackgroundImage);
    }

    private static string NormalizeHex(string s, string fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        s = s.Trim();
        if (!s.StartsWith("#")) s = "#" + s;
        if (s.Length != 7) return fallback;
        for (int i = 1; i < s.Length; i++)
            if (!Uri.IsHexDigit(s[i])) return fallback;
        return s.ToUpperInvariant();
    }
}

public sealed class BookSubject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#3557D6";
    public double Weight { get; set; } = 0.2;
    public bool Enabled { get; set; } = true;
    public string SourcePdf { get; set; } = "";
    public string PdfPath { get; set; } = "";
    public List<BookUnit> Units { get; set; } = new();
}

public sealed class BookUnit
{
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public int Phase { get; set; } = -1;   // -1=不限定阶段
}

public sealed class CourseEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Teacher { get; set; } = "";
    public string Room { get; set; } = "";
    public int Day { get; set; }           // 0=周一 … 6=周日
    public TimeSpan Start { get; set; } = new(8, 0, 0);
    public TimeSpan End { get; set; } = new(9, 40, 0);
    public double Hours => Math.Max(0, (End - Start).TotalHours);
}

public sealed class Holiday
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "节假日";
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool Makeup { get; set; }       // true=调休上班
}

public sealed class DayOverride
{
    public bool Study { get; set; } = true;
    public double? Hours { get; set; }
    public string Note { get; set; } = "";
}

public sealed class ChatTurn
{
    public string Role { get; set; } = "user";   // user / assistant
    public string Content { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
}

public sealed class ProgressStore
{
    public Dictionary<string, bool> Done { get; set; } = new();
    public DateTime Updated { get; set; } = DateTime.Now;
}

// ── 计划产物 ──────────────────────────────────────────────
public sealed class PlanPhase
{
    public int Index { get; set; }
    public string Name { get; set; }
    public string Focus { get; set; }
    public string Color { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public int Weeks { get; set; }
}

public sealed class Milestone
{
    public DateTime Date { get; init; }
    public string Title { get; init; }
    public string Detail { get; init; }
}

public sealed class WeekPlan
{
    public int Index { get; set; }
    public DateTime Start { get; set; }
    public PlanPhase Phase { get; set; }
    public Dictionary<DateTime, double> DayHours { get; } = new();
    public List<DateTime> StudyDates { get; } = new();
    public Dictionary<string, double> Hours { get; } = new();
    public Dictionary<string, BookUnit> PrimaryUnit { get; } = new();
    public Dictionary<string, BookUnit> SecondaryUnit { get; } = new();
    public List<Milestone> Milestones { get; } = new();
    public DateTime End => Start.AddDays(6);
    public double TotalHours => Hours.Values.Sum();
}

public sealed class DayTask
{
    public string Id { get; init; }
    public string BookId { get; init; }
    public string BookName { get; init; }
    public string Color { get; init; }
    public string Title { get; init; }
    public string Detail { get; init; }
    public double Hours { get; set; }
}

public sealed class DayPlan
{
    public DateTime Date { get; init; }
    public double Hours { get; init; }
    public List<DayTask> Tasks { get; } = new();
    public bool IsHoliday { get; init; }
    public bool IsMakeup { get; init; }
    public string HolidayName { get; init; }
    public DayOverride Override { get; init; }
    public double TotalHours => Tasks.Sum(t => t.Hours);
}

public sealed class PlanData
{
    public AppState State { get; set; }
    public List<PlanPhase> Phases { get; } = new();
    public List<WeekPlan> Weeks { get; } = new();
    public List<DayPlan> Days { get; } = new();
    public List<Milestone> Milestones { get; } = new();
    public Dictionary<string, double> BookTotalHours { get; } = new();
    public Dictionary<string, double> BookWeekHours { get; } = new();
    public int HolidayDays { get; set; }
    public double GrandTotalHours => BookTotalHours.Values.Sum();
    public WeekPlan CurrentWeek => Weeks.FirstOrDefault(w => DateTime.Today >= w.Start && DateTime.Today <= w.End);
}
