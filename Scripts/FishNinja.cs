using Godot;

// The Fish Ninja minigame: the background, the FishLauncher throwing waves of fish,
// and NinjaDifficulty ramping them up as the HUD score climbs. Cutting and lives come in later tasks.
// Esc and the pause menu's Quit Minigame ask before leaving (see PauseMenu), and leaving saves the score.
public partial class FishNinja : Control
{
	private const int StartingLives = 3;
	private int lives = StartingLives;
	private bool gameOver = false;
	private bool scoreSaved = false;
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

		SaveScore();

		// The delay waits while the game is paused, so the scene can't change under the pause menu or leave box
		await ToSignal(GetTree().CreateTimer(GameOverDelay, false), SceneTreeTimer.SignalName.Timeout);

		if (IsInsideTree())
        {
            SceneManager.Instance.ChangeScene(SceneManager.HighScoresScreen);
        }
    }

	// Saves the run's score and time to the Fish Ninja high score list, once per run.
	// Called on game over, and by the pause menu when the player leaves early.
	public void SaveScore()
	{
		if (scoreSaved || gameHud == null) {
			return;
		}
		scoreSaved = true;
		SaveManager.Instance?.SubmitScore(SceneManager.FishNinjaId, gameHud.GetScore(), (float)gameHud.GetElapsedTime());
	}
}
