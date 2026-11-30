using System;
using System.Collections.Generic;
using System.Linq;

namespace QiuZhenPlanner;

public static class Planner
{
    public static DateTime MondayOf(DateTime d)
    {
        int offset = ((int)d.DayOfWeek + 6) % 7;
        return d.Date.AddDays(-offset);
    }

    public static int DayIndex(DateTime d) => ((int)d.DayOfWeek + 6) % 7; // 0=周一

    public static bool IsBaseStudyDay(PlanSettings p, DateTime d)
    {
        int dow = (int)d.DayOfWeek; // 0=周日
        return p.StudyDaysPerWeek switch
        {
            5 => dow >= 1 && dow <= 5,
            6 => dow != 0 && dow != p.RestDay,
            7 => true,
            _ => dow >= 1 && dow <= 6
        };
    }

    public static Holiday HolidayAt(AppState st, DateTime d, bool makeup)
    {
        return st.Holidays.FirstOrDefault(h => h.Makeup == makeup && d >= h.Start.Date && d <= h.End.Date);
    }

    public static double ClassHours(AppState st, DateTime d)
    {
        int day = DayIndex(d);
        return st.Courses.Where(c => c.Day == day).Sum(c => c.Hours);
    }

    public static (double Hours, Holiday Holiday, bool Makeup, DayOverride Override) DayInfo(AppState st, DateTime d)
    {
        var p = st.Plan;
        if (d < p.Start || d > p.End) return (0, null, false, null);

        var key = d.ToString("yyyy-MM-dd");
        st.DayOverrides.TryGetValue(key, out var ov);
        var holiday = HolidayAt(st, d, false);
        var makeup = HolidayAt(st, d, true);

        bool study;
        double hours;
        if (ov != null)
        {
            study = ov.Study;
            hours = ov.Hours ?? (study ? (holiday != null ? p.HolidayHours : p.DailyHours) : 0);
        }
        else if (makeup != null)
        {
            study = true;
            hours = p.DailyHours;
        }
        else if (holiday != null)
        {
            study = p.HolidayHours > 0;
            hours = p.HolidayHours;
        }
        else
        {
            study = IsBaseStudyDay(p, d);
            hours = p.DailyHours;
        }

        if (!study) return (0, holiday, makeup != null, ov);

        if (p.DeductCourses)
        {
            hours -= ClassHours(st, d);
            if (hours < 0.25) hours = 0;
        }

        return (Math.Max(0, hours), holiday, makeup != null, ov);
    }

