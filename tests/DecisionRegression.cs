using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CML.Logic;
using CML.Logic.Panes;
using CML.Logic.Port;

// 先 dotnet build 主项目，再 dotnet run --project tests/DecisionRegression.csproj。
// 调用真实游戏程序集；不启动 Godot，不读写玩家存档。
internal static class DecisionRegression
{
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--inspect-soviet")
        {
            SovietScoreRegression.InspectSave(args[1]);
            return 0;
        }
        var tests = new Action[] { ReloadPreservesCompletion, RebuildPreservesCompletion,
            OldDecisionArraysKeepTheirFlags, ClickOnceAndInvalidateMap, CooldownCanBeReset,
            KoreaEventRegression.RequirementsAndDateBoundaries,
            KoreaEventRegression.MilitaryRecoverySurvivesReload,
            KoreaEventRegression.PoliticalAndWarGatesRemainIntact,
            KoreaEventRegression.ClockDispatchesWithoutOverwritingPendingEvent,
            KoreaEventRegression.SupportChoiceIsSeparateFromTrigger,
            SovietScoreRegression.EventBoardReadsBodyOnce,
            SovietScoreRegression.EventBoardRecountsAfterReenter,
            SovietScoreRegression.EventSearchDoesNotMutateSave,
            SovietScoreRegression.ScoreboardMatchesLeaderFields };
        var failures = 0;
        foreach (var test in tests)
        {
            try { test(); Console.WriteLine("PASS " + test.Method.Name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + test.Method.Name + ": " + error); }
        }
        return failures == 0 ? 0 : 1;
    }

    internal static GlobalScript CreateGlobal()
    {
        var state = new GameState();
        GameStateFactory.Fill(state);
        state.names1 = new string[100];
        state.names2 = new string[100];
        Array.Fill(state.names1, "name");
        Array.Fill(state.names2, "name");
        var global = new GlobalScript { gameState = state, new_texts = new string[800] };
        // 构建决议时会读取各类文案；用占位文本隔离资源加载。
        foreach (var field in typeof(GlobalScript).GetFields())
            if (field.FieldType == typeof(string[]))
            {
                var texts = new string[2000];
                Array.Fill(texts, "test");
                field.SetValue(global, texts);
            }
        Array.Fill(global.dlc, true);
        GlobalScript.inst = global;
        typeof(GameHost).GetProperty(nameof(GameHost.Global)).GetSetMethod(true).Invoke(null, new object[] { global });
        return global;
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static int TaiwanOwner(GameState state) => (int)typeof(MapPane)
        .GetMethod("ResolveCountry", BindingFlags.Static | BindingFlags.NonPublic)
        .Invoke(null, new object[] { state, 38 });

    static void ReloadPreservesCompletion()
    {
        var global = CreateGlobal();
        global.CreateDecisions();
        global.gameState.decisions[7].active(); // 真实武力收回效果（非文革分支）
        global.gameState.completedDecisions[17] = true;
        global.gameState.completedDecisions[24] = true;
        global.gameState.desnull[24] = 4;
        Check(TaiwanOwner(global.gameState) == 1, "收回后台湾应归中国");
        var path = Path.Combine(AppContext.BaseDirectory, "decision-regression.save");
        for (var round = 0; round < 2; round++)
        {
            SaveService.Save(global.gameState, path);
            var loaded = SaveService.Load(path);
            Check(loaded.decisions == null, "决议委托不应序列化");
            GameStateFactory.EnsureCapacity(loaded);
            global.gameState = loaded;
            // LoadInScript 在补齐旧档后连续重建两次。
            global.CreateDecisions();
            global.CreateDecisions();
            Check(loaded.completedDecisions[7], "读档清空了武力收回完成记录");
            Check(loaded.completedDecisions[17], "读档清空了一次性决议");
            Check(loaded.completedDecisions[24] && loaded.desnull[24] == 4, "读档改变了周期决议冷却");
            Check(TaiwanOwner(loaded) == 1, "读档后台湾脱离中国");
            var item = Items(new DecisionPane())[7];
            Check((bool)item["completed"] && !(bool)item["available"], "已完成决议重新可点");
        }
    }

    static void RebuildPreservesCompletion()
    {
        var global = CreateGlobal();
        global.CreateDecisions();
        for (var i = 0; i < global.gameState.decisions.Length; i++)
            global.gameState.completedDecisions[i] = i % 2 == 0;
        for (var round = 0; round < 3; round++) global.CreateDecisions();
        for (var i = 0; i < global.gameState.decisions.Length; i++)
            Check(global.gameState.completedDecisions[i] == (i % 2 == 0), "刷新改变完成位 " + i);
    }

    static void OldDecisionArraysKeepTheirFlags()
    {
        foreach (var length in new[] { 20, 38, 40 })
        {
            var global = CreateGlobal();
            global.gameState.completedDecisions = new bool[length];
            global.gameState.completedDecisions[7] = true;
            global.CreateDecisions();
            Check(global.gameState.completedDecisions[7], "首次建池丢失旧记录，原长度 " + length);
            Check(global.gameState.completedDecisions.Length >= global.gameState.decisions.Length, "完成数组过短");
            Check(!global.gameState.completedDecisions[19], "未完成项被误标为完成");
        }
    }

    static List<Dictionary<string, object>> Items(DecisionPane pane)
    {
        var result = new List<Dictionary<string, object>>();
        foreach (var item in (List<object>)pane.Snapshot()["decisions"])
            result.Add((Dictionary<string, object>)item);
        return result;
    }

    static void ClickOnceAndInvalidateMap()
    {
        var global = CreateGlobal();
        var pane = new DecisionPane();
        Items(pane);
        var count = 0;
        global.gameState.decisions[17].condition = () => true;
        global.gameState.decisions[17].active = () => count++;
        var cache = typeof(MapPane).GetField("_cachedKey", BindingFlags.Static | BindingFlags.NonPublic);
        cache.SetValue(null, 123L);
        pane.Act("执行", new List<object> { 17L });
        Check(count == 1 && global.gameState.completedDecisions[17], "首次点击未完成");
        Check((long)cache.GetValue(null) == -1, "决议执行后地图仍使用旧归属缓存");
        global.gameState.decisions[17].condition = () => true;
        global.gameState.decisions[17].active = () => count++;
        pane.Act("执行", new List<object> { 17L });
        Check(count == 1, "重复动作重复执行了一次性决议");
        Check(!(bool)Items(pane)[17]["available"], "完成后快照仍可点击");
    }

    static void CooldownCanBeReset()
    {
        var global = CreateGlobal();
        var pane = new DecisionPane();
        Items(pane);
        var count = 0;
        global.gameState.completedDecisions[24] = true;
        global.gameState.desnull[24] = 1;
        Check(!(bool)Items(pane)[24]["available"], "冷却中可重复执行");
        // 模拟 TimeScript 月结算的合法复位，不应引入永久锁定周期决议的第二份状态。
        global.gameState.desnull[24] = 0;
        global.gameState.completedDecisions[24] = false;
        global.gameState.decisions[24].condition = () => true;
        global.gameState.decisions[24].active = () => count++;
        pane.Act("执行", new List<object> { 24L });
        Check(count == 1 && global.gameState.completedDecisions[24], "冷却复位后未能再次执行");
    }
}
