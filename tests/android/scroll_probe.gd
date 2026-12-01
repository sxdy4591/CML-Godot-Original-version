extends SceneTree

## 触摸滚动回归: 注入 ScreenTouch/ScreenDrag 序列, 看 ScrollContainer 真的滚了没有.
## 覆盖两个玩家报障点: 快捷键页(作弊段在列表下方)与派系页政策介绍.
## 必须带真实 DisplayServer 运行(--headless 下 Input.parse_input_event 不分发到 _input).
##
## 判定口径: 手指上划 120 逻辑像素 → 内容应向下滚 120, 且不能翻倍(引擎也滚时会被覆盖).

const 期望位移 := 120

var _失败: int = 0

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	await _探设置页()
	await _探派系页()
	print("RESULT ", "PASS" if _失败 == 0 else "FAIL(%d)" % _失败)
	quit(0 if _失败 == 0 else 1)

func _探设置页() -> void:
	var settings := load("res://scenes/设置/设置.tscn").instantiate() as Control
	root.add_child(settings)
	root.get_node("UISettings").apply_font_scale(settings, 1.45)
	await process_frame
	await process_frame
	settings.call("_switch_page", 2)
	for _i in 6:
		await process_frame
	var scroll := settings.get_node("快捷键页/滚动") as ScrollContainer
	# 作弊段在列表下方: 证明它确实需要滚动才看得到
	var 作弊行 := settings.get_node("快捷键页/滚动/列表/Key100行") as Control
	var 屏外 := 作弊行.get_global_rect().position.y > scroll.get_global_rect().end.y
	print("SET 可滚=", scroll.get_v_scroll_bar().max_value - scroll.get_v_scroll_bar().page,
		" 作弊行需滚动=", 屏外)
	await _拖(scroll, scroll.get_global_rect().get_center(), "SET")
	# 作弊段末尾那行(Key112)本来在视口下方, 滚到底后必须真的进入可见区
	var 末行 := settings.get_node("快捷键页/滚动/列表/Key112行") as Control
	var 滚前可见 := scroll.get_global_rect().has_point(末行.get_global_rect().get_center())
	scroll.scroll_vertical = 100000
	await process_frame
	var 滚后可见 := scroll.get_global_rect().has_point(末行.get_global_rect().get_center())
	var 正确 := (not 滚前可见) and 滚后可见
	if not 正确:
		_失败 += 1
	print("SET 作弊末行 滚前可见=", 滚前可见, " 滚后可见=", 滚后可见,
		" ", "OK" if 正确 else "FAIL")
	settings.queue_free()
	await process_frame

func _探派系页() -> void:
	var faction := load("res://scenes/派系/派系.tscn").instantiate() as Control
	root.add_child(faction)
	await process_frame
	faction.call("_展开介绍")
	var text := faction.get_node("右栏政策介绍/介绍滚动/右栏政策介绍文案") as RichTextLabel
	text.text = "政策介绍测试行\n".repeat(80)
	await process_frame
	await process_frame
	var scroll := text.get_parent() as ScrollContainer
	print("POL 可滚=", scroll.get_v_scroll_bar().max_value - scroll.get_v_scroll_bar().page)
	await _拖(scroll, scroll.get_global_rect().get_center(), "POL")
	# 换一个命中点: 正文里不一定是 STOP 控件, 旧版就是在这里判错才滑不动
	scroll.scroll_vertical = 0
	await process_frame
	await _拖(scroll, scroll.get_global_rect().position + Vector2(60, 20), "POL顶部")
	faction.queue_free()
	await process_frame

## 手指从起点往上划, 内容应向下滚 期望位移
func _拖(scroll: ScrollContainer, 起点: Vector2, 标签: String) -> void:
	var 前 := scroll.scroll_vertical
	var touch := InputEventScreenTouch.new()
	touch.index = 0
	touch.pressed = true
	touch.position = 起点
	Input.parse_input_event(touch)
	await process_frame
	var 触摸 := root.get_node("触摸滚动")
	var 步 := 期望位移 / 6.0
	for i in 6:
		var drag := InputEventScreenDrag.new()
		drag.index = 0
		drag.position = 起点 + Vector2(0, -步 * (i + 1))
		drag.relative = Vector2(0, -步)
		Input.parse_input_event(drag)
		await process_frame
	var 松 := InputEventScreenTouch.new()
	松.index = 0
	松.pressed = false
	松.position = 起点 + Vector2(0, -期望位移)
	Input.parse_input_event(松)
	await process_frame
	var 实际 := scroll.scroll_vertical - 前
	var 判定 := "OK" if 实际 == 期望位移 else "FAIL(期望%d 实际%d)" % [期望位移, 实际]
	if 实际 != 期望位移:
		_失败 += 1
	print(标签, " 滚动 ", 前, "→", scroll.scroll_vertical, " ", 判定,
		" 目标=", 触摸.get("_目标"))