    public static PlanData Build(AppState state)
    {
        var st = state;
        st.Sanitize();
        var p = st.Plan;
        var data = new PlanData { State = st };
        data.Phases.AddRange(BuildPhases(p));

        var end = p.End;
        var weeks = new List<WeekPlan>();
        DateTime cursor = MondayOf(p.Start);
        while (cursor <= end)
        {
            var thursday = cursor.AddDays(3);
            var phase = data.Phases.FirstOrDefault(ph => thursday >= ph.Start && thursday <= ph.End)
                        ?? data.Phases.OrderBy(ph => Math.Abs((ph.Start - thursday).TotalDays)).First();
            var week = new WeekPlan { Index = weeks.Count + 1, Start = cursor, Phase = phase };

            for (int i = 0; i < 7; i++)
            {
                var d = cursor.AddDays(i);
                if (d < p.Start || d > end) continue;
                var info = DayInfo(st, d);
                week.DayHours[d] = info.Hours;
                if (info.Hours > 0) week.StudyDates.Add(d);
            }

            double weekTotal = week.DayHours.Values.Sum();
            var books = st.ActiveBooks.ToList();
            double wsum = books.Sum(b => b.Weight);
            if (wsum <= 0) wsum = 1;

            double allocated = 0;
            foreach (var b in books)
            {
                double h = RoundTo(weekTotal * b.Weight / wsum, 0.5);
                if (h < 0.5 && weekTotal > 0) h = 0.5;
                week.Hours[b.Id] = h;
                allocated += h;
            }
            if (books.Count > 0 && weekTotal > 0 && Math.Abs(weekTotal - allocated) >= 0.25)
            {
                var main = books.OrderByDescending(b => week.Hours[b.Id]).First();
                week.Hours[main.Id] = Math.Max(0.5, week.Hours[main.Id] + (weekTotal - allocated));
            }

            foreach (var b in st.Library) week.Hours.TryAdd(b.Id, 0);
            weeks.Add(week);
            cursor = cursor.AddDays(7);
        }

        data.Weeks.AddRange(weeks);

        // 阶段统计
        foreach (var ph in data.Phases) ph.Weeks = weeks.Count(w => w.Phase.Index == ph.Index);

        // 单元推进
        foreach (var book in st.ActiveBooks)
        {
            var units = book.Units;
            if (units.Count == 0) continue;

            var tags = EffectiveTags(units);
            if (tags.All(t => t < 0))
            {
                AllocateUnits(book, units, weeks, null, data);
            }
            else
            {
                for (int phase = 0; phase < 3; phase++)
                {
                    var pu = units.Where((u, i) => tags[i] == phase).ToList();
                    if (pu.Count == 0) continue;
                    AllocateUnits(book, pu, weeks.Where(w => w.Phase.Index == phase).ToList(), phase, data);
                }
            }
        }

        // 学时统计
        foreach (var b in st.Library)
        {
            data.BookTotalHours[b.Id] = weeks.Sum(w => w.Hours.GetValueOrDefault(b.Id));
            data.BookWeekHours[b.Id] = weeks.Count > 0 ? data.BookTotalHours[b.Id] / weeks.Count : 0;
        }

        // 每日任务
        foreach (var week in weeks)
        {
            double weekTotal = week.DayHours.Values.Sum();
            if (weekTotal <= 0) continue;

            foreach (var date in week.StudyDates)
            {
                double dayHours = week.DayHours[date];
                var info = DayInfo(st, date);
                var day = new DayPlan
                {
                    Date = date,
                    Hours = dayHours,
                    IsHoliday = info.Holiday != null,
                    IsMakeup = info.Makeup,
                    HolidayName = info.Holiday?.Name,
                    Override = info.Override
                };

                var subjects = st.ActiveBooks.Where(b => week.Hours.GetValueOrDefault(b.Id) > 0).ToList();
                foreach (var b in subjects)
                {
                    double weekly = week.Hours[b.Id];
                    double share = dayHours / weekTotal;
                    double h = RoundTo(weekly * share, 0.25);
                    if (h < 0.25) h = 0.25;
                    if (!week.PrimaryUnit.TryGetValue(b.Id, out var unit) || unit == null) continue;

                    day.Tasks.Add(new DayTask
                    {
                        Id = $"{date:yyyy-MM-dd}|{b.Id}",
                        BookId = b.Id,
                        BookName = b.Name,
                        Color = b.Color,
                        Title = unit.Title,
                        Detail = unit.Detail,
                        Hours = h
                    });
                }

                if (day.Tasks.Count > 0)
                {
                    double sum = day.Tasks.Sum(t => t.Hours);
                    double diff = dayHours - sum;
                    if (Math.Abs(diff) >= 0.125)
                    {
                        var main = day.Tasks.OrderByDescending(t => t.Hours).First();
                        main.Hours = Math.Max(0.25, main.Hours + diff);
                    }
                    data.Days.Add(day);
                }
            }
        }

        data.HolidayDays = Enumerable.Range(0, Math.Max(0, (end - p.Start).Days + 1))
            .Select(i => p.Start.AddDays(i))
            .Count(d => HolidayAt(st, d, false) != null);

        data.Milestones.AddRange(BuildMilestones(st));
        foreach (var m in data.Milestones)
        {
            var w = weeks.FirstOrDefault(x => m.Date >= x.Start && m.Date <= x.End);
            if (w != null && w.Milestones.All(x => x.Title != m.Title)) w.Milestones.Add(m);
        }

        return data;
    }

