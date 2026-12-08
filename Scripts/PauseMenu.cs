using Godot;

// Runs the pause menu (MenuOverlay): the pause key (P) opens and closes it, X and Esc close it,
// so one copy covers both minigames, but P only opens it while one of them is the current scene.
// It also runs the leave box that asks before leaving a minigame, opened by Esc during play or the Quit Minigame button.
public partial class PauseMenu : Node
{
	// The scenes P opens the menu in. Menus like the title and high score screens have nothing to pause.
	private static readonly string[] GameScenes = { SceneManager.FishingLevel, SceneManager.FishNinja };

	// Assigned in the Inspector
	[Export] private CanvasLayer menuLayer;
	[Export] private Button recalibrateButton;
	[Export] private Button closeButton;
	[Export] private Button homeButton;
	[Export] private Button restartButton;
	[Export] private PackedScene calibrationScene;
	[Export] private Button settingsButton;
	[Export] private PackedScene settingsScene;
	[Export] private CanvasLayer leaveLayer;
	[Export] private Button leaveYesButton;
	[Export] private Button leaveNoButton;

	private CalibrationScreen calibration;
	private SettingsScreen settings;
	// True when Quit Minigame opened the leave box, so No goes back to the pause menu instead of the game
	private bool leaveFromPauseMenu;

	public bool IsOpen => menuLayer != null && menuLayer.Visible;
	public bool IsLeaveBoxOpen => leaveLayer != null && leaveLayer.Visible;

	// The calibration or settings screen handles its own input while it's open
	private bool ScreenOnTop => calibration != null || settings != null;

	public override void _Ready()
	{
		// Keep the remote driving the pointer while the game is paused, and load the player's saved calibration
		WiimoteManager wiimote = GetTree().Root.GetNodeOrNull<WiimoteManager>("WiimoteManager");
		if (wiimote != null) {
			wiimote.ProcessMode = ProcessModeEnum.Always;
			CalibrationScreen.ApplySavedCalibration(wiimote);
			wiimote.OnWiimotePlusClicked += OnWiimotePlusPressed;
			wiimote.OnWiimoteBClicked += OnWiimoteBPressed;
		}

		if (menuLayer == null || recalibrateButton == null || closeButton == null || calibrationScene == null) {
			GD.PushError("PauseMenu: assign the menu layer, buttons and calibration scene in the Inspector");
			return;
		}

		menuLayer.Visible = false;
		recalibrateButton.Pressed += OpenCalibration;
		closeButton.Pressed += Close;
		if (homeButton != null)
		{
			homeButton.Pressed += OnHomePressed;
		}
		if (restartButton != null)
		{
			restartButton.Pressed += Restart;
		}
		if (settingsButton != null && settingsScene != null) {
			settingsButton.Pressed += OpenSettings;
		}

		if (leaveLayer == null || leaveYesButton == null || leaveNoButton == null) {
			GD.PushError("PauseMenu: assign the leave box layer and its Yes and No buttons in the Inspector");
		} else {
			leaveLayer.Visible = false;
			leaveYesButton.Pressed += LeaveGame;
			leaveNoButton.Pressed += StayInGame;
		}
	}

