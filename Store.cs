using System;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace QiuZhenPlanner;

public static class Store
{
    public static string DataDir { get; private set; } = AppContext.BaseDirectory;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static void Init()
    {
        try
        {
#if WINDOWS
            string probe = Path.Combine(AppContext.BaseDirectory, ".write_probe");
            File.WriteAllText(probe, "ok", new UTF8Encoding(false));
            File.Delete(probe);
            DataDir = AppContext.BaseDirectory;
#else
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir))
                baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
            DataDir = Path.Combine(baseDir, "QiuZhenPlanner");
            Directory.CreateDirectory(DataDir);
#endif
        }
        catch
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiuZhenPlanner");
            Directory.CreateDirectory(DataDir);
        }
        EnsureConfigDir();
    }

    public static string ConfigPath => Path.Combine(DataDir, "config.json");
    public static string ProgressPath => Path.Combine(DataDir, "progress.json");
    public static string ConfigDir => Path.Combine(DataDir, "配置");
    public static string LibraryPath => Path.Combine(ConfigDir, "学习书库.json");

    private static void EnsureConfigDir()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            string readme = Path.Combine(ConfigDir, "说明.txt");
            if (!File.Exists(readme))
                File.WriteAllText(readme,
                    "这个文件夹存放学习书目。\r\n" +
                    "学习书库.json：科目、权重、单元列表。可以在软件「书库」页编辑，也可以直接改 JSON 后重启。\r\n" +
                    "删除该文件后，书库会恢复为空，需要重新添加书目。\r\n",
                    new UTF8Encoding(false));
        }
        catch
        {
        }
    }

    private static List<BookSubject> LoadLibraryFile()
    {
        try
        {
            if (!File.Exists(LibraryPath)) return null;
            var list = JsonSerializer.Deserialize<List<BookSubject>>(File.ReadAllText(LibraryPath, Encoding.UTF8), JsonOpts);
            return list;
        }
        catch
        {
            return null;
        }
    }

    public static void SaveLibrary(AppState st)
    {
        try
        {
            EnsureConfigDir();
            File.WriteAllText(LibraryPath, JsonSerializer.Serialize(st.Library, JsonOpts), new UTF8Encoding(false));
        }
        catch
        {
        }
    }

    public static AppState LoadState()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var text = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var doc = JsonNode.Parse(text)?.AsObject();
                if (doc != null)
                {
                    if (doc.ContainsKey("Version"))
                    {
                        var st = JsonSerializer.Deserialize<AppState>(text, JsonOpts);
                        if (st != null)
                        {
                            var lib = LoadLibraryFile();
                            if (lib != null)
                            {
                                st.Library = lib;
                            }
                            else if (doc.TryGetPropertyValue("Library", out var libNode) && libNode is JsonArray arr)
                            {
                                // 旧版把书库放在 config.json 里，迁移到 配置/学习书库.json
                                st.Library = arr.Deserialize<List<BookSubject>>(JsonOpts) ?? new List<BookSubject>();
                                SaveLibrary(st);
                            }
                            else
                            {
                                st.Library = new List<BookSubject>();
                            }
                            st.Sanitize();
                            return st;
                        }
                    }
                    var migrated = MigrateV1(doc);
                    SaveLibrary(migrated);
                    return migrated;
                }
            }
        }
        catch
        {
            // 配置损坏时回退默认
        }

        return Defaults.NewState();
    }

    private static AppState MigrateV1(JsonObject doc)
    {
        var st = Defaults.NewState();
        st.Library = Defaults.Library();
        try
        {
            DateTime GetDate(string name, DateTime fallback)
            {
                var v = doc[name]?.GetValue<string>();
                return DateTime.TryParse(v, out var d) ? d.Date : fallback;
            }
            double GetNum(string name, double fallback)
            {
                try { return doc[name]?.GetValue<double>() ?? fallback; } catch { return fallback; }
            }

            st.Plan.Start = GetDate("PlanStart", st.Plan.Start);
            st.Plan.End = GetDate("PlanEnd", st.Plan.End);
            st.Plan.Phase2Start = GetDate("PrecollegeStart", st.Plan.Phase2Start);
            st.Plan.Phase3Start = GetDate("PrecollegeEnd", st.Plan.Phase3Start).AddDays(1);
            st.Plan.DailyHours = GetNum("DailyHours", st.Plan.DailyHours);
            st.Plan.StudyDaysPerWeek = (int)GetNum("StudyDaysPerWeek", st.Plan.StudyDaysPerWeek);
            st.Plan.RestDay = (int)GetNum("RestDay", st.Plan.RestDay);

            double a = GetNum("AnalysisWeight", 0.30);
            double al = GetNum("AlgebraWeight", 0.34);
            double ph = GetNum("PhysicsWeight", 0.12);
            double en = GetNum("EnglishWeight", 0.14);
            double ge = GetNum("GeneralWeight", 0.10);
            void Set(string id, double w)
            {
                var b = st.Library.Find(x => x.Id == id);
                if (b != null) b.Weight = w;
            }
            Set("analysis", a); Set("algebra", al); Set("physics", ph); Set("english", en); Set("general", ge);

            st.Goal = "2027 清华新领军 · 求真书院预科";
        }
        catch
        {
            // 忽略迁移细节错误
        }
        st.Sanitize();
        return st;
    }

    public static void SaveState(AppState st)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(st, JsonOpts), new UTF8Encoding(false));
            SaveLibrary(st);
        }
        catch
        {
            // 写盘失败不打断界面
        }
    }

    public static ProgressStore LoadProgress()
    {
        try
        {
            if (File.Exists(ProgressPath))
            {
                var p = JsonSerializer.Deserialize<ProgressStore>(File.ReadAllText(ProgressPath, Encoding.UTF8), JsonOpts);
                if (p != null) return p;
            }
        }
        catch
        {
        }
        return new ProgressStore();
    }

    public static void SaveProgress(ProgressStore progress)
    {
        try
        {
            progress.Updated = DateTime.Now;
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(ProgressPath, JsonSerializer.Serialize(progress, JsonOpts), new UTF8Encoding(false));
        }
        catch
        {
        }
    }
}
