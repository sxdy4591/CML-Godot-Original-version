// GDScript 与逻辑层之间唯一的门面: 查表 + 类型转换 + 信号.
// GDScript 侧统一用 snake_case: request / act / panel_snapshot / map_highlight / scene_requested / toast.
using CML.Logic;
using CML.Logic.Panes;
using CML.Logic.Port;
using Godot;

namespace CML.Bridge;

public partial class UiBridge : Node
{
    public static UiBridge Instance { get; private set; }

    bool _retireOpen;

    const string PanelSnapshotSignal = "panel_snapshot";
    const string MapHighlightSignal = "map_highlight";
    const string SceneRequestedSignal = "scene_requested";
    const string ToastSignal = "toast";
    // 任何面板动作都可能改数值; 常驻顶栏靠这个信号即时刷新, 不必等自己的轮询窗口
    const string DataChangedSignal = "data_changed";
    // 成就解锁提示 / 事件内指定音乐(音频总管监听)
    const string AchievementSignal = "achievement_unlocked";
    const string EventMusicSignal = "event_music";
    // 1986 抉择面板显隐: 原版 TimeScript.Reborn 在 1986-1-1 自动打开 ending(逻辑层状态), 桥层只转发变化
    const string RetireChangedSignal = "retire_changed";
    // 事件界面选项快捷键(逻辑层 ShortcutPane 240..247 的语义): 视图据此勾选/上下移动
    const string EventShortcutSignal = "event_shortcut";
    // 领土块/国家意识形态被控制台改动: 地图按新数据重取一次快照
    const string MapDirtySignal = "map_dirty";
    // 自动化一轮结束的汇报文字(外交场景的自动提示控件显示)
    const string AutoReportSignal = "auto_report";

    // 原版 TimeScript 只存在于外交场景(含地图模式); 其它界面里时间与事件倒计时都停
    const string DiplomacyScene = "res://scenes/外交/外交.tscn";

    // 信号必须在任何场景脚本 _ready 连接之前注册, 放 _EnterTree 比 _Ready 更早.
    public override void _EnterTree()
    {
        AddUserSignal(PanelSnapshotSignal, new Godot.Collections.Array { "panel", "data" });
        AddUserSignal(MapHighlightSignal, new Godot.Collections.Array { "indices" });
        AddUserSignal(SceneRequestedSignal, new Godot.Collections.Array { "path" });
        AddUserSignal(ToastSignal, new Godot.Collections.Array { "text" });
        AddUserSignal(DataChangedSignal, new Godot.Collections.Array());
        AddUserSignal(AchievementSignal, new Godot.Collections.Array { "number" });
        AddUserSignal(EventMusicSignal, new Godot.Collections.Array { "name" });
        AddUserSignal(RetireChangedSignal, new Godot.Collections.Array { "open" });
        AddUserSignal(EventShortcutSignal, new Godot.Collections.Array { "code" });
        AddUserSignal(MapDirtySignal, new Godot.Collections.Array());
        AddUserSignal(AutoReportSignal, new Godot.Collections.Array { "text" });
    }

    public override void _Ready()
    {
        Instance = this;
        // 存档导出/导入的目标可能是安卓 SAF 的 content:// URI(System.IO 写不进去,
        // 只会留下 0 字节文件). 平台实现注入到逻辑层, 逻辑层不引用 Godot 类型.
        SaveLibrary.读用户文件 = DocumentFiles.Read;
        SaveLibrary.写用户文件 = DocumentFiles.Write;
        UiEvents.SceneRequested += OnScene;
        UiEvents.ToastRequested += OnToast;
        UiEvents.UnhandledSceneRequested += OnUnhandledScene;
        UiEvents.EventMusicRequested += OnEventMusic;
        UiEvents.EventShortcutRequested += OnEventShortcut;
        UiEvents.MapDirty += OnMapDirty;
        UiEvents.AutoReported += OnAutoReport;
        // 原版 SceneManager.LoadScene 的出口: compat 只发原始场景名, 由桥层转成场景请求
        UnityEngine.SceneManagement.SceneRouter.Requested += UiEvents.RequestScene;
        // 设置页的难度([ui] difficulty)必须在 Boot 之前落到原版的 our_diff_in,
        // GameState.diff 才会在 Global.Init 里读对, 开局数据/难度系数才按模式区分.
        GameHost.SetDifficulty(ReadDifficulty());
        GameHost.Boot();        GD.Print($"[UiBridge] 内核启动完成, 已注册面板: {string.Join(",", PanelRouter.Names)}");
        _retireOpen = GameHost.RetireOpen;
        // 移植版没有 Steam: 成就解锁状态存在 playerprefs, 启动时灌回所有 achievements 实例
        AchievementCenter.Restore(ReadAchievements());
    }

