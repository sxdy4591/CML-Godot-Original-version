// 逻辑层自检: 覆盖玩家报障的几处纯逻辑回归(战争去重归一 / 选举分席守恒 / 概览修正表).
// 跑法: godot --headless --path . res://tests/logic/SelfCheck.tscn
// 退出码 0 = 全过, 1 = 有失败项(CI 直接可用).
// 只读被测代码的公开面或反射读常量, 不复刻公式 —— 复刻出来的"测试"测的是副本, 不是产品.
using System;
using System.Linq;
using System.Reflection;
using CML.Logic;
using CML.Logic.Panes;
using CML.Logic.Port;
using Godot;

namespace CML.Tests;

public partial class SelfCheck : Node
{
    const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // GameHost.归一 是 private(只在逻辑层内部用), 测试走反射读它, 不在测试里复刻一份
    static readonly MethodInfo 归一方法 = typeof(GameHost).GetMethod("归一", Statics);

    static string 归(string text) => (string)归一方法.Invoke(null, new object[] { text });

    int _失败;

    public override void _Ready()
    {
        选举席位不超发();
        战争名归一();
        战争不重复追加();
        战争去重();
        军队力量带增减();
        概览修正含东方罗马();
        地图分裂块归属();
        存档导出走平台委托();
        GD.Print(_失败 == 0 ? "SELFCHECK PASS" : $"SELFCHECK FAIL({_失败})");
        GetTree().Quit(_失败 == 0 ? 0 : 1);
    }

    void 断言(bool 条件, string 说明)
    {
        if (条件) return;
        _失败++;
        GD.PrintErr($"  ✗ {说明}");
    }

    void 通过(string 说明) => GD.Print($"  ✓ {说明}");

    // ---- 第 7 项: 五党席位相加不得超过 3000 ----
    // 原版 Event1 漏写 Awake(a 恒 null), 保底判断在求值时就 NRE 被 Unity 吞掉 —— 保底从未执行。
    // 移植层注入 a 后把它激活, 硬赋执政党 1500, 五党总数就冲到 3700 上下。这里真实跑一遍原版
    // 选举, 直接看 party_number 的总和。
    void 选举席位不超发()
    {
        GD.Print("[选举] 席位总量不超发");
        var state = GameHost.Booted ? GameHost.State : null;
        断言(state != null, "需要已启动的 gameState");
        if (state == null) return;

        // 造一个"执政党明显不到半数"的局面: 正是原版会撞上保底、并被 Unity 吞异常的场景
        state.data[3] = 500;
        state.data[4] = 500;
        state.data[5] = 500;
        state.modifies[6].active = true;   // 开局即 true; 显式置位保证走到那条分支
        for (var i = 0; i < state.is_party_enabled.Length; i++) state.is_party_enabled[i] = true;

        var type = typeof(Event1);
        var stub = Stub.Take(type, "ElectionProbe", Lifecycle.Scene);
        var script = stub.Activate().Typed<UnityEngine.Component>();
        type.GetField("a", Instance).SetValue(script, state);
        type.GetMethod("ResultsOfEvents").Invoke(script, new object[] { "", "", 0 });

        var 总席位 = state.party_number.Sum();
        断言(总席位 <= 3000, $"五党席位相加不应超过3000, 实为{总席位}(保底硬赋1500会超发)");
        断言(state.party_number.All(s => s >= 0), "席位不得为负");
        // 派系界面的"议席总数"只报五党, 满足现状者另计 —— 两者混加才会看起来超 3000
        var 议席 = (int)typeof(FactionPane).GetMethod("PartySeats", Statics).Invoke(null, new object[] { state });
        断言(议席 == 总席位, $"议席总数应只含五党({总席位}), 实为{议席}");
        state.data[106] = 800;   // 满足现状者: 原版第六段政治力量
        var 饼图 = (int)typeof(FactionPane).GetMethod("SeatsTotal", Statics).Invoke(null, new object[] { state });
        断言(饼图 == 总席位 + 800, $"饼图分母应是五党+满足现状者({总席位 + 800}), 实为{饼图}");
        通过($"席位总量 {总席位} 未超发; 议席与满足现状者已分开");
    }

