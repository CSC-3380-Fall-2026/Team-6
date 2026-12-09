using Godot;
// Endless mode transitions to a endless run without any levels, using a limited amount of bait that you lose if you lose a fish. 
// When you run out of bait, the game ends.
public partial class EndlessMode : Node
{
	[Export] private FishingLevelManager levelManager;
	[Export] private BiteController biteController;
	[Export] private BaitDisplay baitDisplay;
	[Export] private GameOverScreen gameOverScreen; 

	[Export] private int startingBait = 3;
	[Export] private string outOfBaitTitle = "Out of Bait!";

	private bool listening;

	public bool IsActive { get; private set; }
	public int Bait { get; private set; }

	public override void _Ready()
	{
		if (levelManager == null || biteController == null || baitDisplay == null || gameOverScreen == null) {
			GD.PushError("EndlessMode: assign the level manager, bite controller, bait display and game over screen in the Inspector");
			return;
		}

		levelManager.EndlessStarted += Begin;
		biteController.FishMissed += OnFishMissed;
		listening = true;
	}
	// Should get the node out the scene tree so it doesn't listen to events anymore 
	public override void _ExitTree()
	{
		if (listening) {
			levelManager.EndlessStarted -= Begin;
			biteController.FishMissed -= OnFishMissed;
			listening = false;
		}
	}

	private void Begin()
	{
		IsActive = true;
		Bait = startingBait; 
		baitDisplay.ShowBait(Bait);
	}

	private void OnFishMissed()
	{
		if (!IsActive || Bait <= 0) {
			return;
		}

		Bait--;
		baitDisplay.LoseBait(Bait);
		AudioManager.Instance?.PlaySFX(AudioManager.LifeLost);

		if (Bait == 0) {
			IsActive = false;
			gameOverScreen.Open(outOfBaitTitle);
		}
	}
}
