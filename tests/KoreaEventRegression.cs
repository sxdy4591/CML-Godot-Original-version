using System;
using System.IO;
using System.Reflection;
using CML.Logic;
using CML.Logic.Port;
using ReqEventsDLC02;
using UnityEngine;

// 直接调用事件需求、时间派发和事件类，不复制触发公式。
internal static class KoreaEventRegression
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static GameState Eligible()
    {
        var global = DecisionRegression.CreateGlobal();
        global.CreateDecisions();
        var state = global.gameState;
        // 隔离其他一次性事件及资源危机，保留539待触发。
        Array.Fill(state.event_done, true);
        state.event_done[539] = false;
        state.data[5] = state.data[12] = state.data[13] = state.data[68] = 100;
        state.data[8] = 3000; // 收回台湾扣1500，扣后仍须避开预算危机事件14。
        state.data[21] = 1985;
        state.data[20] = 5;
        state.data[19] = 23;
        state.allcountries[46].SubGosstroy = 7;
        state.allcountries[10].Gosstroy = 1;
        state.allcountries[44].Gosstroy = 1;
        state.allcountries[38].Gosstroy = 0;
        // 真实武力收回决议，不手填完成位。
        state.decisions[7].active();
        return state;
    }

    static bool IsSelected(GameState state)
    {
        var number = -1;
        return ReqEventForDLC02.RequrementsDLC02(ref number, state) && number == 539;
    }

    public static void RequirementsAndDateBoundaries()
    {
        var state = Eligible();
        Check(IsSelected(state), "满足条件时539未被选中");
        state.data[19] = 22;
        Check(!IsSelected(state), "539早于1985-05-23触发");
        state.data[19] = 1;
        state.data[20] = 6;
        Check(IsSelected(state), "错过5月23日后没有补触发");
        state.data[20] = 1;
        state.data[21] = 1986;
        Check(IsSelected(state), "跨年后无法补触发");
        state.event_done[539] = true;
        Check(!IsSelected(state), "已发生的539重复触发");
    }

    public static void MilitaryRecoverySurvivesReload()
    {
        var state = Eligible();
        Check(IsSelected(state), "收回台湾后应满足539");
        // 旧版读档建池清空完成位，独立复现它如何切断韩国事件前置。
        state.completedDecisions[7] = false;
        Check(!IsSelected(state), "测试未覆盖完成位丢失造成的断链");
        GlobalScript.inst.gameState.decisions[7].active();
        var path = Path.Combine(AppContext.BaseDirectory, "korea-event-regression.save");
        for (var round = 0; round < 2; round++)
        {
            SaveService.Save(state, path);
            state = SaveService.Load(path);
            Check(state.decisions == null, "决议委托不应写入存档");
            GameStateFactory.EnsureCapacity(state);
            GlobalScript.inst.gameState = state;
            GlobalScript.inst.CreateDecisions();
            GlobalScript.inst.CreateDecisions();
            Check(IsSelected(state), "连续读档使539的台湾前置丢失");
        }
    }

    public static void PoliticalAndWarGatesRemainIntact()
    {
        var blockers = new Action<GameState>[] {
            s => s.ingamewars[0].is_going = true,
            s => s.allcountries[10].parts[0] = true,
            s => s.allcountries[46].parts[0] = true,
            s => s.allcountries[10].puppetOf = 1,
            s => s.allcountries[10].Gosstroy = 3,
            s => s.allcountries[46].SubGosstroy = 6,
            s => s.allcountries[44].Gosstroy = 3,
            s => s.completedDecisions[7] = false,
        };
        foreach (var blocker in blockers)
        {
            var state = Eligible();
            blocker(state);
            Check(!IsSelected(state), "修复不应绕过既有政体/战争前置：" + blocker.Method.Name);
        }
        foreach (var system in new[] { 1, 2 })
        {
            var state = Eligible();
            state.completedDecisions[7] = false;
            state.allcountries[38].Gosstroy = system;
            Check(IsSelected(state), "台湾原有政体分支不可触发：" + system);
        }
    }

    public static void ClockDispatchesWithoutOverwritingPendingEvent()
    {
        var state = Eligible();
        Stub.Take<MapChangesScript>("MapChanges", Lifecycle.None);
        var marker = Stub.Take<EventScript>("korea_event_marker", Lifecycle.Scene);
        marker.Set("sp", marker.Also<SpriteRenderer>()).Activate();
        marker.Go.SetActive(false);
        var clock = Stub.Take<TimeScript>("korea_clock", Lifecycle.None);
        clock.Set("global2", state);
        clock.Set("events", new[] { marker.Go });
        var script = marker.Typed<EventScript>();
        script.Reset(474);
        marker.Go.SetActive(true);
        clock.Invoke("EventsRequirements");
        Check(script.this_event == 474, "539覆盖了尚未处理的事件");
        marker.Go.SetActive(false);
        clock.Invoke("EventsRequirements");
        Check(marker.Go.activeSelf && script.this_event == 539, "真实时钟没有派发539，实际事件=" + script.this_event);
        Check(!state.event_done[539], "挂地图图标时就提前消耗了事件");
        Check(script.time == 104f, "未正确初始化事件倒计时");
    }

    static bool SupportAvailable(GameState state)
    {
        var stub = Stub.Take<Event539>("korea_event539", Lifecycle.Scene).Activate();
        var count = 0;
        var labels = new string[6];
        var buttons = new GameObject[6];
        for (var i = 0; i < buttons.Length; i++) buttons[i] = new GameObject("korea_choice" + i);
        stub.Typed<Event539>().VariantsOfEvents(ref count, ref labels, ref buttons);
        Check(count == 2, "539选项数异常");
        return buttons[0].activeSelf;
    }

    public static void SupportChoiceIsSeparateFromTrigger()
    {
        var state = Eligible();
        state.SKRebel = false;
        state.resultOfEvents[474] = 0;
        Check(IsSelected(state) && !SupportAvailable(state), "未援助光州不应阻止事件本身出现");
        state.SKRebel = true;
        state.resultOfEvents[474] = 2;
        Check(IsSelected(state) && !SupportAvailable(state), "未援助釜马不应获得支持选项");
        state.resultOfEvents[474] = 0;
        state.event_done[474] = false;
        Check(!SupportAvailable(state), "不能把默认结果0当作已完成前置");
        state.event_done[474] = true;
        Check(SupportAvailable(state), "满足两条援助前置仍不能支持学生");
        var stub = Stub.Take<Event539>("korea_event539_result", Lifecycle.Scene).Activate();
        var name = "";
        var text = "";
        stub.Typed<Event539>().ResultsOfEvents(ref name, ref text, 0);
        Check(state.allcountries[46].Gosstroy == 1 && state.allcountries[46].proprc,
            "支持选项没有正常结算韩国状态");
    }
}