    // ---- 第 1 项: 同一场欧加登战争的三种写法必须归一到同一个键 ----
    void 战争名归一()
    {
        GD.Print("[战争] 战名归一");
        断言(归一方法 != null, "GameHost.归一 应存在");
        if (归一方法 == null) return;

        var 俄文 = 归("Война за Огаден");
        var 中文带空格 = 归(" 欧 加 登 战 争");
        var 中文无空格 = 归(" 欧加登战争");
        断言(俄文 == 中文带空格 && 俄文 == 中文无空格,
            $"三种写法应归一相同: 俄文[{俄文}] 中文带空格[{中文带空格}] 中文无空格[{中文无空格}]");
        断言(归(" 索 马 里") == 归("Сомали"), "索马里应归一到同一个键");
        断言(归(" 埃 塞 俄 比 亚") == 归("Эфиопия"), "埃塞俄比亚应归一到同一个键");
        断言(归(" 喀 尔 巴 阡 行 动") != 归("Война за Огаден"), "不同战争不得归一相同");
        通过("俄文/中文带空格/中文无空格 归一一致, 不同战争仍可区分");
    }

    // ---- 第 1 项(根治): 焦点重跑不得把同一场战争追加成多条 ----
    void 战争不重复追加()
    {
        GD.Print("[战争] 战场追加幂等");
        var state = GameHost.Booted ? GameHost.State : null;
        断言(state != null && state.ingamewars != null, "需要已启动的 gameState");
        if (state == null || state.ingamewars == null) return;

        for (var i = 0; i < state.ingamewars.Length; i++) state.ingamewars[i] = new warinwars();
        var 长度前 = state.ingamewars.Length;

        var war = new KGWar.War().Name("Война за Огаден").Attacker("Сомали").Defender("Эфиопия");
        war.DecleredWar();
        // 模拟焦点层重跑: TimeScript 执行完才把 now_focus 置 -1, active() 抛异常就下一 tick 再来
        war.DecleredWar();
        war.DecleredWar();

        var 条数 = state.ingamewars.Count(w => w.is_going);
        断言(条数 == 1, $"同一场战争重复声明应只留一条, 实剩{条数}条");
        断言(state.ingamewars.Length == 长度前 + 1,
            $"数组只应扩容一次, 实从{长度前}到{state.ingamewars.Length}(否则存档会持续膨胀)");
        通过("重复声明不再追加, 数组不膨胀");
    }

    // ---- 第 1 项: 去重必须把"事件写的中文战名"和"焦点写的俄文战名"认成同一场 ----
    void 战争去重()
    {
        GD.Print("[战争] 同场战争去重");
        var state = GameHost.Booted ? GameHost.State : null;
        断言(state != null && state.ingamewars != null, "GameHost 应已启动并持有 gameState");
        if (state == null || state.ingamewars == null) return;

        // 清掉进行中的战争, 只留本用例要的两条, 避免历史存档残留干扰
        for (var i = 0; i < state.ingamewars.Length; i++)
            state.ingamewars[i] = new warinwars();

        // Event376 写入的形态: new_events_text 里逐字带空格的中文
        state.ingamewars[15] = new warinwars
        {
            name_war = " 欧 加 登 战 争", side1 = " 索 马 里", side2 = " 埃 塞 俄 比 亚", is_going = true,
        };
        // 焦点层 Wars.O 追加的形态: 俄文原名
        state.ingamewars[16] = new warinwars
        {
            name_war = "Война за Огаден", side1 = "Сомали", side2 = "Эфиопия", is_going = true,
        };
        GameHost.去重战争();

        var 进行中 = state.ingamewars.Count(w => w.is_going);
        断言(进行中 == 1, $"同一场欧加登战争应只剩一条, 实剩{进行中}条");
        // 不能把唯一那条也关掉(战争凭空消失); 留存的那条必须是完整定义
        if (进行中 == 1)
        {
            var 留下 = state.ingamewars.First(w => w.is_going);
            断言(归(留下.name_war) == 归("Война за Огаден"), "留存的必须是欧加登战争本体");
        }
        通过("中文带空格与俄文两条被收拢为一场");
    }

