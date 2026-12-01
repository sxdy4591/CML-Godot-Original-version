using MoonSharp.Interpreter;

namespace KGWar
{
	[MoonSharpUserData]
	public class War
	{
		private warinwars target_war;

		public War AmericanSupportAttacker
		{
			get
			{
				target_war.usa_place = 0;
				return this;
			}
		}

		public War AmericanSupportDefender
		{
			get
			{
				target_war.usa_place = 1;
				return this;
			}
		}

		public War SovietSupportAttacker
		{
			get
			{
				target_war.ussr_place = 0;
				return this;
			}
		}

		public War SovietSupportDefender
		{
			get
			{
				target_war.ussr_place = 1;
				return this;
			}
		}

		public warinwars CreateWar => target_war;

		public War()
		{
			target_war = new warinwars();
			target_war.is_going = true;
			target_war.diplo_done[0] = false;
			target_war.diplo_done[1] = false;
			target_war.ussr_place = -1;
			target_war.usa_place = -1;
		}

		public War Name(string name)
		{
			target_war.name_war = name;
			return this;
		}

		public War Attacker(int country)
		{
			target_war.side1 = GlobalScript.inst.gameState.allcountries[country].name;
			return this;
		}

		public War Attacker(string country)
		{
			target_war.side1 = country;
			return this;
		}

		public War Defender(int country)
		{
			target_war.side2 = GlobalScript.inst.gameState.allcountries[country].name;
			return this;
		}

		public War Defender(string country)
		{
			target_war.side2 = country;
			return this;
		}

		public War AttackerInfluence(int value)
		{
			target_war.infl1 = value;
			target_war.infl2 = 1000 - value;
			return this;
		}

		public War DefenderInfluence(int value)
		{
			target_war.infl1 = 1000 - value;
			target_war.infl2 = value;
			return this;
		}

		public War TickTime(int value)
		{
			target_war.fortnight_max = value;
			return this;
		}

		public bool IsGoing()
		{
			return target_war.is_going;
		}

		public War DecleredWar()
		{
			_ = GlobalScript.inst;
			GameState gameState = GlobalScript.inst.gameState;
			// [移植修复] 原版这里是无条件追加. 焦点 active() 并不保证只跑一次:
			// TimeScript.FocusesResearching 执行完才把 now_focus 置 -1, 中途抛异常就会下一 tick
			// 重跑; 读档重执行、新局再执行也会再调一次. 每重跑一次, ingamewars 就被追加一份
			// 同一场战争(同一个 target_war 引用) —— 玩家在战争界面看到多出来的一场欧加登战争,
			// 而且数组和存档持续膨胀. 事后去重只能补救显示, 挡不住膨胀, 所以在这里判引用:
			// 这一场已经在打就直接返回. 已结束的战争仍按原版重新追加, 游戏规则不变.
			for (int i = 0; i < gameState.ingamewars.Length; i++)
			{
				if (ReferenceEquals(gameState.ingamewars[i], target_war) && target_war.is_going)
				{
					return this;
				}
			}
			gameState.AddCells(1, ref gameState.ingamewars);
			gameState.ingamewars[gameState.ingamewars.Length - 1] = target_war;
			return this;
		}
	}
}
