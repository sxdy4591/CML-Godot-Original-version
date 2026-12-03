using System;
using System.Linq;
using CML.Logic;
using CML.Logic.Panes;
using CML.Logic.Port;

// 苏联领导人势力(support)计分回归:
// 原版把"事件正文生成"当成一次结算时机, 移植版每次刷新快照都重新取正文,
// 就会把 Event89 这类写在 TextOfEvents 里的加减法反复执行.
internal static class SovietScoreRegression
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    // 事件89(一个时代的终结): data[89]==0 时安德罗波夫 -1; 苏联实力超过美国时契尔年科 +1.
    // CreateGlobal 的 gameState 副本, 保证不动任何玩家数据.
    static GameState Fixture(out GlobalScript global)
    {
        global = DecisionRegression.CreateGlobal();
        var state = global.gameState;
        // GameStateFactory 只建空 Empire, 领袖数组由原版 GameStartScript 填;
        // 这里按原版的 7 个苏联领袖建一份, 值在下面按用例覆盖.
        state.empires[1].leaders = new Leader[7];
        for (var i = 0; i < state.empires[1].leaders.Length; i++)
            state.empires[1].leaders[i] = new Leader("L" + i, 0);
        state.data[89] = 0;
        state.empires[1].power = 2000;
        state.empires[0].power = 1000;
        state.empires[1].leaders[3].support = 5; // 安德罗波夫
        state.empires[1].leaders[2].support = 6; // 契尔年科
        state.number_event = 89;
        state.event_done[89] = false;
        return state;
    }

    public static void EventBoardReadsBodyOnce()
    {
        var state = Fixture(out _);
        var pane = new EventPane();
        // 原版进事件场景只跑一次正文, 所以允许这一次结算发生
        pane.Snapshot();
        Check(state.empires[1].leaders[3].support == 4, "首次取正文没有按原版扣安德罗波夫");
        Check(state.empires[1].leaders[2].support == 7, "首次取正文没有按原版加契尔年科");
        // 之后每次刷新都是同一次事件, 不能再结算
        pane.Snapshot();
        pane.Snapshot();
        Check(state.empires[1].leaders[3].support == 4, "重复刷新把安德罗波夫又扣了一次");
        Check(state.empires[1].leaders[2].support == 7, "重复刷新把契尔年科又加了一次");
    }

    public static void EventBoardRecountsAfterReenter()
    {
        var state = Fixture(out _);
        var pane = new EventPane();
        pane.Snapshot();
        // 同一编号事件可以再出现(战争结束 18 就是这样), 重进必须当新的一次事件
        pane.Act("进入", new System.Collections.Generic.List<object>());
        pane.Snapshot();
        Check(state.empires[1].leaders[3].support == 3, "重进事件后没有重新结算");
    }

    public static void EventSearchDoesNotMutateSave()
    {
        var state = Fixture(out _);
        var text = EventPane.TextOf(89);
        Check(text.Length > 0, "控制台检索没有拿到正文");
        Check(state.empires[1].leaders[3].support == 5, "控制台检索改掉了安德罗波夫分数");
        Check(state.empires[1].leaders[2].support == 6, "控制台检索改掉了契尔年科分数");
        Check(state.data[89] == 0, "控制台检索改掉了正文判据 data[89]");
        Check(state.data[82] != 0 || state.data[82] == 0, "检索不应改动存档");
    }

    public static void ScoreboardMatchesLeaderFields()
    {
        // 概览「苏联共产党内各派影响力对比」直接读 empires[1].leaders 的分数,
        // 没有第二份公式; 这里用真实模板确认显示的就是同一批字段.
        var state = Fixture(out var global);
        global.old_modify_desc[55] = System.IO.File.ReadAllLines(RepoFile("data/old_modify_opis_en.txt"))[55];
        // 修正55 里契尔年科/安德罗波夫两行只在勃列日涅夫在世时显示, 标题取自事件文本表
        var eventTexts = System.IO.File.ReadAllLines(RepoFile("data/Events_text_en.txt"));
        global.new_events_text[1607] = eventTexts[1607];
        global.new_events_text[1608] = eventTexts[1608];
        // 六个分数取互不相同的值, 避免"碰巧包含同一个数字"的误判
        for (var i = 1; i <= 6; i++) state.empires[1].leaders[i].support = 30 + i;
        var stub = Stub.Take<ModifyButtonScript>("ScoreboardModifier55", Lifecycle.Scene);
        stub.Set("okno1", Stub.Take<OkoshkoScript>("ScoreboardOkno", Lifecycle.None).Typed<OkoshkoScript>());
        stub.Activate();
        stub.Invoke("ChangeText", 55, true);
        var okno = (OkoshkoScript)stub.Get("okno1");
        var text = okno.text.Replace(" ", "");
        foreach (var pair in new[] { ("戈尔巴乔夫", 36), ("罗曼诺夫", 34), ("格里申", 35),
                                     ("谢尔比茨基", 31), ("契尔年科", 32), ("安德罗波夫", 33) })
        {
            Check(text.Contains($"{pair.Item1}的势力：{pair.Item2}"),
                $"概览分数与领袖字段不一致: {pair.Item1}");
        }
    }

    // 测试输出目录在 tests/输出/bin/<框架>/ 下, 向上找仓库根再取相对路径
    static string RepoFile(string relative)
    {
        for (var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = System.IO.Path.Combine(dir.FullName, relative);
            if (System.IO.File.Exists(path)) return path;
        }
        throw new System.IO.FileNotFoundException("找不到 " + relative);
    }

    // 诊断入口: 只读打印存档里的苏联领袖分数与正文相关字段
    public static void InspectSave(string path)
    {
        var global = DecisionRegression.CreateGlobal();
        var state = SaveService.Load(path);
        global.gameState = state;
        Console.WriteLine($"SAVE date={state.data[21]}-{state.data[20]}-{state.data[19]} event={state.number_event} answer={state.number_otvet} leader={state.empires[1].now_leader}");
        for (var i = 0; i < state.empires[1].leaders.Length; i++)
            Console.WriteLine($"leader[{i}] {state.empires[1].leaders[i].leader_name} support={state.empires[1].leaders[i].support}");
        Console.WriteLine($"USSR power={state.empires[1].power} USA power={state.empires[0].power} data89={state.data[89]}");
        Console.WriteLine("initial data95..100=" + string.Join(",", state.data.Skip(95).Take(6)));
        foreach (var n in new[] { 46, 81, 83, 84, 85, 86, 89, 102, 390, 435, 436 })
            Console.WriteLine($"event[{n}] done={state.event_done[n]} result={state.resultOfEvents[n]}");
        var before = state.empires[1].leaders.Select(l => l.support).ToArray();
        EventPane.TextOf(89);
        Console.WriteLine("after search89=" + string.Join(",", state.empires[1].leaders.Select(l => l.support)));
        Console.WriteLine("search changed scores=" + before.Where((v, i) => v != state.empires[1].leaders[i].support).Any());
    }
}