    // ---- 第 5 项: 军事实力要带出上期结算的增减 ----
    void 军队力量带增减()
    {
        GD.Print("[派系] 军事实力增减");
        var 方法 = typeof(FactionPane).GetMethod("ArmyPower", Statics);
        断言(方法 != null, "FactionPane.ArmyPower 应存在");
        if (方法 == null) return;

        var state = 新状态();
        state.data[22] = 1234;      // 军事实力 123.4
        state.data_old[22] = 56;    // 上期 +5.6
        var 项 = (System.Collections.Generic.Dictionary<string, object>)方法.Invoke(null, new object[] { state });
        断言(项.ContainsKey("text") && 项.ContainsKey("tip"), "快照应同时给出 text 与 tip");
        断言((string)项["text"] == "123.4", $"军事实力文本应为123.4, 实为{项["text"]}");
        断言(((string)项["tip"]).Contains("+5.6"), $"tip 应含上期增减 +5.6, 实为{项["tip"]}");

        state.data_old[22] = -40;   // 上期 -4.0
        var 负 = (System.Collections.Generic.Dictionary<string, object>)方法.Invoke(null, new object[] { state });
        断言(((string)负["tip"]).Contains("-4.0"), $"减少时应显示 -4.0, 实为{负["tip"]}");
        通过("text 是数值、tip 带符号增减");
    }

    // ---- 第 2 项: 斯洛伐克块必须在场景里写死归属(否则按中文名匹配不上又并回捷克斯洛伐克) ----
    void 地图分裂块归属()
    {
        GD.Print("[地图] 斯洛伐克块归属");
        using var 文件 = Godot.FileAccess.Open("res://scenes/地图/地图.tscn", Godot.FileAccess.ModeFlags.Read);
        断言(文件 != null, "地图场景应可读");
        if (文件 == null) return;
        var 全文 = 文件.GetAsText();
        // 定位 part_003.0 那段节点声明, 只检查它自己的 metadata 块
        var 起 = 全文.IndexOf("name=\"part_003.0\"", StringComparison.Ordinal);
        断言(起 >= 0, "地图场景里应有 part_003.0(Slovak)");
        if (起 < 0) return;
        var 段 = 全文.Substring(起, Math.Min(400, 全文.Length - 起));
        var 下一节点 = 段.IndexOf("[node ", 1, StringComparison.Ordinal);
        if (下一节点 > 0) 段 = 段[..下一节点];
        断言(段.Contains("metadata/idx = 98"), $"part_003.0 应写死 idx = 98(斯洛伐克), 实际段落:\n{段}");
        断言(段.Contains("metadata/idx_fixed = true"), "part_003.0 应标记 idx_fixed, 否则会被按名字重映射回母国");
        // 国家名表里 98 必须是斯洛伐克, 卡住"索引用错位置"这种隐性错误
        var 名表项 = 国家名(98);
        断言(名表项.Replace(" ", "") == "斯洛伐克", $"国家名表第98项应是斯洛伐克, 实为[{名表项}]");
        通过("part_003.0 → idx 98 且不会被重映射覆盖");
    }

    static string 国家名(int index)
    {
        using var 文件 = Godot.FileAccess.Open("res://data/Country_en.txt", Godot.FileAccess.ModeFlags.Read);
        if (文件 == null) return "";
        var 行 = 文件.GetAsText().Split('\n');
        return index >= 0 && index < 行.Length ? 行[index].Trim() : "";
    }


