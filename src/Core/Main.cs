using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>Boot, main menu, new game / load, world generation in the background, return to menu.</summary>
public partial class Main : Node
{
	public static bool DevFlatClouds, DevNoWater;   // dev: --flatclouds / --nowater (perf comparison)
	public static Main I;
	GameWorld _game;
	Task<WorldMap> _gen;
	public string GenStage = "";

	public override void _Ready()
	{
		I = this;
		var args = OS.GetCmdlineUserArgs();
		Controls.Register();
		Db.Load();
		Audio.Init(this);
		Settings.Load();
		if (Array.IndexOf(args, "--worldpreview") >= 0)
		{
			var w = WorldGen.Generate();
			MapRender.Render(w, 1024, true).SavePng("user://world_preview.png");
			GD.Print("saved ", ProjectSettings.GlobalizePath("user://world_preview.png"));
			GetTree().Quit(); return;
		}
		int si = Array.IndexOf(args, "--shot");
		if (si >= 0)
		{
			float F(int k, float d) => args.Length > si + k && float.TryParse(args[si + k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
			var shot = new DevShot { X = F(1, 5200), Z = F(2, 13600), Yaw = F(3, 0), Pitch = F(4, -5), Hour = F(5, 10), Height = F(6, 2), SeasonDay = (int)F(7, 0), WeatherK = (int)F(8, 0) };
			if (args.Length > si + 9) shot.File = args[si + 9];
			AddChild(shot); return;
		}
		Foliage.Build();
		// BadWORLD: write the generated world for the editor and quit (--badworld-export=<dir>)
		if (BadWorld.Godot.BadWorldExporter.FromCommandLine() is { } badworld) { NfBadWorld.Export(badworld, this); GetTree().Quit(); return; }
		TreeImpostors.Bake(this);   // far trees: pictures of the real trees, rendered once at start-up
		// start generating the territory right away; the menu is up while it runs
		WorldGen.Progress = s => GenStage = s;
		_gen = Task.Run(() => WorldGen.Generate());
		Ui.Init(this);
		// BadWORLD: start a game, stand at x,z, report which of Tom's changes were applied (--badworldtest=x,z)
		if (args.FirstOrDefault(a => a.StartsWith("--badworldtest=")) is { } bwt) { NewGame("Tester", "", "hunter", 1); _ = NfBadWorld.RunTest(this, bwt.Split('=', 2)[1]); return; }
		int ai = Array.IndexOf(args, "--autoplay");
		if (ai >= 0) Settings.PauseOnFocusLoss = false; // dev runs must keep going in the background
		if (ai >= 0 && Array.IndexOf(args, "--uncapped") >= 0) { Settings.VSync = false; Settings.FpsLimit = 0; }   // --perf: real frame times
		if (ai >= 0 && Array.IndexOf(args, "--flatclouds") >= 0) DevFlatClouds = true;
		if (ai >= 0 && Array.IndexOf(args, "--nowater") >= 0) DevNoWater = true;
		if (ai >= 0) { NewGame("Tester", "", "hunter", 1); AutoShots(args); if (Array.IndexOf(args, "--selftest") >= 0) { var t = new SelfTest(); AddChild(t); t.Run(); } if (Array.IndexOf(args, "--perf") >= 0) { var t = new SelfTest(); AddChild(t); t.Perf(); } return; }
		Ui.MainMenu();
	}

	/// <summary>Dev: `-- --autoplay --shots 8,14 --look yaw,pitch --hour 10 --tp x,z` saves screenshots then quits.</summary>
	async void AutoShots(string[] args)
	{
		int i = Array.IndexOf(args, "--shots"); if (i < 0) return;
		var times = args[i + 1].Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
		float Arg(string k, int idx, float d) { int j = Array.IndexOf(args, k); if (j < 0) return d; var p = args[j + 1].Split(','); return idx < p.Length ? float.Parse(p[idx], System.Globalization.CultureInfo.InvariantCulture) : d; }
		double t0 = Time.GetTicksMsec() / 1000.0;
		int n = 0;
		foreach (var t in times)
		{
			while (Time.GetTicksMsec() / 1000.0 - t0 < t) await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
			if (_game?.Player != null)
			{
				if (Array.IndexOf(args, "--day") >= 0 && n == 0) { G.State.Minutes = Arg("--day", 0, 1) * 1440 + G.State.Minutes % 1440; _game.ApplySeason(true); }
				if (Array.IndexOf(args, "--weather") >= 0 && n == 0) { G.State.Weather.Kind = G.State.Weather.Next = (int)Arg("--weather", 0, 0); G.State.Weather.Until = G.State.Minutes + 999; G.State.Weather.Blend = 1; }
				if (Array.IndexOf(args, "--hour") >= 0 && n == 0) { G.State.Minutes = Math.Floor(G.State.Minutes / 1440) * 1440 + Arg("--hour", 0, 10) * 60; }
				if (Array.IndexOf(args, "--tp") >= 0 && n == 0) { float x = Arg("--tp", 0, 0), z = Arg("--tp", 1, 0); _game.Player.Teleport(new Vector3(x, G.World.GroundHeight(x, z) + 0.5f, z), _game.Player.Yaw); }
				// --region N: stand in the most wooded dry spot of region N (RegionId order), to look at its flora
				if (Array.IndexOf(args, "--region") >= 0 && n == 0)
				{
					var want = (RegionId)(int)Arg("--region", 0, 0); var W = G.World; float best = -1; Vector3 at = default;
					for (float z = 400; z < WorldMap.Size - 400; z += 200) for (float x = 400; x < WorldMap.Size - 400; x += 200)
					{
						if (W.RegionAt(x, z) != want || W.WaterDepth(x, z) > 0) continue;
						float d = Foliage.ForestDensity(W, x, z);
						if (Arg("--region", 1, 0) > 0) d = W.GroundNormalY(x, z) > 0.95f ? 1f - MathF.Abs(d - 0.1f) + Hash.F((int)x, (int)z, 3) * 0.05f : -1;   // --region N,1: open, flat ground
						if (d > best) { best = d; at = new Vector3(x, W.GroundHeight(x, z) + 0.5f, z); }
					}
					if (best >= 0) _game.Player.Teleport(at, _game.Player.Yaw);
				}
				// --lake / --river: stand on the shore facing the water (main lake; the first river, a third of the way down)
				if (Array.IndexOf(args, "--lake") >= 0 && n == 0 && G.World.Lakes.Count > 0)
				{
					var l = G.World.Lakes.Find(q => q.Main) ?? G.World.Lakes[0]; float x = l.X, z = l.Z;
					while (G.World.WaterDepth(x, z) > 0.05f && x < WorldMap.Size) x += 2;
					x += 2; _game.Player.Teleport(new Vector3(x, G.World.GroundHeight(x, z) + 0.5f, z), MathF.PI / 2);
				}
				if (Array.IndexOf(args, "--river") >= 0 && n == 0 && G.World.Rivers.Count > 0)
				{
					var r = G.World.Rivers[0]; int k = r.Pts.Count / 3; var p0 = r.Pts[k]; var p1 = r.Pts[k + 1];
					var d = new Vector2(p1.x - p0.x, p1.z - p0.z).Normalized(); var side = new Vector2(-d.Y, d.X);
					float off = p0.width * 0.5f + 7f; float x = p0.x + side.X * off, z = p0.z + side.Y * off;
					_game.Player.Teleport(new Vector3(x, G.World.GroundHeight(x, z) + 0.5f, z), MathF.Atan2(side.X, side.Y));
				}
				// --bloodtest: one of each blood sign laid out ahead (plain, bright, dark, drops, bloody bed), left to right
				if (Array.IndexOf(args, "--bloodtest") >= 0 && n == 1)
				{
					var pl = _game.Player; var fw = -new Basis(Vector3.Up, pl.Yaw).Z; var r = new Basis(Vector3.Up, pl.Yaw).X;
					for (int k = 0; k < 5; k++)
						for (int j = 0; j < 3; j++)
						{
							var p = pl.GlobalPosition + fw * (2.5f + j * 0.9f) + r * ((k - 2) * 1.1f);
							if (k < 4) Tracks.I.Add(p, TrackKind.Blood, fw, 0.45f, "reddeer", false, 0, (byte)(k + 1));
							else if (j == 0) Tracks.I.Add(p + fw * 0.6f, TrackKind.Bed, fw, 1.0f, "reddeer", false, 0, Tracks.BloodPlain);
						}
					await ToSignal(GetTree().CreateTimer(2.5), SceneTreeTimer.SignalName.Timeout);
				}
				if (Array.IndexOf(args, "--look") >= 0) { _game.Player.Yaw = Arg("--look", 0, 0) * MathF.PI / 180; _game.Player.Pitch = Arg("--look", 1, 0) * MathF.PI / 180; }
				if (Array.IndexOf(args, "--fp") >= 0) _game.Player.FirstPerson = true;
				if (Array.IndexOf(args, "--equip") >= 0 && n == 0) _game.Player.SelectSlot("primary");
				if (Array.IndexOf(args, "--aim") >= 0 && n == 0) Input.ActionPress("aim");
				if (Array.IndexOf(args, "--walk") >= 0 && n == 0) { Input.ActionPress("move_forward"); Input.ActionPress("run"); }
				if (Array.IndexOf(args, "--walk") >= 0 && n == 1) { Input.ActionRelease("move_forward"); Input.ActionRelease("run"); }
				if (Array.IndexOf(args, "--openmap") >= 0 && n == 1) { Ui.OpenMap(); await ToSignal(GetTree().CreateTimer(8), SceneTreeTimer.SignalName.Timeout); }
				if (Array.IndexOf(args, "--handmap") >= 0 && n == 0) { _game.HandMap.Toggle(); _game.HandCompass.Toggle(); }
				// --fire: shoot on the later shots and capture 30 ms after the trigger (muzzle flash, kick, impact)
				if (Array.IndexOf(args, "--fire") >= 0 && n > 0)
				{
					var hs = _game.Player.HeldStack; if (hs != null) hs.Ammo = Math.Max(hs.Ammo, 3);
					_game.Player.DevTrigger = true; for (int fr = 0; fr < 3; fr++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
				}
			}
			var img = GetViewport().GetTexture().GetImage();
			string f = $"user://auto_{n++}.png"; img.SavePng(f);
			GD.Print("[auto] saved ", ProjectSettings.GlobalizePath(f), " fps=", Engine.GetFramesPerSecond());
		}
		GetTree().Quit();
	}

	public bool WorldReady => _gen != null && _gen.IsCompleted;
	public WorldMap World => _gen != null && _gen.IsCompletedSuccessfully ? _gen.Result : G.World;

	async Task<bool> EnsureWorld()
	{
		if (G.World != null) return true;
		Ui.Loading(() => "Preparing the territory: " + GenStage);
		while (!_gen.IsCompleted) await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
		if (_gen.IsFaulted) { GD.PushError(_gen.Exception?.ToString()); Ui.ShowDoc("Error", "World generation failed:\n" + _gen.Exception?.InnerException?.Message); return false; }
		G.World = _gen.Result;
		NfBadWorld.Load(G.World);   // Tom's changes from BadWORLD (none: the world as generated)
		return true;
	}

	public async void NewGame(string name, string body, string background, int difficulty)
	{
		if (!await EnsureWorld()) return;
		var st = new GameState { CharName = name, Body = body, Background = background, DiffSurvival = difficulty, DiffHostiles = difficulty, DiffAnimals = difficulty };
		StartingKit.Apply(st, background);
		var w = G.World; var town = w.Settlements[0];
		// spawn on the road at the edge of the village, facing the centre
		var spawn = new Vector3(town.X + 30, 0, town.Z + 30);
		float best = 1e9f;
		foreach (var r in w.Roads) if (r.Kind == RoadKind.Road) foreach (var p in r.Pts)
		{
			float d = new Vector2(p.x - town.X, p.z - town.Z).Length();
			float score = MathF.Abs(d - town.Radius * 0.8f);
			if (score < best) { best = score; spawn = new Vector3(p.x, 0, p.z); }
		}
		spawn.Y = w.GroundHeight(spawn.X, spawn.Z) + 0.3f;
		st.P.X = spawn.X; st.P.Y = spawn.Y; st.P.Z = spawn.Z;
		st.P.Yaw = MathF.Atan2(-(town.X - spawn.X), -(town.Z - spawn.Z));
		st.Weather.Kind = st.Weather.Next = (int)WeatherKind.Clear; st.Weather.Until = st.Minutes + 300;
		Start(st, true);
	}

	public async void LoadGame(string slot)
	{
		Ui.CloseAll();
		var st = SaveSystem.Load(slot);
		if (st == null) { Ui.ShowDoc("Load failed", "That save could not be read."); return; }
		if (!await EnsureWorld()) return;
		Start(st, false);
	}

	void Start(GameState st, bool isNew)
	{
		if (_game != null) { _game.QueueFree(); _game = null; }
		G.State = st;
		Ui.CloseAll();
		Ui.Loading(() => "Entering the territory…");
		_game = new GameWorld { Name = "Game" };
		AddChild(_game);
		_game.Init(isNew);
		if (BadWorld.Godot.BadWorldOverrides.Active) _game.AddChild(new BadWorld.Godot.BadWorldPlaced { Make = NfBadWorld.Make });
		WaitForGround(isNew);
	}

	async void WaitForGround(bool isNew)
	{
		var p = _game.Player;
		p.SetPhysicsProcess(false);
		double t0 = Time.GetTicksMsec();
		while (!_game.Terrain.ReadyAt(p.GlobalPosition) && Time.GetTicksMsec() - t0 < 20000)
			await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
		// make sure we stand on the ground, not inside it
		var gp = p.GlobalPosition; float gh = G.World.GroundHeight(gp.X, gp.Z);
		if (gp.Y < gh + 0.05f) p.GlobalPosition = new Vector3(gp.X, gh + 0.2f, gp.Z);
		p.SetPhysicsProcess(true);
		Ui.CloseLoading();
		Input.MouseMode = Input.MouseModeEnum.Captured;
		if (isNew) { SaveSystem.Save("autosave"); if (Settings.ShowHints && Array.IndexOf(OS.GetCmdlineUserArgs(), "--autoplay") < 0) Ui.OpenHelp(true); }
	}

	public void QuitToMenu()
	{
		Ui.CloseAll();
		_game?.QueueFree(); _game = null; G.State = null;
		Input.MouseMode = Input.MouseModeEnum.Visible;
		Ui.MainMenu();
	}
}

/// <summary>What you arrive with, depending on your past.</summary>
public static class StartingKit
{
	public static readonly (string id, string name, string blurb)[] Backgrounds =
	{
		("hunter", "Hunter", "A seasoned rifleman. Mosin, binoculars, a deer call. Better at hunting and tracking."),
		("trapper", "Trapper & fisher", "Lives off rivers and traplines. Shotgun, fishing rod, snares. Better at fishing and survival."),
		("soldier", "Former soldier", "Came north to forget. SKS carbine and a pistol. Better at shooting."),
		("trader", "Trader", "Came with more money than sense. A small .22, a big wallet. Better at trading."),
	};
	public static void Apply(GameState st, string bg)
	{
		G.State = st;
		var P = st.P;
		void E(string id, string slot, float cond = 0.8f) { var s = new ItemStack(id) { Cond = cond }; var w = Db.Item(id)?.Weapon; if (w != null) { s.Ammo = 0; s.AmmoType = w.Ammo.FirstOrDefault(); } P.Equip[slot] = s; }
		void A(string id, int n = 1, float cond = 1f) => Inv.Add(id, n, cond);
		E("trousers_work", "legs"); E("boots_hiking", "feet", 0.7f); E("knife", "melee", 0.9f);
		A("lighter"); A("matches"); A("compass"); A("map_territory"); A("flashlight"); A("batteries", 2); A("bandage", 3); A("canned_meat", 2); A("crackers", 3); A("water_bottle", 2); A("tea", 3); A("firewood", 2); A("cookpot");
		switch (bg)
		{
			case "trapper":
				E("izh43", "primary"); E("telogreika", "torso"); E("ushanka", "head"); E("rucksack", "back"); E("gloves_work", "hands");
				A("ammo_12_buck", 12); A("ammo_12_bird", 12); A("rod_basic"); A("bait_worms", 15); A("lure_spinner", 2); A("snare", 3); A("hatchet"); A("bedroll");
				P.Skills["fishing"] = 60; P.Skills["survival"] = 60; P.Money = 1600; break;
			case "soldier":
				E("sks", "primary"); E("makarov", "sidearm"); E("jacket_canvas", "torso"); E("helmet_old", "head", 0.6f); E("rucksack", "back"); E("boots_army", "feet");
				A("ammo_762x39", 40); A("ammo_9x18", 24); A("medkit"); A("binoculars", 1, 0.7f);
				P.Skills["shooting"] = 120; P.Skills["survival"] = 30; P.Money = 1400; break;
			case "trader":
				E("toz17", "primary"); E("sweater_wool", "torso"); E("cap_wool", "head"); E("pack_hunting", "back");
				A("ammo_22lr", 80); A("binoculars"); A("rod_basic"); A("bait_worms", 10); A("chocolate", 3);
				P.Skills["trading"] = 120; P.Money = 5200; break;
			default:
				E("mosin", "primary"); E("jacket_canvas", "torso"); E("cap_wool", "head"); E("rucksack", "back"); E("gloves_work", "hands");
				A("ammo_762x54r", 25); A("binoculars"); A("caller_deer"); A("scent_cover");
				P.Skills["hunting"] = 60; P.Skills["tracking"] = 60; P.Money = 1800; break;
		}
		P.ActiveSlot = "";
		st.Rep["hunters"] = bg == "hunter" ? 10 : 0; st.Rep["coop"] = 0; st.Rep["timber"] = 0; st.Rep["traders"] = bg == "trader" ? 10 : 0; st.Rep["militia"] = bg == "soldier" ? 10 : 0; st.Rep["jackals"] = -20; st.Rep["wanderers"] = 5;
	}
}