	private void OnWiimotePlusPressed()
	{
		if (menuLayer == null || ScreenOnTop || IsLeaveBoxOpen)
		{
			return;
		}
		if (IsOpen)
		{
			Close();
		}
		else if (InGameScene() && !GetTree().Paused)
		{
			Open();
		}
	}
	//Redundant option to give the option for users to use 'B' to close the pause menu.
	// B also answers No in the leave box.
	private void OnWiimoteBPressed()
	{
		if (menuLayer == null || ScreenOnTop)
		{
			return;
		}

		if (IsLeaveBoxOpen)
		{
			StayInGame();
		}
		else if (IsOpen)
		{
			Close();
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (menuLayer == null || ScreenOnTop) {
			return;
		}

		// While the leave box is up, Esc answers No and P does nothing
		if (IsLeaveBoxOpen) {
			if (@event.IsActionPressed("back")) {
				GetViewport().SetInputAsHandled();
				StayInGame();
			}
			return;
		}

		if (@event.IsActionPressed("pause")) {
			if (IsOpen) {
				GetViewport().SetInputAsHandled();
				Close();
			} else if (InGameScene() && !GetTree().Paused) {
				GetViewport().SetInputAsHandled();
				Open();
			}
		} else if (@event.IsActionPressed("back")) {
			// Esc closes the pause menu, or during play asks before leaving the minigame
			if (IsOpen) {
				GetViewport().SetInputAsHandled();
				Close();
			} else if (InGameScene() && !GetTree().Paused) {
				GetViewport().SetInputAsHandled();
				AskToLeave(false);
			}
		}
	}

	// True while one of the minigames is the current scene
	private bool InGameScene()
	{
		Node scene = GetTree().CurrentScene;
		return scene != null && System.Array.IndexOf(GameScenes, scene.SceneFilePath) >= 0;
	}

	public void Open()
	{
		if (IsOpen) {
			return;
		}
		menuLayer.Visible = true;
		GetTree().Paused = true;
		AudioManager.Instance?.PlaySFX(AudioManager.PauseOpen);
	}

	public void Close()
	{
		if (!IsOpen) {
			return;
		}
		menuLayer.Visible = false;
		GetTree().Paused = false;
		AudioManager.Instance?.PlaySFX(AudioManager.PauseClose);
	}

	// Quit Minigame asks first too
	private void OnHomePressed()
	{
		AskToLeave(true);
	}

	// Shows the leave box with the game paused. From the pause menu, the pause menu hides until the player answers.
	private void AskToLeave(bool fromPauseMenu)
	{
		if (leaveLayer == null) {
			return;
		}
		leaveFromPauseMenu = fromPauseMenu;
		if (fromPauseMenu) {
			menuLayer.Visible = false;
		} else {
			GetTree().Paused = true;
			AudioManager.Instance?.PlaySFX(AudioManager.PauseOpen);
		}
		leaveLayer.Visible = true;
	}

	// No: back to the pause menu if that's where the player came from, otherwise back to the game
	private void StayInGame()
	{
		leaveLayer.Visible = false;
		if (leaveFromPauseMenu) {
			menuLayer.Visible = true;
		} else {
			GetTree().Paused = false;
			AudioManager.Instance?.PlaySFX(AudioManager.PauseClose);
		}
	}

	// Yes: saves the run's score, so leaving early still counts for the high score list, then goes to the title screen
	private void LeaveGame()
	{
		leaveLayer.Visible = false;
		menuLayer.Visible = false;
		GetTree().Paused = false;
		SaveCurrentRun();
		SceneManager.Instance.ChangeScene(SceneManager.MainMenu);
	}

	private void SaveCurrentRun()
	{
		Node scene = GetTree().CurrentScene;
		if (scene is FishNinja fishNinja)
		{
			fishNinja.SaveScore();
			return;
		}
		FishingLevelManager levels = scene?.GetNodeOrNull<FishingLevelManager>("FishingLevelManager");
		if (levels != null)
		{
			levels.SaveScore();
		}
	}

	private void Restart()
	{
		Close();
		GetTree().ReloadCurrentScene();
	}

	private void OpenCalibration()
	{
		menuLayer.Visible = false;
		calibration = calibrationScene.Instantiate<CalibrationScreen>();
		calibration.Finished += OnCalibrationFinished;
		AddChild(calibration);
	}

	// Back to the pause menu whether the calibration was accepted or cancelled
	private void OnCalibrationFinished(bool accepted)
	{
		calibration.QueueFree();
		calibration = null;
		menuLayer.Visible = true;
	}

	// The game stays paused underneath
	private void OpenSettings()
	{
		menuLayer.Visible = false;
		settings = settingsScene.Instantiate<SettingsScreen>();
		settings.Finished += OnSettingsFinished;
		AddChild(settings);
	}

	private void OnSettingsFinished()
	{
		settings.QueueFree();
		settings = null;
		menuLayer.Visible = true;
	}
}
