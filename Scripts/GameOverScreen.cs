using Godot;
// Game over screen that sends you to the high score screen
public partial class GameOverScreen : CanvasLayer
{
	[Export] private FishingLevelManager levelManager;
	[Export] private GameHud hud;
	[Export] private Control panel;
	[Export] private Label titleLabel;
	[Export] private Label statsLabel;
	[Export] private Button highScoresButton;

	[Export] private string statsMessage = "Score: {0}\nTime: {1}";
	[Export] private float popScale = 1.1f;
	[Export] private float popTime = 0.25f;

	private const int SecondsPerMinute = 60;
	private const float CenterDivisor = 2f;
	private const float StartScale = 0.1f;

	private bool ready;

	public bool IsOpen => Visible;

	public override void _Ready()
	{
		Visible = false;
		if (levelManager == null || hud == null || panel == null || titleLabel == null || statsLabel == null || highScoresButton == null) {
			GD.PushError("GameOverScreen: assign the level manager, HUD, panel, labels and High Scores button in the Inspector");
			return;
		}

		highScoresButton.Pressed += OnHighScoresPressed;
		ready = true;
	}

	public void Open(string title)
	{
		if (!ready || Visible) {
			return;
		}

		GetTree().Paused = true;
		levelManager.SaveScore();
		titleLabel.Text = title;
		statsLabel.Text = string.Format(statsMessage, hud.GetScore(), FormatTime(hud.GetElapsedTime()));
		Visible = true;
		AudioManager.Instance?.PlaySFX(AudioManager.GameOver);
		Pop();
	}

	private void Pop()
	{
		panel.PivotOffset = panel.Size / CenterDivisor;
		panel.Scale = Vector2.One * StartScale;
		Tween tween = CreateTween();
		tween.TweenProperty(panel, "scale", Vector2.One * popScale, popTime).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tween.TweenProperty(panel, "scale", Vector2.One, popTime);
	}

	private void OnHighScoresPressed()
	{
		highScoresButton.Disabled = true;
		GetTree().Paused = false;
		SceneManager.Instance.ChangeScene(SceneManager.HighScoresScreen);
	}

	private static string FormatTime(double seconds)
	{
		int wholeSeconds = (int)seconds;
		return $"{wholeSeconds / SecondsPerMinute}:{wholeSeconds % SecondsPerMinute:00}";
	}
}
