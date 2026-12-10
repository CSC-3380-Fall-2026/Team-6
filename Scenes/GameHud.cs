
using Godot;
using System.Collections.Generic;

public partial class GameHud : Control
{
	// Fired whenever the score changes, so things like the Flying Fish difficulty ramp don't have to check every frame
	[Signal]
	public delegate void ScoreChangedEventHandler(int score);

	[Export]
	public string GameId { get; set; } = "";

	[Export]
	public Label TimeValue { get; set; } = null!;

	[Export]
	public Label ScoreValue { get; set; } = null!;

	[Export]
	public Label HighScoreValue { get; set; } = null!;

	[Export]
	public Label LivesValue { get; set; } = null!;

	private const int MinScore = 0;
	private const int SecondsPerMinute = 60;
	private const int InitialDisplayedSecond = -1;
	private const ulong MinPointsTickIntervalMs = 50;

	private double _elapsedTime = 0.0;
	private int _currentScore = MinScore;
	private int _lives = 3;

	private int _lastDisplayedSecond = InitialDisplayedSecond;
	private bool _hasPlayedPointsTick;
	private ulong _lastPointsTickMs;

	public override void _Ready()
	{
		// The HUD pauses along with the game.
		ProcessMode = ProcessModeEnum.Pausable;

		UpdateTimerDisplay();
		UpdateScoreDisplay();

		HighScoreValue.Text = BestScore().ToString();
	}

	public override void _Process(double delta)
	{
		_elapsedTime += delta;
		UpdateTimerDisplay();
	}

	public void SetScore(int score, bool playPointsSound = true)
	{
		int nextScore = Mathf.Max(MinScore, score);
		bool scoreIncreased = nextScore > _currentScore;
		_currentScore = nextScore;
		UpdateScoreDisplay();

		if (scoreIncreased && playPointsSound)
		{
			TryPlayPointsTick();
		}
		EmitSignal(SignalName.ScoreChanged, _currentScore);
	}

	public void AddScore(int points, bool playPointsSound = true)
	{
		SetScore(_currentScore + points, playPointsSound);
	}

	public int GetScore()
	{
		return _currentScore;
	}

	public double GetElapsedTime()
	{
		return _elapsedTime;
	}
	public void SetLives(int lives)
	{
		_lives = Mathf.Max(0, lives);
		LivesValue.Text = _lives.ToString();
	}

	public int GetLives()
	{
		return _lives;
	}

	private void UpdateTimerDisplay()
	{
	int totalSeconds = (int)_elapsedTime;

	if (totalSeconds == _lastDisplayedSecond)
	{
		return;
	}

	_lastDisplayedSecond = totalSeconds;

	int minutes = totalSeconds / SecondsPerMinute;
	int seconds = totalSeconds % SecondsPerMinute;

	TimeValue.Text = $"{minutes:00}:{seconds:00}";
}

	private void UpdateScoreDisplay()
	{
		ScoreValue.Text = _currentScore.ToString();
	}

	// Top score on this game's high score list, or 0 if it hasn't been played yet.
	// Uses GameId if it's set in the Inspector, otherwise the game picked on the main menu.
	private int BestScore()
	{
		string game = string.IsNullOrEmpty(GameId) ? SceneManager.Instance?.SelectedGame : GameId;
		if (string.IsNullOrEmpty(game) || SaveManager.Instance == null)
		{
			return 0;
		}

		List<HighScoreEntry> scores = SaveManager.Instance.GetHighScores(game);
		return scores.Count > 0 ? scores[0].Score : 0;
	}

	private void TryPlayPointsTick()
	{
		ulong nowMs = Time.GetTicksMsec();
		if (_hasPlayedPointsTick && nowMs - _lastPointsTickMs < MinPointsTickIntervalMs)
		{
			return;
		}
		_hasPlayedPointsTick = true;
		_lastPointsTickMs = nowMs;
		AudioManager.Instance?.PlaySFX(AudioManager.PointsTick);
	}

	public void ResetHud()
	{
		_elapsedTime = 0.0;
		_currentScore = MinScore;
		_lastDisplayedSecond = InitialDisplayedSecond;

		UpdateTimerDisplay();
		UpdateScoreDisplay();
	}
}
