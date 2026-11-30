using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Globalization;
using Windows.Media.Ocr;
using Windows.Storage;

namespace QiuZhenPlanner;

public static class Ocr
{
    public static async Task<string> RecognizeAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync();

        var engine = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN"))
                     ?? OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
            throw new InvalidOperationException("系统没有可用的 OCR 语言包，请改用「文字导入」。");

        var result = await engine.RecognizeAsync(bitmap);
        return string.Join("\n", result.Lines.Select(l => l.Text));
    }
}

/// <summary>不调用 AI 的本地课程表解析，作为 OCR 后的兜底。</summary>
public static class LocalCourseParser
{
    public static List<CourseEntry> Parse(string text)
    {
        var courses = new List<CourseEntry>();
        if (string.IsNullOrWhiteSpace(text)) return courses;

        string normalized = text.Replace("\r", "");
        int carriedDay = -1;

        foreach (var raw in normalized.Split('\n'))
        {
            string line = Normalize(raw).Trim();
            if (line.Length < 2) continue;

            int day = FindDay(line);
            if (day >= 0) carriedDay = day;
            else if (line.Length <= 3 && carriedDay >= 0) continue;

            var times = Regex.Matches(line, @"(\d{1,2})[:：](\d{2})");
            if (times.Count == 0) continue;
            int useDay = day >= 0 ? day : carriedDay;
            if (useDay < 0) continue;

            int firstIdx = times[0].Index;
            string prefix = line[..firstIdx];
            prefix = Regex.Replace(prefix, @"(星期|周)[一二三四五六日天]", "").Trim(' ', '-', '—', '：', ':');

            string suffix = line[(times[0].Index + times[0].Length)..];
            suffix = Regex.Replace(suffix, @"^\s*[-–—~一至到]\s*", "");
            var second = Regex.Match(suffix, @"(\d{1,2})[:：](\d{2})");

            TimeSpan start = ToTime(times[0]);
            TimeSpan end = second.Success ? new TimeSpan(int.Parse(second.Groups[1].Value), int.Parse(second.Groups[2].Value), 0) : start.Add(TimeSpan.FromMinutes(90));
            if (end <= start) end = start.Add(TimeSpan.FromMinutes(90));

            string rest = second.Success ? suffix[(second.Index + second.Length)..] : suffix;
            rest = rest.Trim(' ', '-', '—', '：', ':', '|');
            rest = Regex.Replace(rest, @"\s+", " ");

            string name = prefix.Trim();
            string room = rest.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                name = room;
                room = "";
            }

            if (name.Length > 40) name = name[..40];
            courses.Add(new CourseEntry
            {
                Name = name,
                Room = room.Length > 40 ? room[..40] : room,
                Day = useDay,
                Start = start,
                End = end
            });
        }

        return courses;
    }

    private static string Normalize(string text)
    {
        string s = text.Replace("\r", "");
        s = s.Replace("：", ":");
        s = Regex.Replace(s, @"(?<=\d)[ \t]+(?=\d)", "");
        s = Regex.Replace(s, @"[ \t]*([:\-—–~])[ \t]*", "$1");
        s = Regex.Replace(s, @"(?<=[\u4e00-\u9fff])[ \t]+(?=[\u4e00-\u9fff])", "");
        s = Regex.Replace(s, @"(\d{1,2})\s*[一—–~至到]\s*(\d{1,2}:\d{2})", "$1-$2");
        return s;
    }

    private static int FindDay(string line)
    {
        for (int i = 0; i < 7; i++)
        {
            string cn = "一二三四五六日"[i].ToString();
            if (line.Contains("周" + cn) || line.Contains("星期" + (i == 6 ? "日" : cn)) || line.Contains("星期" + (i == 6 ? "天" : cn)))
                return i;
        }
        return -1;
    }

    private static TimeSpan ToTime(Match m) =>
        new(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), 0);
}
