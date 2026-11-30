using System;
using System.Collections.Generic;
using System.Linq;

namespace QiuZhenPlanner;

public static class Defaults
{
    public static readonly string[] AccentPresets = { "#3557D6", "#7C4DFF", "#0EA5A5", "#E8590C", "#D6336C", "#2F9E44", "#495057" };
    public static readonly string[] BackgroundPresets = { "#F3F5FA", "#F7F4EE", "#EAF0F8", "#F1EDFB", "#EAF4EF", "#F6F1EA" };

    public static AppState NewState()
    {
        var st = new AppState
        {
            Version = 2,
            StudentName = "",
            Goal = "2027 清华新领军 · 求真书院预科",
            Plan = new PlanSettings(),
            DeepSeek = new DeepSeekSettings(),
            Theme = new ThemeSettings(),
            Library = Library(),
            Courses = new List<CourseEntry>(),
            Holidays = Holidays2027(),
            DayOverrides = new Dictionary<string, DayOverride>(),
            Chat = new List<ChatTurn>()
        };
        st.Sanitize();
        return st;
    }

    public static List<BookSubject> Library() => new()
    {        new BookSubject
        {
            Id = "analysis", Name = "数学分析", Color = "#2F6BFF", Weight = 0.30, Units = new List<BookUnit>
            {
                new() { Title = "实数公理与确界原理", Detail = "丘成桐讲义 第 1–2 讲；Rudin 第 1 章（上确界、Archimedes 性）", Phase = 0 },
                new() { Title = "数列极限与 Cauchy 准则", Detail = "第 3 讲；Rudin 3.1–3.20（列紧性、Bolzano–Weierstrass）", Phase = 0 },
                new() { Title = "级数收敛与判别法", Detail = "第 4 讲；Rudin 3.21–3.56（绝对收敛、Dirichlet 判别法）", Phase = 0 },
                new() { Title = "连续性与紧性", Detail = "第 5 讲；Rudin 第 4 章（Heine–Borel、介值定理）", Phase = 0 },
                new() { Title = "一致连续与函数列", Detail = "第 5 讲后半；Rudin 7.1–7.10（一致收敛的交换性）", Phase = 0 },
                new() { Title = "导数与中值定理", Detail = "第 6 讲；Rudin 第 5 章（Rolle、Cauchy 中值定理）", Phase = 0 },
                new() { Title = "Taylor 展开与极值", Detail = "第 6 讲后半；Rudin 5.15（凸函数、Jensen 不等式）", Phase = 0 },
                new() { Title = "Riemann 积分与可积性", Detail = "第 7 讲；Rudin 第 6 章（Darboux 和、零测集）", Phase = 0 },
                new() { Title = "积分计算与反常积分", Detail = "第 7 讲后半；换元、分部与反常积分收敛判别", Phase = 0 },

                new() { Title = "多元微分与链式法则", Detail = "第二学期 1–3 讲；Rudin 第 9 章（偏导、微分、Taylor）", Phase = 1 },
                new() { Title = "反函数、隐函数与子流形", Detail = "第 4–6 讲（切空间、Lagrange 乘子、Morse 引理）", Phase = 1 },
                new() { Title = "重积分、Fubini 与换元", Detail = "测度与积分（一）；Rudin 第 10 章", Phase = 1 },
                new() { Title = "曲线曲面积分与 Stokes 公式", Detail = "第二学期 8–9 讲（Green / Gauss / Stokes）", Phase = 1 },
                new() { Title = "Fourier 级数与 L² 理论", Detail = "第二学期 10–12 讲（Fejér 核、收敛定理）", Phase = 1 },
                new() { Title = "反常积分与含参积分", Detail = "补充专题（控制收敛、Stieltjes 积分、振荡积分）", Phase = 1 },

                new() { Title = "度量空间、紧性与完备化", Detail = "Rudin 第 2、7 章；为分析-1 铺路", Phase = 2 },
                new() { Title = "函数列与一致收敛", Detail = "Rudin 第 7 章；Weierstrass 逼近定理", Phase = 2 },
                new() { Title = "Lebesgue 测度与积分初步", Detail = "丘讲义 测度部分；Rudin 第 11 章（选读）", Phase = 2 },
                new() { Title = "分析-1 预习", Detail = "多元积分与微分形式的整体框架（开学前通读）", Phase = 2 },
            }
        },
        new BookSubject
        {
            Id = "algebra", Name = "代数学", Color = "#7C4DFF", Weight = 0.34, Units = new List<BookUnit>
            {
                new() { Title = "第 1 章 综观：从方程到线性方程组", Detail = "Gauss–Jordan 消元、代数学的地图（李文威《代数学讲义》）", Phase = 0 },
                new() { Title = "第 2 章 集合、映射与基数", Detail = "映射的运算、集合的积、基数与可数性", Phase = 0 },
                new() { Title = "第 2 章 序、等价关系与同余", Detail = "序结构、商集、同余式与算术入门", Phase = 0 },
                new() { Title = "第 3 章 环、域与多项式", Detail = "同态与同构、分式域、域的特征", Phase = 0 },
                new() { Title = "第 4 章 向量空间、基与维数", Detail = "线性无关、基变换、直和分解", Phase = 0 },
                new() { Title = "第 4 章 线性映射、对偶与商空间", Detail = "核与像、转置与对偶、商空间（Axler 第 3 章）", Phase = 0 },
                new() { Title = "第 5 章 行列式", Detail = "置换、Cayley–Hamilton、子式与 Cauchy–Binet", Phase = 0 },
                new() { Title = "第 5 章 特征多项式与不变子空间", Detail = "迹、特征多项式、不变子空间（Axler 第 9 章选读）", Phase = 0 },

                new() { Title = "第 6 章 重访环与多项式", Detail = "理想与商环、唯一分解、对称多项式、结式", Phase = 1 },
                new() { Title = "第 7 章 对角化", Detail = "极小多项式、广义特征子空间（Axler 第 5、8 章）", Phase = 1 },
                new() { Title = "第 8 章 双线性形式与二次型", Detail = "辛空间、配方法、实二次型分类（Axler 第 9 章）", Phase = 1 },
                new() { Title = "第 9–10 章 实/复内积结构", Detail = "谱定理、SVD、四元数与旋转（Axler 第 6–7 章）", Phase = 1 },
                new() { Title = "第 11 章 群的概念", Detail = "同态、陪集、群作用、正规子群与商群", Phase = 1 },
                new() { Title = "第 12 章 模论入门", Detail = "自由模、主理想环上有限生成模", Phase = 1 },

                new() { Title = "第 11 章 群论深入", Detail = "Sylow 定理、群作用（Artin 第 2、6、7 章对照）", Phase = 2 },
                new() { Title = "第 12–13 章 模与标准形", Detail = "Jordan 标准形、有理标准形（代数-1 核心）", Phase = 2 },
                new() { Title = "第 15 章 张量积", Detail = "泛性质、对称代数与外代数（选读）", Phase = 2 },
                new() { Title = "附录 B 范畴引论", Detail = "范畴、函子、自然变换、泛性质", Phase = 2 },
            }
        },
        new BookSubject
        {
            Id = "physics", Name = "物理", Color = "#F59E0B", Weight = 0.12, Units = new List<BookUnit>
            {
                new() { Title = "运动学与参考系", Detail = "大学物理讲义 力学 1 章；Physics-0 Ch.1（速度、加速度、相对运动）", Phase = 0 },
                new() { Title = "牛顿定律与受力分析", Detail = "力学 2 章；Physics-0 Ch.1（惯性系、约束力）", Phase = 0 },
                new() { Title = "动量定理与守恒", Detail = "力学 2–3 章（冲量、质心运动）", Phase = 0 },
                new() { Title = "机械能与角动量", Detail = "力学 3–4 章（功、势能、开普勒问题）", Phase = 0 },
                new() { Title = "刚体与天体运动", Detail = "力学 4–5 章（转动惯量、角动量守恒）", Phase = 0 },
                new() { Title = "机械振动与机械波", Detail = "力学 6–7 章（简谐振动、波的叠加）", Phase = 0 },

                new() { Title = "热学：平衡态与分子动理论", Detail = "热学 1 章（理想气体、麦克斯韦速率分布）", Phase = 1 },
                new() { Title = "热力学定律", Detail = "热学 2 章（第一定律、熵与第二定律）", Phase = 1 },
                new() { Title = "静电场", Detail = "电磁学 1 章（Coulomb 定律、Gauss 定理、电势）", Phase = 1 },
                new() { Title = "静磁场", Detail = "电磁学 2 章（Biot–Savart、安培环路定理）", Phase = 1 },
                new() { Title = "电磁介质", Detail = "电磁学 3 章（极化、磁化、边界条件）", Phase = 1 },
                new() { Title = "稳恒电流与电磁感应", Detail = "电磁学 4–5 章（电路、Faraday 定律）", Phase = 1 },
                new() { Title = "麦克斯韦理论与交流电路", Detail = "电磁学 6–7 章（位移电流、电磁波）", Phase = 1 },
                new() { Title = "光学与近代物理导论", Detail = "光学 1–2 章；近代物理 1 章", Phase = 1 },

                new() { Title = "狭义相对论", Detail = "力学 9 章（配合物理学-1 预习）", Phase = 2 },
                new() { Title = "原子物理与量子力学导论", Detail = "近代物理 2 章（波粒二象性、薛定谔方程）", Phase = 2 },
                new() { Title = "Physics-0 英文精读", Detail = "英文原版对应章节，积累物理英语表达", Phase = 2 },
            }
        },
        new BookSubject
        {
            Id = "english", Name = "英语阅读", Color = "#10B981", Weight = 0.14, Units = new List<BookUnit>
            {
                new() { Title = "Axler Ch.1 精读", Detail = "数学英语术语、定义句式；整理 150 个高频词", Phase = 0 },
                new() { Title = "Axler Ch.2 精读", Detail = "有限维空间：span / independence / basis 的英文表述", Phase = 0 },
                new() { Title = "Axler Ch.3 精读", Detail = "证明语言：suppose / hence / WLOG；每周仿写 1 段", Phase = 0 },
                new() { Title = "Axler Ch.4–5 泛读", Detail = "多项式与特征值的英文表述；英文摘要 3 篇", Phase = 0 },
                new() { Title = "英文数学写作", Detail = "用自己的话复述定理与证明，每周 200 词", Phase = 0 },

                new() { Title = "Axler Ch.6–7 精读", Detail = "内积空间与谱定理的标准英文表述", Phase = 1 },
                new() { Title = "Artin 英文原版选读", Detail = "Groups / Symmetry 章节，对照中译本", Phase = 1 },
                new() { Title = "Physics-0 英文讲义泛读", Detail = "力学与电磁学的英文表达", Phase = 1 },
                new() { Title = "泛函讲义 Preface 与 Preliminaries", Detail = "点集拓扑与测度的英文词汇", Phase = 1 },
                new() { Title = "英文数学写作", Detail = "定理复述与证明改写，每周 200 词", Phase = 1 },

                new() { Title = "谱定理章节精读", Detail = "Qiuzhen Lectures：bounded self-adjoint spectral theorem", Phase = 2 },
                new() { Title = "论文阅读方法", Detail = "Abstract / Introduction 结构、LaTeX 数学表达", Phase = 2 },
                new() { Title = "英文读书报告", Detail = "3000 词英文报告（分析或代数专题）", Phase = 2 },
            }
        },
        new BookSubject
        {
            Id = "general", Name = "通识课程", Color = "#EC4899", Weight = 0.10, Units = new List<BookUnit>
            {
                new() { Title = "西方名著导读", Detail = "课程阅读 + 每周读书笔记（训练英文阅读耐力）", Phase = 1 },
                new() { Title = "中国传统文化", Detail = "课程 + 专题小论文", Phase = 1 },
                new() { Title = "沟通与表达", Detail = "课堂展示与讨论准备（预科必修）", Phase = 1 },
            }
        }
    };