    public override void _ExitTree()
    {
        UiEvents.SceneRequested -= OnScene;
        UiEvents.ToastRequested -= OnToast;
        UiEvents.UnhandledSceneRequested -= OnUnhandledScene;
        UiEvents.EventMusicRequested -= OnEventMusic;
        UiEvents.EventShortcutRequested -= OnEventShortcut;
        UiEvents.MapDirty -= OnMapDirty;
        UiEvents.AutoReported -= OnAutoReport;
        Instance = null;
    }

    public override void _Process(double delta)
    {
        if (!GameHost.Booted) return;
        // 场景切换有两条路(原版 LoadScene 与 全局管理.request_scene_change), 所以每帧按当前场景判定,
        // 不依赖 OnScene: 只有外交场景(含地图模式)推进时间.
        GameHost.SetMainScene(GetTree().CurrentScene?.SceneFilePath == DiplomacyScene);
        // 自动存档/战争去重/自动化/地图扫描/事件倒计时全在逻辑层按时序推进;
        // 桥层只剩两件事: 每帧叫一次, 把"高亮集合变了"翻成信号.
        GameHost.Tick(delta);
        // 原版 Reborn 打开/关闭 ending 时, 视图需要跟着弹出/收起 1986 抉择
        var retire = GameHost.RetireOpen;
        if (retire != _retireOpen)
        {
            _retireOpen = retire;
            EmitSignal(RetireChangedSignal, retire);
        }
        // 原版 Set(n) 与自建 Unlock 都只是写 ach_this, 这里做差分把"新解锁"翻成信号并落盘
        var unlocked = AchievementCenter.DrainNewUnlocks();
        if (unlocked.Count > 0)
        {
            foreach (var number in unlocked) EmitSignal(AchievementSignal, number);
            SaveAchievements();
        }
        if (MapPane.ConsumeDirty()) EmitSignal(MapHighlightSignal, UiVariant.ToArray(MapPane.HighlightList()));
    }

    // 桥层自己读 playerprefs 的 [ui] difficulty: UISettings 的 _cfg 要等它自己的 _Ready 才建,
    // 这里在 Boot 之前调用会拿到 null.
    static string ReadAchievements()
    {
        var cfg = new Godot.ConfigFile();
        cfg.Load("user://playerprefs.ini");
        return (string)cfg.GetValue("ui", "achievements", "");
    }

    static void SaveAchievements()
    {
        var cfg = new Godot.ConfigFile();
        cfg.Load("user://playerprefs.ini");
        cfg.SetValue("ui", "achievements", AchievementCenter.SaveString());
        cfg.Save("user://playerprefs.ini");
    }

    static int ReadDifficulty()
    {
        var cfg = new Godot.ConfigFile();
        cfg.Load("user://playerprefs.ini");
        return (int)cfg.GetValue("ui", "difficulty", 2);
    }

    // GDScript 入口
    public void request(string panel)
    {
        PanelRouter.TryGet(panel, out var handler);
        EmitSignal(PanelSnapshotSignal, panel, UiVariant.ToDictionary(handler.Snapshot()));
    }

