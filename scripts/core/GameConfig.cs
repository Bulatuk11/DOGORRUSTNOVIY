using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace IronfallGodot.Core;

public class UserSettingsData
{
	public string PlayerName { get; set; } = "Выживший";
	public string CharacterId { get; set; } = "survivor";
	public string HairStyle { get; set; } = "default";
	public string SelectedServerId { get; set; } = "official-eu-2x";
	public float MasterVolume { get; set; } = 0.85f;
	public float MusicVolume { get; set; } = 0.45f;
	public float SfxVolume { get; set; } = 0.90f;
	public float AmbientVolume { get; set; } = 0.70f;
	public float MouseSensitivity { get; set; } = 0.0022f;
	public float AdsSensitivityMult { get; set; } = 0.55f;
	public bool InvertY { get; set; }
	public float Fov { get; set; } = 75f;
	public int DrawDistance { get; set; } = 520;
	public string GraphicsPreset { get; set; } = "high";
	public int ShadowQuality { get; set; } = 2; // 0=off,1=low,2=med,3=high
	public int GrassDensity { get; set; } = 2;  // 0=off,1=low,2=high
	public int Msaa { get; set; } = 1;          // 0=off,1=2x,2=4x
	public bool VSync { get; set; } = true;
	public string DisplayMode { get; set; } = "windowed"; // windowed, borderless, fullscreen
	public int Width { get; set; } = 1600;
	public int Height { get; set; } = 900;
	public bool ShowFps { get; set; } = true;
	public string CrosshairShape { get; set; } = "cross_dot";
	public string CrosshairColor { get; set; } = "#22d3ee";
	public int CrosshairSize { get; set; } = 8;
	public Dictionary<string, string> KeyBindings { get; set; } = new();
}

public partial class GameConfig : Node
{
	public static GameConfig Instance { get; private set; } = null!;
	public UserSettingsData Current { get; private set; } = new();

	private const string ConfigPath = "user://settings.json";
	private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

	public override void _EnterTree()
	{
		Instance = this;
		Load();
		EnsureInputMap();
	}

	public override void _Ready()
	{
		Apply();
	}

	public void Load()
	{
		try
		{
			if (Godot.FileAccess.FileExists(ConfigPath))
			{
				using var f = Godot.FileAccess.Open(ConfigPath, Godot.FileAccess.ModeFlags.Write);
				if (f != null)
				{
					var loaded = JsonSerializer.Deserialize<UserSettingsData>(f.GetAsText(), JsonOpts);
					if (loaded != null) Current = loaded;
				}
			}
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[GameConfig] Failed to parse settings, using defaults: {ex.Message}");
			Current = new UserSettingsData();
		}
		if (string.IsNullOrWhiteSpace(Current.PlayerName)) Current.PlayerName = "Выживший";
		if (string.IsNullOrWhiteSpace(Current.SelectedServerId)) Current.SelectedServerId = "official-eu-2x";
		Current.KeyBindings ??= new Dictionary<string, string>();
		SeedDefaultKeyBindings();
	}

	public void Save()
	{
		try
		{
			using var f = Godot.FileAccess.Open(ConfigPath, Godot.FileAccess.ModeFlags.Write);
			if (f != null) f.StoreString(JsonSerializer.Serialize(Current, JsonOpts));
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[GameConfig] Failed to save settings: {ex.Message}");
		}
	}

	private void SeedDefaultKeyBindings()
	{
		if (Current.KeyBindings.Count > 0) return;
		Current.KeyBindings = new Dictionary<string, string>
		{
			["move_forward"] = "W",
			["move_backward"] = "S",
			["move_left"] = "A",
			["move_right"] = "D",
			["jump"] = "Space",
			["sprint"] = "Shift",
			["crouch"] = "Ctrl",
			["reload"] = "R",
			["interact"] = "E",
			["inventory"] = "Tab",
			["crafting"] = "Q",
			["map"] = "G",
			["freelook"] = "Alt",
			["third_person"] = "V",
			["flashlight"] = "F",
			["chat"] = "Enter",
			["console"] = "F1",
			["tech_tree"] = "T",
			["social"] = "U",
			["rotate_piece"] = "R",
		};
	}

