using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;

namespace QiuZhenPlanner;

public static class Export
{
    private static string E(string s) => WebUtility.HtmlEncode(s ?? "");

    public static string BuildHtml(PlanData data)
    {
        var st = data.State;
        var p = st.Plan;
        var books = st.ActiveBooks.ToList();
        string accent = st.Theme.Accent;
        string range = $"{p.Start:yyyy.MM.dd} – {p.End:yyyy.MM.dd}";
        var sb = new StringBuilder();

        string css = """
<style>
 :root { --accent:__ACCENT__; --ink:#151B2B; --muted:#687089; --line:#E6E9F2; }
 *{box-sizing:border-box} body{margin:0;background:#F3F5FA;color:var(--ink);font-family:"Microsoft YaHei UI","Microsoft YaHei",system-ui,sans-serif;-webkit-print-color-adjust:exact;print-color-adjust:exact}
 .page{max-width:1240px;margin:0 auto;padding:32px 28px 48px}
 .hero{background:linear-gradient(120deg,#141B33 0%,__ACCENT__ 130%);color:#fff;border-radius:22px;padding:30px 34px}
 .eyebrow{font-size:11px;letter-spacing:2px;color:#C6CDEB;font-weight:600}
 h1{font-size:28px;margin:10px 0 6px} .sub{color:#DCE2F7;font-size:13px;margin:0}
 .chips{margin-top:16px;display:flex;gap:8px;flex-wrap:wrap} .chip{background:rgba(255,255,255,.14);border:1px solid rgba(255,255,255,.2);padding:4px 12px;border-radius:20px;font-size:12px}
 .stats{display:grid;grid-template-columns:repeat(4,1fr);gap:14px;margin:18px 0}
 .stat{background:#fff;border-radius:16px;padding:18px 20px;border:1px solid #EDF0F8} .stat b{display:block;font-size:25px;margin-top:4px} .stat span{font-size:12px;color:var(--muted)}
 h2{font-size:17px;margin:30px 0 10px} h2::before{content:"";width:6px;height:16px;border-radius:3px;background:var(--accent);display:inline-block;margin-right:10px;vertical-align:-2px}
 table{width:100%;border-collapse:separate;border-spacing:0;background:#fff;border-radius:14px;overflow:hidden;border:1px solid var(--line);font-size:12px}
 th{background:#F6F8FD;color:#4A5470;text-align:left;padding:9px 10px;border-bottom:1px solid var(--line);white-space:nowrap}
 td{padding:8px 10px;border-bottom:1px solid #F0F2F9;vertical-align:top} tr:last-child td{border-bottom:0}
 .num{text-align:center;font-variant-numeric:tabular-nums} .muted{color:var(--muted);font-size:11px}
 .badge{display:inline-block;padding:2px 9px;border-radius:20px;font-size:10.5px;font-weight:600}
 .dot{display:inline-block;width:7px;height:7px;border-radius:50%;margin-right:5px;vertical-align:1px}
 .phase{display:flex;gap:14px;background:#fff;border:1px solid var(--line);border-radius:16px;padding:16px 18px;margin-bottom:10px}
 .bar{width:5px;border-radius:4px} .phase h3{margin:0 0 4px;font-size:14.5px} .phase p{margin:4px 0 0;color:var(--muted);font-size:12px;line-height:1.7}
 footer{margin-top:28px;color:var(--muted);font-size:11px;line-height:1.9}
 @media print{body{background:#fff} .page{max-width:none;padding:0} .hero{border-radius:0} tr{break-inside:avoid} @page{size:A4 landscape;margin:10mm}}
</style>
""".Replace("__ACCENT__", accent);

        sb.Append("<!DOCTYPE html>\n<html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><title>学习助手 · 学习计划表 · ").Append(E(st.Goal)).Append("</title>");
        sb.Append(css);
        sb.Append("</head><body><div class=\"page\">");

        sb.Append($"""
<header class="hero">
 <div class="eyebrow">STUDY ASSISTANT · {DateTime.Now:yyyy.MM.dd}</div>
 <h1>{E(st.Goal)}</h1>
 <p class="sub">{range} &nbsp;|&nbsp; {E(p.Phase1Name)} / {E(p.Phase2Name)} / {E(p.Phase3Name)}</p>
 <div class="chips">
   <span class="chip">每周 {p.StudyDaysPerWeek} 天 · 每天 {p.DailyHours:0.#} h</span>
   <span class="chip">节假日 {p.HolidayHours:0.#} h/天</span>
   <span class="chip">{data.Weeks.Count} 周 · {data.GrandTotalHours:0} 学时</span>
   <span class="chip">{books.Count} 个科目</span>
 </div>
</header>

<section class="stats">
 <div class="stat"><span>计划周数</span><b>{data.Weeks.Count} 周</b></div>
 <div class="stat"><span>计划总学时</span><b>{data.GrandTotalHours:0} h</b></div>
 <div class="stat"><span>节假日</span><b>{data.HolidayDays} 天</b></div>
 <div class="stat"><span>每周平均</span><b>{data.GrandTotalHours / Math.Max(1, data.Weeks.Count):0.#} h</b></div>
</section>
""");

        sb.Append("<h2>阶段安排</h2>");
        foreach (var ph in data.Phases)
        {
            sb.Append($"""
<div class="phase"><div class="bar" style="background:{ph.Color}"></div><div style="flex:1">
<h3>{E(ph.Name)} <span class="muted">· {ph.Start:yyyy.MM.dd} – {ph.End:yyyy.MM.dd} · {ph.Weeks} 周</span></h3>
<p>{E(ph.Focus)}</p></div></div>
""");
        }

        sb.Append("<h2>周计划总表</h2><table><thead><tr><th class=\"num\">周次</th><th>日期</th><th>阶段</th>");
        foreach (var b in books) sb.Append($"<th class=\"num\">{E(b.Name)}</th>");
        sb.Append("<th class=\"num\">合计</th><th>本周内容</th></tr></thead><tbody>");

        foreach (var w in data.Weeks)
        {
            string holiday = st.Holidays.FirstOrDefault(h => !h.Makeup && w.Start <= h.End && w.End >= h.Start)?.Name ?? "";
            var content = new List<string>();
            foreach (var b in books)
            {
                if (w.Hours.GetValueOrDefault(b.Id) <= 0) continue;
                if (w.PrimaryUnit.TryGetValue(b.Id, out var u) && u != null)
                    content.Add($"<span class=\"dot\" style=\"background:{b.Color}\"></span>{E(u.Title)}");
            }
            var cells = new StringBuilder();
            foreach (var b in books)
            {
                double h = w.Hours.GetValueOrDefault(b.Id);
                cells.Append($"<td class=\"num\">{(h > 0 ? h.ToString("0.#") : "–")}</td>");
            }

            sb.Append($"""
<tr>
 <td class="num"><b>{w.Index}</b></td>
 <td class="muted" style="white-space:nowrap">{w.Start:MM-dd} – {w.End:MM-dd}{(string.IsNullOrEmpty(holiday) ? "" : "<br><span class=\"badge\" style=\"background:#FFF4E5;color:#B45309\">" + E(holiday) + "</span>")}</td>
 <td><span class="badge" style="background:{w.Phase.Color}18;color:{w.Phase.Color}">{E(w.Phase.Name)}</span></td>
 {cells}
 <td class="num"><b>{w.TotalHours:0.#}</b></td>
 <td>{string.Join("<br>", content)}{(w.Milestones.Count > 0 ? "<div class=\"muted\" style=\"color:#B45309\">★ " + E(string.Join(" · ", w.Milestones.Select(m => m.Title))) + "</div>" : "")}</td>
</tr>
""");
        }
        sb.Append("</tbody></table>");

        // 课程表
        if (st.Courses.Count > 0)
        {
            sb.Append("<h2>课程表</h2><table><thead><tr><th>星期</th><th>时间</th><th>课程</th><th>教室</th><th>教师</th></tr></thead><tbody>");
            foreach (var c in st.Courses.OrderBy(c => c.Day).ThenBy(c => c.Start))
                sb.Append($"<tr><td>周{("一二三四五六日"[c.Day])}</td><td class=\"muted\">{c.Start:hh\\:mm}–{c.End:hh\\:mm}</td><td><b>{E(c.Name)}</b></td><td class=\"muted\">{E(c.Room)}</td><td class=\"muted\">{E(c.Teacher)}</td></tr>");
            sb.Append("</tbody></table>");
        }

        // 节假日
        sb.Append("<h2>节假日与调休</h2><table><thead><tr><th>名称</th><th>日期</th><th>说明</th></tr></thead><tbody>");
        foreach (var h in st.Holidays.OrderBy(h => h.Start))
            sb.Append($"<tr><td>{E(h.Name)}</td><td class=\"muted\">{h.Start:yyyy.MM.dd}{(h.End > h.Start ? " – " + h.End.ToString("MM.dd") : "")}</td><td class=\"muted\">{(h.Makeup ? "调休上班，按正常学习日" : "默认每天 " + p.HolidayHours.ToString("0.#") + " 小时")}</td></tr>");
        sb.Append("</tbody></table>");

        // 书库
        sb.Append("<h2>书库与单元</h2><table><thead><tr><th>科目</th><th class=\"num\">权重</th><th>单元</th></tr></thead><tbody>");
        foreach (var b in st.Library.Where(b => b.Enabled))
            sb.Append($"<tr><td><span class=\"dot\" style=\"background:{b.Color}\"></span><b>{E(b.Name)}</b></td><td class=\"num\">{b.Weight:0.00}</td><td class=\"muted\">{E(string.Join(" · ", b.Units.Select(u => u.Title)))}</td></tr>");
        sb.Append("</tbody></table>");

        sb.Append($"""
<h2>执行建议</h2>
<table><thead><tr><th style="width:180px">事项</th><th>做法</th></tr></thead><tbody>
<tr><td>每周复盘</td><td class="muted">周日晚 30 分钟：本周计划 vs 实际，写下三件做得好、三件要改。</td></tr>
<tr><td>错题本</td><td class="muted">按"概念 / 计算 / 证明思路"三类归档，每周重做 5 道。</td></tr>
<tr><td>英语阅读</td><td class="muted">每天 30–45 分钟，材料就用正在学的英文教材；周日抽查生词。</td></tr>
<tr><td>节假日</td><td class="muted">默认缩短到 {p.HolidayHours:0.#} 小时；春节、劳动节可单独设成 0 小时休息。</td></tr>
</tbody></table>

<footer>
本表由《学习助手》程序生成（{DateTime.Now:yyyy.MM.dd HH:mm}）。在程序「配置」页修改日期、时长、权重、书库与节假日，计划会自动重排并可再次导出。<br>
节假日依据国务院办公厅《关于 2027 年部分节假日安排的通知》（国办发明电〔2026〕10 号）。<br>
数据只保存在本机 config.json / progress.json，不上传网络。
</footer>
</div></body></html>
""");

        return sb.ToString();
    }

    public static string BuildCsv(PlanData data)
    {
        var st = data.State;
        var books = st.ActiveBooks.ToList();
        var sb = new StringBuilder();
        sb.Append("周次,开始,结束,阶段");
        foreach (var b in books) sb.Append($",{b.Name}(h)");
        sb.AppendLine(",合计,本周内容");

        foreach (var w in data.Weeks)
        {
            var content = new List<string>();
            foreach (var b in books)
                if (w.Hours.GetValueOrDefault(b.Id) > 0 && w.PrimaryUnit.TryGetValue(b.Id, out var u) && u != null)
                    content.Add($"{b.Name}:{u.Title}");
            sb.Append($"{w.Index},{w.Start:yyyy-MM-dd},{w.End:yyyy-MM-dd},{w.Phase.Name}");
            foreach (var b in books) sb.Append($",{w.Hours.GetValueOrDefault(b.Id):0.#}");
            sb.AppendLine($",{w.TotalHours:0.#},\"{string.Join(" / ", content).Replace(",", "，")}\"");
        }
        return sb.ToString();
    }
}
