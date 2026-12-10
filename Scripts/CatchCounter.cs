using Godot;

// Gone Fishing HUD: how many fish the player has caught this run, like "Fish caught: 3".
// Goes up on the rod's FishCaught signal, when a caught fish's points are added. Every run starts back at 0.
public partial class CatchCounter : Label
{
	// Assigned in the Inspector
	[Export] private FishingRod fishingRod;
	[Export] private string message = "Fish caught: {0}"; // {0} is replaced by the count
	[Export] private float popScale = 1.15f; // how big the counter grows for a moment when it goes up
	[Export] private float popTime = 0.12f; // seconds to grow, and again to shrink back

	private const float CenterDivisor = 2f;

	private Tween popTween;

	public int Count { get; private set; }

	public override void _Ready()
	{
		ShowCount();

		if (fishingRod == null) {
			GD.PushWarning("CatchCounter: assign the Fishing Rod in the Inspector, or the counter will stay at 0");
			return;
		}
		fishingRod.FishCaught += OnFishCaught;
	}

	public override void _ExitTree()
	{
		if (fishingRod != null) {
			fishingRod.FishCaught -= OnFishCaught;
		}
	}

	private void OnFishCaught(FishData fish, int points, Vector2 dropPosition)
	{
		Count++;
		ShowCount();
		Pop();
	}

	private void ShowCount()
	{
		Text = string.Format(message, Count);
	}

	private void Pop()
	{
		PivotOffset = Size / CenterDivisor; // grow from the middle
		popTween?.Kill();
		popTween = CreateTween();
		popTween.TweenProperty(this, "scale", Vector2.One * popScale, popTime);
		popTween.TweenProperty(this, "scale", Vector2.One, popTime);
	}
}
