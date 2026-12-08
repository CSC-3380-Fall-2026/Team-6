using Godot;

// The Fish Ninja minigame: the background, the FishLauncher throwing waves of fish,
// and NinjaDifficulty ramping them up as the HUD score climbs. Cutting and lives come in later tasks.
// Esc goes back to the title screen until the pause menu's Back to Home button is hooked up.
public partial class FishNinja : Control
{
	private const int StartingLives = 3;
	private int lives = StartingLives;
	private bool gameOver = false;
	private const float GameOverDelay = 2.0f;
	private Label gameOverLabel;
	private Label incorrectSliceLabel;
	private Tween incorrectSliceTween;
	private const float IncorrectSliceFeedbackTime = 0.6f;

	private FishLauncher fishLauncher;
	private SliceDetector sliceDetector;
	private GameHud gameHud;
	public override void _Ready()
	{
		AudioManager.Instance?.StartFishNinjaAudio();
		fishLauncher = GetNode<FishLauncher>("FishLauncher");
		sliceDetector = GetNode<SliceDetector>("SliceDetector");
		gameHud = GetNode<GameHud>("GameHud");
		gameOverLabel = GetNode<Label>("GameOverLabel");
		incorrectSliceLabel = GetNode<Label>("IncorrectSliceLabel");
		gameHud.SetLives(lives);

		sliceDetector.IncorrectFishSliced += OnLifeLost;
		fishLauncher.FishMissed += OnFishMissed;
	}

	public override void _ExitTree()
	{
		AudioManager.Instance?.StopFishNinjaAudio();
	}

	private void OnFishMissed(FishData fish)
    {
		if (gameOver)
		{
			return;
		}
		AudioManager.Instance?.PlayMissedFishSplash();
        LoseLife();
    }

	private void OnLifeLost()
    {
		if (gameOver)
		{
			return;
		}
        ShowIncorrectSliceFeedback();
		LoseLife();
    }

	private void ShowIncorrectSliceFeedback()
    {
        incorrectSliceTween?.Kill();

		incorrectSliceLabel.Visible = true;
		incorrectSliceLabel.Modulate = Colors.White;

		incorrectSliceTween = CreateTween();
		incorrectSliceTween.TweenProperty(incorrectSliceLabel, "modulate:a", 0f, IncorrectSliceFeedbackTime);

		incorrectSliceTween.TweenCallback(Callable.From(() => incorrectSliceLabel.Visible = false));
    }

	private void LoseLife()
    {
        if (gameOver)
        {
            return;
        }
		lives = Mathf.Max(0, lives - 1);
		gameHud.SetLives(lives);

		GD.Print($"Lives remaining: {lives}");
		AudioManager.Instance?.PlaySFX(AudioManager.LifeLost);

		if (lives == 0)
        {
			EndGame();
        }
    }

	private async void EndGame()
    {
        gameOver = true;
		AudioManager.Instance?.PlaySFX(AudioManager.GameOver);
		gameOverLabel.Visible = true;
		incorrectSliceTween?.Kill();
		incorrectSliceLabel.Visible = false;

		fishLauncher.StopGame();
		sliceDetector.StopSlicing();
		gameHud.SetProcess(false);

		GD.Print("Game Over");

		SaveManager.Instance?.SubmitScore(SceneManager.FishNinjaId, gameHud.GetScore(), (float)gameHud.GetElapsedTime());

		await ToSignal(GetTree().CreateTimer(GameOverDelay), SceneTreeTimer.SignalName.Timeout);

		if (IsInsideTree())
        {
            SceneManager.Instance.ChangeScene(SceneManager.HighScoresScreen);
        }
    }

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("back")) {
			GetViewport().SetInputAsHandled();
			SceneManager.Instance.ChangeScene(SceneManager.MainMenu);
		}
	}
}