    public static bool IsSampleLibrary(List<BookSubject> library)
    {
        if (library == null || library.Count != 5) return false;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "analysis", "algebra", "physics", "english", "general" };
        return library.All(b => ids.Contains(b.Id));
    }

    public static List<Holiday> Holidays2027() => new()
    {
        new() { Name = "元旦", Start = new DateTime(2027, 1, 1), End = new DateTime(2027, 1, 3) },
        new() { Name = "春节", Start = new DateTime(2027, 2, 5), End = new DateTime(2027, 2, 13) },
        new() { Name = "清明节", Start = new DateTime(2027, 4, 3), End = new DateTime(2027, 4, 5) },
        new() { Name = "劳动节", Start = new DateTime(2027, 5, 1), End = new DateTime(2027, 5, 5) },
        new() { Name = "端午节", Start = new DateTime(2027, 6, 9), End = new DateTime(2027, 6, 9) },
        new() { Name = "中秋节", Start = new DateTime(2027, 9, 15), End = new DateTime(2027, 9, 15) },
        new() { Name = "国庆节", Start = new DateTime(2027, 10, 1), End = new DateTime(2027, 10, 7) },

        new() { Name = "春节调休上班", Start = new DateTime(2027, 1, 31), End = new DateTime(2027, 1, 31), Makeup = true },
        new() { Name = "春节调休上班", Start = new DateTime(2027, 2, 14), End = new DateTime(2027, 2, 14), Makeup = true },
        new() { Name = "劳动节调休上班", Start = new DateTime(2027, 5, 8), End = new DateTime(2027, 5, 8), Makeup = true },
        new() { Name = "国庆调休上班", Start = new DateTime(2027, 9, 26), End = new DateTime(2027, 9, 26), Makeup = true },
        new() { Name = "国庆调休上班", Start = new DateTime(2027, 10, 9), End = new DateTime(2027, 10, 9), Makeup = true },
    };

    public static readonly (string Name, string Color)[] PhaseColors =
    {
        ("#2F6BFF", "#2F6BFF"),
        ("#7C4DFF", "#7C4DFF"),
        ("#0EA5A5", "#0EA5A5")
    };
}