    private static int[] EffectiveTags(List<BookUnit> units)
    {
        var tags = units.Select(u => u.Phase).ToArray();
        if (tags.All(t => t < 0)) return tags;

        int last = -1;
        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i] >= 0) last = tags[i];
            else if (last >= 0) tags[i] = last;
        }
        // 前导 -1：使用之后第一个有效标签
        int next = -1;
        for (int i = tags.Length - 1; i >= 0; i--)
        {
            if (tags[i] >= 0) next = tags[i];
            else if (next >= 0) tags[i] = next;
        }
        for (int i = 0; i < tags.Length; i++) if (tags[i] < 0) tags[i] = 0;
        return tags;
    }

    private static void AllocateUnits(BookSubject book, List<BookUnit> units, List<WeekPlan> weeks, int? phase, PlanData data)
    {
        weeks = weeks.Where(w => w.Hours.GetValueOrDefault(book.Id) > 0).ToList();
        double total = weeks.Sum(w => w.Hours.GetValueOrDefault(book.Id));
        if (total <= 0 || units.Count == 0) return;

        double unitSum = units.Sum(u => Math.Max(0.0001, 1));
        double before = 0;
        foreach (var week in weeks)
        {
            double h = week.Hours.GetValueOrDefault(book.Id);
            double f0 = before / total;
            double f1 = (before + h) / total;
            week.PrimaryUnit[book.Id] = UnitAt(units, f0, unitSum);
            week.SecondaryUnit[book.Id] = UnitAt(units, Math.Min(f1 - 1e-6, 0.999999), unitSum);
            before += h;
        }
    }

    private static BookUnit UnitAt(List<BookUnit> units, double fraction, double unitSum)
    {
        if (units.Count == 0) return null;
        double target = fraction * unitSum;
        double acc = 0;
        foreach (var u in units)
        {
            acc += Math.Max(0.0001, 1);
            if (target < acc - 1e-9) return u;
        }
        return units[^1];
    }

    private static double RoundTo(double v, double step) => Math.Round(v / step, MidpointRounding.AwayFromZero) * step;

    private static List<PlanPhase> BuildPhases(PlanSettings p)
    {
        return new List<PlanPhase>
        {
            new()
            {
                Index = 0, Name = p.Phase1Name, Color = "#2F6BFF",
                Start = p.Start, End = p.Phase2Start.AddDays(-1),
                Focus = p.Phase1Focus
            },
            new()
            {
                Index = 1, Name = p.Phase2Name, Color = "#7C4DFF",
                Start = p.Phase2Start, End = p.Phase3Start.AddDays(-1),
                Focus = p.Phase2Focus
            },
            new()
            {
                Index = 2, Name = p.Phase3Name, Color = "#0EA5A5",
                Start = p.Phase3Start, End = p.End,
                Focus = p.Phase3Focus
            }
        };
    }

    private static List<Milestone> BuildMilestones(AppState st)
    {
        var p = st.Plan;
        var list = new List<Milestone>
        {
            new() { Date = p.Start, Title = "计划启动", Detail = "建好作息、错题本与每周复盘表" },
            new() { Date = p.Phase2Start, Title = p.Phase2Name + " 开始", Detail = p.Phase2Focus },
            new() { Date = p.Phase3Start, Title = p.Phase3Name + " 开始", Detail = p.Phase3Focus },
            new() { Date = p.End, Title = "计划收尾", Detail = "完成阶段总结，规划下一段学习" }
        };

        foreach (var h in st.Holidays.Where(h => !h.Makeup && h.End >= p.Start && h.Start <= p.End))
        {
            if ((h.End - h.Start).Days < 2) continue;
            list.Add(new Milestone
            {
                Date = h.Start,
                Title = h.Name,
                Detail = $"{h.Start:MM.dd} – {h.End:MM.dd} · 默认每天 {p.HolidayHours:0.#} 小时（可单独调整）"
            });
        }

        return list.OrderBy(m => m.Date).ToList();
    }

    // 给「AI 重新计划」使用的上下文摘要
    public static string Summary(AppState st)
    {
        var plan = st.Plan;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"目标：{st.Goal}");
        sb.AppendLine($"计划：{plan.Start:yyyy-MM-dd} 至 {plan.End:yyyy-MM-dd}；阶段切分 {plan.Phase2Start:yyyy-MM-dd} / {plan.Phase3Start:yyyy-MM-dd}");
        sb.AppendLine($"节奏：每周 {plan.StudyDaysPerWeek} 天，每天 {plan.DailyHours:0.#} 小时，节假日每天 {plan.HolidayHours:0.#} 小时，休息日 {(plan.RestDay == 0 ? "周日" : "周" + plan.RestDay)}");
        sb.AppendLine($"阶段：{plan.Phase1Name}｜{plan.Phase2Name}｜{plan.Phase3Name}");

        var today = DateTime.Today;
        string phaseName = today < plan.Start ? "未开始"
            : today <= plan.Phase2Start.AddDays(-1) ? plan.Phase1Name
            : today <= plan.Phase3Start.AddDays(-1) ? plan.Phase2Name
            : today <= plan.End ? plan.Phase3Name : "已结束";
        int weekIndex = 0;
        if (today >= plan.Start && today <= plan.End)
            weekIndex = (int)((today - MondayOf(plan.Start)).TotalDays / 7) + 1;
        var info = DayInfo(st, today);
        string extra = info.Holiday != null ? $"（{info.Holiday.Name}）" : info.Makeup ? "（调休上班）" : "";
        sb.AppendLine($"今天：{today:yyyy年M月d日} {WeekdayCn(today)}；第 {weekIndex} 周 · {phaseName}；今天安排 {info.Hours:0.#} 小时{extra}");

        sb.AppendLine("书库：");
        foreach (var b in st.ActiveBooks)
            sb.AppendLine($"- {b.Name}（权重 {b.Weight:0.00}，{b.Units.Count} 个单元）");
        if (st.Courses.Count > 0)
        {
            sb.AppendLine("课程表：");
            foreach (var c in st.Courses.OrderBy(c => c.Day).ThenBy(c => c.Start))
                sb.AppendLine($"- 周{c.Day + 1} {c.Start:hh\\:mm}-{c.End:hh\\:mm} {c.Name} {c.Room}");
        }
        if (st.Holidays.Count > 0)
        {
            sb.AppendLine("节假日：");
            foreach (var h in st.Holidays.OrderBy(h => h.Start).Take(12))
                sb.AppendLine($"- {(h.Makeup ? "[调休上班] " : "")}{h.Name} {h.Start:MM-dd}–{h.End:MM-dd}");
        }
        return sb.ToString();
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