    void 概览修正含东方罗马()
    {
        GD.Print("[概览] 修正表含东方罗马");
        var 字段 = typeof(OverviewPane).GetField("概览修正", Statics);
        断言(字段 != null, "OverviewPane.概览修正 应存在");
        if (字段 == null) return;
        var 表 = (int[])字段.GetValue(null);
        断言(表.Contains(27), "概览修正表缺少 27(东方罗马)");
        // ChangeText 取 old_modify_texts[num], 越界会直接抛 —— 这里顺手卡住上限
        断言(表.All(i => i >= 0 && i <= 60), "概览修正编号必须在 ChangeText 可读范围内(0..60)");
        // 原版展示列表的关键成员不应被改动
        foreach (var 必有 in new[] { 15, 0, 2, 3, 6, 11, 28, 29, 30, 31, 46, 60 })
            断言(表.Contains(必有), $"概览修正表缺少原有条目 {必有}");

        // 光在表里还不够: 概览真正显示时走的是原版 ChangeText, 27 必须能取到名称与描述.
        // 数据表缺项会让 old_modify_texts[27]/old_modify_desc[27] 越界抛异常, 概览整页白掉.
        var 取文本 = typeof(OverviewPane).GetMethod("ModifierText", Statics);
        断言(取文本 != null, "OverviewPane.ModifierText 应存在");
        if (取文本 != null)
        {
            var 结果 = 取文本.Invoke(null, new object[] { 27, true });
            var 名 = (string)结果.GetType().GetField("Item1").GetValue(结果);
            var 述 = (string)结果.GetType().GetField("Item2").GetValue(结果);
            // 原版 ChangeText 统一把名称包成 <color=red>…</color>, 概览按 BBCode 渲染;
            // 这里剥掉标签再比对, 顺带确认 27 的输出格式与其他 buff 一致(否则才是"显示不出来").
            断言(System.Text.RegularExpressions.Regex.Replace(名, "<[^>]+>", "").Replace(" ", "") == "东方罗马",
                $"27 的名称应是东方罗马, 实为[{名}]");
            断言(!string.IsNullOrEmpty(述), "27 的描述不应为空(否则概览里是一条没有说明的条目)");
        }
        通过("27 已在表内, 且能取到名称/描述");
    }

    // ---- 第 3 项: 存档导出/导入必须走平台委托(安卓 SAF 的 content:// 只能由桥层实现) ----
    void 存档导出走平台委托()
    {
        GD.Print("[存档] 导出/导入走平台委托");
        var 读 = typeof(SaveLibrary).GetField("读用户文件", Statics);
        var 写 = typeof(SaveLibrary).GetField("写用户文件", Statics);
        断言(读 != null && 写 != null, "SaveLibrary 应暴露读/写用户文件委托供桥层注入");

        // 桌面分支: 委托实现本身要能读写真实文件(安卓 URI 分支只能在真机验证)
        var 临时 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cml_selfcheck_export.dat");
        var 内容 = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        SaveLibrary.写用户文件(临时, 内容);
        断言(System.IO.File.Exists(临时) && System.IO.File.ReadAllBytes(临时).SequenceEqual(内容),
            "写用户文件应真的写出内容(0 字节就是安卓那个 bug 的形态)");
        var 回读 = SaveLibrary.读用户文件(临时);
        断言(回读.SequenceEqual(内容), "读用户文件应读回同样内容");
        System.IO.File.Delete(临时);
        通过("导出/导入不再直接 File.Copy, 桌面路径读写正常");
    }

    static GameState 新状态()
    {
        var state = new GameState();
        GameStateFactory.Fill(state);
        for (var i = 0; i < state.is_party_enabled.Length; i++) state.is_party_enabled[i] = true;
        return state;
    }
}
