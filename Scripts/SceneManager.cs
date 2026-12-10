using Godot;

public partial class SceneManager : Node
{
	[Signal] public delegate void DebugModeChangedEventHandler(bool enabled);

	// Lets any script call SceneManager.Instance.ChangeScene(...)
	public static SceneManager Instance { get; private set; }

	// Global debug toggle (F3); persists across scene transitions and works in both editor and release builds
	public bool IsDebugMode { get; private set; }

	// Keep all scene paths in one place
	public const string MainMenu = "res://Scenes/MainMenu.tscn";
	public const string FishingLevel = "res://Scenes/GoneFishing.tscn";
	public const string HighScoresScreen = "res://Scenes/HighScoresScreen.tscn";
	public const string FlyingFish = "res://Scenes/FlyingFish.tscn";
	public const string FishCollectionScreen = "res://Scenes/FishCollectionScreen.tscn";

	// Names of the two minigames. StartGame stores one in SelectedGame, and SaveManager keeps a high score list for each
	public const string GoneFishingId = "Gone Fishing";
	public const string FlyingFishId = "Flying Fish";

	// Name of the last minigame picked, so the next scene knows which game to run
	public string SelectedGame { get; private set; } = "";

	// Scene that was open before the current one, so Back buttons know where to go
	public string PreviousScene { get; private set; } = MainMenu;

	public override void _Ready()
	{
		if (Instance != null) {
			QueueFree();
			return;
		}
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.F3) {
			GetViewport().SetInputAsHandled();
			ToggleDebugMode();
		}
	}

	public void ToggleDebugMode()
	{
		SetDebugMode(!IsDebugMode);
	}

	public void SetDebugMode(bool enabled)
	{
		if (IsDebugMode == enabled) {
			return;
		}
		IsDebugMode = enabled;
		GD.Print($"Debug Mode: {(IsDebugMode ? "ON" : "OFF")}");
		EmitSignal(SignalName.DebugModeChanged, IsDebugMode);
	}

	public void StartGame(string gameName, string path)
	{
		SelectedGame = gameName;
		ChangeScene(path);
	}

	public void ChangeScene(string path)
	{
		string current = GetTree().CurrentScene?.SceneFilePath;
		Error err = GetTree().ChangeSceneToFile(path);
		if (err != Error.Ok) {
			GD.PushError($"SceneManager: couldn't load '{path}' ({err})");
		} else if (!string.IsNullOrEmpty(current)) {
			PreviousScene = current;
		}
	}
}