	public void EnsureInputMap()
	{
		var defaults = new Dictionary<string, Key>
		{
			["move_forward"] = Key.W,
			["move_backward"] = Key.S,
			["move_left"] = Key.A,
			["move_right"] = Key.D,
			["jump"] = Key.Space,
			["sprint"] = Key.Shift,
			["crouch"] = Key.Ctrl,
			["reload"] = Key.R,
			["interact"] = Key.E,
			["inventory"] = Key.Tab,
			["crafting"] = Key.Q,
			["map"] = Key.G,
			["freelook"] = Key.Alt,
			["third_person"] = Key.V,
			["flashlight"] = Key.F,
			["chat"] = Key.Enter,
			["console"] = Key.F1,
			["tech_tree"] = Key.T,
			["social"] = Key.U,
			["rotate_piece"] = Key.R,
			["hotbar_1"] = Key.Key1,
			["hotbar_2"] = Key.Key2,
			["hotbar_3"] = Key.Key3,
			["hotbar_4"] = Key.Key4,
			["hotbar_5"] = Key.Key5,
			["hotbar_6"] = Key.Key6,
		};
		foreach (var kv in defaults)
		{
			if (!InputMap.HasAction(kv.Key)) InputMap.AddAction(kv.Key);
			if (InputMap.ActionGetEvents(kv.Key).Count == 0)
			{
				Key code = kv.Value;
				if (Current.KeyBindings.TryGetValue(kv.Key, out var boundStr))
				{
					var parsed = OS.FindKeycodeFromString(boundStr);
					if (parsed != Key.None) code = parsed;
				}
				InputMap.ActionAddEvent(kv.Key, new InputEventKey { PhysicalKeycode = code });
			}
		}
		EnsureMouseAction("fire", MouseButton.Left);
		EnsureMouseAction("aim", MouseButton.Right);
	}

	private static void EnsureMouseAction(string action, MouseButton btn)
	{
		if (!InputMap.HasAction(action)) InputMap.AddAction(action);
		if (InputMap.ActionGetEvents(action).Count == 0)
			InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = btn });
	}

	public void RebindKey(string action, Key newKey)
	{
		if (!InputMap.HasAction(action)) InputMap.AddAction(action);
		InputMap.ActionEraseEvents(action);
		InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = newKey });
		Current.KeyBindings[action] = OS.GetKeycodeString(newKey);
		Save();
	}

	public void Apply()
	{
		SetBusLinear("Master", Current.MasterVolume);
		SetBusLinear("Music", Current.MusicVolume);
		SetBusLinear("SFX", Current.SfxVolume);
		SetBusLinear("Ambient", Current.AmbientVolume);
		DisplayServer.WindowSetVsyncMode(Current.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
		var mode = Current.DisplayMode switch
		{
			"fullscreen" => DisplayServer.WindowMode.Fullscreen,
			"borderless" => DisplayServer.WindowMode.ExclusiveFullscreen,
			_ => DisplayServer.WindowMode.Windowed,
		};
		if (DisplayServer.WindowGetMode() != mode)
			DisplayServer.WindowSetMode(mode);
		if (mode == DisplayServer.WindowMode.Windowed)
			DisplayServer.WindowSetSize(new Vector2I(Current.Width, Current.Height));
		var vp = GetViewport();
		if (vp != null)
		{
			vp.Msaa3D = Current.Msaa switch
			{
				2 => (Viewport.Msaa)2,
				1 => (Viewport.Msaa)1,
				_ => Viewport.Msaa.Disabled,
			};
		}
	}

	private static void SetBusLinear(string busName, float linear)
	{
		int idx = AudioServer.GetBusIndex(busName);
		if (idx < 0) return;
		float clamped = Math.Clamp(linear, 0.0001f, 1.5f);
		AudioServer.SetBusVolumeDb(idx, Mathf.LinearToDb(clamped));
	}
}
