using Godot;

// Mostly useless test level now, can be ignored
public partial class TestLevel : Control
{
	[Export] private Label gameMarker;
	[Export] private Button backButton;

	public override void _Ready()
	{
		if (gameMarker == null || backButton == null) {
			GD.PushError("TestLevel: assign GameMarker and BackButton in the Inspector");
			return;
		}

		string game = SceneManager.Instance.SelectedGame;
		if (game != "") {
			gameMarker.Text = game;
		}

		backButton.MouseEntered += OnBackButtonMouseEntered;
		backButton.Pressed += GoBack;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("ui_cancel")) {
			GetViewport().SetInputAsHandled();
			GoBack();
		}
	}

	private static void OnBackButtonMouseEntered()
	{
		AudioManager.Instance?.PlaySFX(AudioManager.MenuHover);
	}

	private void GoBack()
	{
		AudioManager.Instance?.PlaySFX(AudioManager.MenuClick);
		SceneManager.Instance.ChangeScene(SceneManager.Instance.PreviousScene);
	}
}
