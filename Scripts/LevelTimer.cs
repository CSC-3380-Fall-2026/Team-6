using Godot;
// Level timer, will show a game over whenever it runs out
public partial class LevelTimer : Label
{
	// If we decide to do the whole run I can switch the time to that mode
	public enum TimerMode
	{
		PerLevel,
		WholeRun,
	}

	[Export] private FishingLevelManager levelManager;
	[Export] private FishingRod fishingRod;
	[Export] private GameHud hud;
	[Export] private GameOverScreen gameOverScreen;

	[ExportGroup("Time")]
	[Export] private TimerMode mode = TimerMode.PerLevel;

	// The number of seconds for each level 1-4, can be changed if need be
	[Export] private float[] levelSeconds = { 120f, 120f, 150f, 180f };
	[Export] private float runSeconds = 540f;

	[ExportGroup("Look")]
	[Export] private string message = "Time: {0}";
	[Export] private string timeUpTitle = "Time's Up!";
	[Export] private int warningSeconds = 10;
	[Export] private Color warningColor = new Color(1f, 0.35f, 0.35f);
	[Export] private float pulseScale = 1.15f;
	[Export] private float pulseTime = 0.12f;

	private const int SecondsPerMinute = 60;
	private const float CenterDivisor = 2f;
	private const int NotShown = -1;
	private const string FontColorName = "font_color";

	private float timeLeft;
	private bool running;
	private bool listening;
	private int shownSeconds = NotShown;
	private Color normalColor = Colors.White;
	private Tween pulseTween;

	public float TimeLeft => timeLeft;
	public bool IsRunning => running;

	public override void _Ready()
	{
		if (levelManager == null || fishingRod == null || hud == null || gameOverScreen == null) {
			GD.PushError("LevelTimer: assign the level manager, fishing rod, HUD and game over screen in the Inspector");
			Visible = false;
			return;
		}

		if (LabelSettings != null) {
			LabelSettings = (LabelSettings)LabelSettings.Duplicate();
			normalColor = LabelSettings.FontColor;
		}

		levelManager.LevelChanged += OnLevelChanged;
		levelManager.EndlessStarted += OnEndlessStarted;
		listening = true;

		Start(mode == TimerMode.WholeRun ? runSeconds : SecondsForLevel(levelManager.CurrentLevel));
	}

	public override void _ExitTree()
	{
		if (listening) {
			levelManager.LevelChanged -= OnLevelChanged;
			levelManager.EndlessStarted -= OnEndlessStarted;
			listening = false;
		}
	}

	public override void _Process(double delta)
	{
		if (!running) {
			return;
		}

		timeLeft = Mathf.Max(0f, timeLeft - (float)delta);
		ShowTime();
		// If the timer runs out, and the player hasn't met the target score, show the game over screen
		if (timeLeft > 0f || fishingRod.State == FishingRod.RodState.Bite || fishingRod.State == FishingRod.RodState.Reeling || hud.GetScore() >= levelManager.CurrentTarget) {
			return;
		}

		running = false;
		pulseTween?.Kill();
		Scale = Vector2.One;
		gameOverScreen.Open(timeUpTitle);
	}

	public void Start(float seconds)
	{
		timeLeft = Mathf.Max(0f, seconds);
		running = true;
		Visible = true;
		shownSeconds = NotShown;
		ShowTime();
	}

	public void Stop()
	{
		running = false;
		Visible = false;
		pulseTween?.Kill();
		Scale = Vector2.One;
	}

	private void OnLevelChanged(int level)
	{
		if (mode == TimerMode.PerLevel) {
			Start(SecondsForLevel(level));
		}
	}

	private void OnEndlessStarted()
	{
		Stop();
	}

	private float SecondsForLevel(int level)
	{
		if (levelSeconds == null || levelSeconds.Length == 0) {
			return runSeconds;
		}
		return levelSeconds[Mathf.Clamp(level, 1, levelSeconds.Length) - 1];
	}

	private void ShowTime()
	{
		int seconds = Mathf.CeilToInt(timeLeft);
		if (seconds == shownSeconds) {
			return;
		}
		shownSeconds = seconds;
		Text = string.Format(message, $"{seconds / SecondsPerMinute}:{seconds % SecondsPerMinute:00}");

		bool warning = seconds <= warningSeconds;
		SetTextColor(warning ? warningColor : normalColor);
		if (warning && seconds > 0) {
			Pulse();
		}
	}

	private void SetTextColor(Color color)
	{
		if (LabelSettings != null) {
			LabelSettings.FontColor = color;
		} else {
			AddThemeColorOverride(FontColorName, color);
		}
	}

	
	private void Pulse()
	{
		PivotOffset = Size / CenterDivisor;
		pulseTween?.Kill();
		pulseTween = CreateTween();
		pulseTween.TweenProperty(this, "scale", Vector2.One * pulseScale, pulseTime);
		pulseTween.TweenProperty(this, "scale", Vector2.One, pulseTime);
	}
}
