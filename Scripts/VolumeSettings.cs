using Godot;
using System.Collections.Generic;

// The player's volume for each audio bus in default_bus_layout.tres, a percent from 0 to 100 in steps of 10
public static class VolumeSettings
{
	// Bus names the same as in default_bus_layout.tres
	public const string Master = "Master";
	public const string Music = "Music";
	public const string Sfx = "SFX";
	public const string Ambience = "Ambience";
	public static readonly string[] Buses = { Master, Music, Sfx, Ambience };

	// How much one press of - or + changes a volume
	public const int Step = 10;
	public const int MaxPercent = 100;
	public const int MinPercent = 0;
	private const int MissingBus = -1;

	// Each bus's volume from the bus layout 
	private static readonly Dictionary<string, float> layoutVolumeDb = new Dictionary<string, float>();

	public static int GetPercent(string bus)
	{
		return SaveManager.Instance?.GetVolumePercent(bus) ?? MaxPercent;
	}

	public static bool IsMuted(string bus)
	{
		return SaveManager.Instance?.IsBusMuted(bus) ?? false;
	}

	// Saves the new volume and applies it straight away
	public static void SetPercent(string bus, int percent)
	{
		SaveManager.Instance?.SetVolumePercent(bus, Mathf.Clamp(percent, MinPercent, MaxPercent));
		Apply(bus);
	}

	// Saves the mute and applies it straight away. The volume is kept for when it's unmuted.
	public static void SetMuted(string bus, bool muted)
	{
		SaveManager.Instance?.SetBusMuted(bus, muted);
		Apply(bus);
	}

	// Applies every saved volume. Called once when the game starts, before anything changes a bus.
	public static void ApplySaved()
	{
		foreach (string bus in Buses) {
			Apply(bus);
		}
	}

	private static void Apply(string bus)
	{
		int index = AudioServer.GetBusIndex(bus);
		if (index == MissingBus) {
			GD.PushWarning($"VolumeSettings: there's no '{bus}' bus in default_bus_layout.tres");
			return;
		}
		if (!layoutVolumeDb.ContainsKey(bus)) {
			layoutVolumeDb[bus] = AudioServer.GetBusVolumeDb(index);
		}

		int percent = GetPercent(bus);
		// 0% is silence, which mutes the bus rather than setting an endlessly low volume
		AudioServer.SetBusMute(index, IsMuted(bus) || percent <= MinPercent);
		if (percent > MinPercent) {
			AudioServer.SetBusVolumeDb(index, layoutVolumeDb[bus] + Mathf.LinearToDb(percent / (float)MaxPercent));
		}
	}
}
