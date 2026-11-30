using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace QiuZhenPlanner;

public sealed class Palette
{
    public Color Accent;
    public Color AccentDark;
    public Color AccentSoft;
    public Color Page;
    public Color Card;
    public Color Hero1;
    public Color Hero2;
    public Color Nav1;
    public Color Nav2;
    public bool Acrylic;
}

public static class ThemeManager
{
    public static Palette P { get; private set; } = Build(new ThemeSettings());

    private static readonly System.Collections.Generic.Dictionary<uint, SolidColorBrush> Cache = new();

    public static SolidColorBrush Brush(Color c)
    {
        uint key = ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        if (Cache.TryGetValue(key, out var b)) return b;
        b = new SolidColorBrush(c);
        b.Freeze();
        Cache[key] = b;
        return b;
    }

    public static SolidColorBrush Brush(string hex) => Brush(Parse(hex));

    public static Color Parse(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) throw new FormatException("empty color");
        hex = hex.Trim();
        if (!hex.StartsWith("#")) hex = "#" + hex;
        if (hex.Length != 7 && hex.Length != 9) throw new FormatException("invalid color");
        return (Color)ColorConverter.ConvertFromString(hex);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color Blend(Color a, Color b, double f)
    {
        f = Math.Clamp(f, 0, 1);
        return Color.FromRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * f),
            (byte)Math.Round(a.G + (b.G - a.G) * f),
            (byte)Math.Round(a.B + (b.B - a.B) * f));
    }

    public static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    public static Palette Build(ThemeSettings t)
    {
        var accent = Parse(t.Accent);
        var bg = Parse(t.Background);
        bool acrylic = t.Acrylic;

        return new Palette
        {
            Accent = accent,
            AccentDark = Blend(accent, Colors.Black, 0.22),
            AccentSoft = Blend(accent, Colors.White, 0.90),
            Page = bg,
            Card = acrylic ? Color.FromArgb(t.UseImage ? (byte)0xF8 : (byte)0xF0, 255, 255, 255) : Colors.White,
            Hero1 = Color.FromRgb(0x14, 0x1B, 0x33),
            Hero2 = Blend(accent, Color.FromRgb(0x14, 0x1B, 0x33), 0.62),
            Nav1 = Color.FromRgb(0x0F, 0x19, 0x30),
            Nav2 = Blend(accent, Color.FromRgb(0x0F, 0x19, 0x30), 0.28),
            Acrylic = acrylic
        };
    }

    public static string BackgroundImagePath(ThemeSettings t)
    {
        if (t == null || !t.UseImage || string.IsNullOrWhiteSpace(t.BackgroundImage)) return null;
        try
        {
            string p = System.IO.Path.Combine(Store.DataDir, t.BackgroundImage);
            return System.IO.File.Exists(p) ? p : null;
        }
        catch
        {
            return null;
        }
    }

    public static void Apply(Window window, ThemeSettings settings)
    {
        P = Build(settings);
        UpdateResources();
        if (window == null) return;
        window.Background = Brush(P.Page);
    }

    private static void UpdateResources()
    {
        var res = Application.Current?.Resources;
        if (res == null) return;
        res["Primary"] = Brush(P.Accent);
        res["PrimaryDark"] = Brush(P.AccentDark);
        res["AccentSoft"] = Brush(P.AccentSoft);
        res["Page"] = Brush(P.Page);
        res["CardBg"] = Brush(P.Card);
        res["Hero1"] = Brush(P.Hero1);
        res["Hero2"] = Brush(P.Hero2);
        res["Nav1"] = Brush(P.Nav1);
        res["Nav2"] = Brush(P.Nav2);
    }

    // ── 亚克力（Windows 10/11） ──────────────────────────────
    private enum AccentState
    {
        Disabled = 0,
        Gradient = 1,
        TransparentGradient = 2,
        BlurBehind = 3,
        AcrylicBlurBehind = 4,
        HostBackdrop = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public AccentState AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int Left, Right, Top, Bottom;
    }

    private static void ApplyAcrylic(Window window, bool enable, Color tint)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        try
        {
            if (!enable)
            {
                var off = new AccentPolicy { AccentState = AccentState.Disabled };
                var offData = new WindowCompositionAttributeData
                {
                    Attribute = 19,
                    SizeOfData = Marshal.SizeOf<AccentPolicy>(),
                    Data = Marshal.AllocHGlobal(Marshal.SizeOf<AccentPolicy>())
                };
                Marshal.StructureToPtr(off, offData.Data, false);
                SetWindowCompositionAttribute(hwnd, ref offData);
                Marshal.FreeHGlobal(offData.Data);

                int none = 1;
                DwmSetWindowAttribute(hwnd, 38, ref none, sizeof(int));
                return;
            }

            // 使用 SetWindowCompositionAttribute 的亚克力模糊（Win10 1803+ / Win11）
            var policy = new AccentPolicy
            {
                AccentState = AccentState.AcrylicBlurBehind,
                AccentFlags = 2,
                GradientColor = ToAbgr(tint, 0xD8)
            };
            var data = new WindowCompositionAttributeData
            {
                Attribute = 19,
                SizeOfData = Marshal.SizeOf<AccentPolicy>(),
                Data = Marshal.AllocHGlobal(Marshal.SizeOf<AccentPolicy>())
            };
            Marshal.StructureToPtr(policy, data.Data, false);
            SetWindowCompositionAttribute(hwnd, ref data);
            Marshal.FreeHGlobal(data.Data);
        }
        catch
        {
            // 非 Windows 或不支持时静默回退
        }
    }

    private static int ToAbgr(Color c, byte alpha) =>
        (alpha << 24) | (c.B << 16) | (c.G << 8) | c.R;
}