    // 自动化类别勾选由 GDScript 落盘(playerprefs), 启动/切场景时再推回来.
    // 勾选真值在逻辑层 Automation, bridge 只搬运.
    public void set_auto_types(string text) => Automation.SetTypesString(text);
    // 周期型决议的自动勾选: 逐条独立(下标清单 "24,25"), 没有总开关
    public void set_auto_decisions(string text) => Automation.SetDecisionTypesString(text);
    // 外交扩张三组开关(贸易/经济联盟/军事联盟)的勾选状态; 真值在逻辑层, 设置页只读写 "0,2" 这类组号串.
    public void set_auto_diplo(string text) => Automation.SetDiplomacyString(text);

    // 1986 抉择的入口是否出现: 原版 CascadScrupt 判定(1986 年后), 桥层只转发结果
    public bool retire_available() => RetirePane.Available();

    // 金手指开关的真值在逻辑层 ShortcutPane(设置页只显示与转发)
    public bool gold() => ShortcutPane.GoldFinger;

    // 自动存档开关(0关/1每月/2半年)与保存槽位(1..5): 设置页落盘在 playerprefs,
    // 原版真值在 GlobalScript.autosavej / savePlace, 进游玩场景时推回.
    public void set_save_options(int autosave, int saveplace)
        => GameHost.SetSaveOptions(autosave, saveplace);

    // 自动存档目标槽(0=关闭): 存档界面的行按钮设定后由 GDScript 落盘, 进游玩场景时推回来
    public void set_auto_slot(int slot) => GameHost.SetAutoSlot(slot);

    // 专辑包: 条目名按 zip 规范解码(有 UTF-8 标志用 UTF-8, 否则 GBK), 解压与进度仍由 GDScript 做.
    // Godot 的 ZIPReader 只会按 UTF-8 解条目名, Windows 下 GBK 打包的音乐包会整片乱码.
    public Godot.Collections.Array zip_entry_names(string path)
    {
        var result = new Godot.Collections.Array();
        foreach (var name in AlbumImport.EntryNames(path)) result.Add(name);
        return result;
    }

    // 解压 zip 里第 index 个条目到目标路径(条目名编码问题在逻辑层处理, 不走 Godot 的 ZIPReader)
    public void zip_extract_entry(string zip, int index, string target)
        => AlbumImport.ExtractEntry(zip, index, target);

    // 读 text 文件: 按 UTF-8 严格校验, 失败则 GBK(专辑 info.json 常见 GBK)
    public string read_text(string path) => AlbumImport.ReadText(path);

    // 成就提示弹窗只需标题/描述: 桥层做一次查表转发, 不让视图去拉整页快照.
    public Godot.Collections.Array achievement_text(int number)
    {
        var result = new Godot.Collections.Array();
        for (var i = 0; i < AchievementCatalog.Count; i++)
        {
            if (AchievementCatalog.Numbers[i] != number) continue;
            result.Add(AchievementCatalog.Titles[i]);
            result.Add(AchievementCatalog.Descs[i].Replace("|", "\n"));
            // 第三项: 在线图标地址(右下角解锁弹窗与成就页共用同一张图)
            result.Add(AchievementCatalog.IconUrl(i));
            return result;
        }
        return result;
    }

    public void act(string panel, string action, Godot.Collections.Array args)
    {
        PanelRouter.TryGet(panel, out var handler);
        handler.Act(action, UiVariant.FromArray(args));
        EmitSignal(DataChangedSignal);
    }

    // 场景切换由桥层直接执行: 原版 LoadScene 的唯一出口.
    // 事件请求发生在快照/泵回调中, 同步 ChangeSceneToFile 会释放当前场景,
    // 因此统一延迟到帧末执行.
    void OnScene(string path)
    {
        GD.Print($"[OnScene] 切场景: {path}");
        EmitSignal(SceneRequestedSignal, path);
        GetTree().CallDeferred("change_scene_to_file", path);
    }
    void OnToast(string text) => EmitSignal(ToastSignal, text);
    void OnEventMusic(string name) => EmitSignal(EventMusicSignal, name);
    void OnEventShortcut(int code) => EmitSignal(EventShortcutSignal, code);
    void OnMapDirty() => EmitSignal(MapDirtySignal);
    void OnAutoReport(string text) => EmitSignal(AutoReportSignal, text);
    void OnUnhandledScene(string name) => GD.PushError($"原版场景未映射: {name}");
}
