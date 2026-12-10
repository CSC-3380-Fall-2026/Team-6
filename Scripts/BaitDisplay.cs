using Godot;
using System.Collections.Generic;

public partial class BaitDisplay : HBoxContainer
{
	[Export] private Texture2D baitTexture;
	[Export] private Texture2D lostTexture;
	[Export] private Vector2 baitSize = new Vector2(40f, 56f);
	[Export] private float popScale = 1.3f;
	[Export] private float popTime = 0.12f;
	[Export] private float wiggleAngle = 0.35f;
	[Export] private float wiggleTime = 0.08f;
	[Export] private int wiggles = 3;

	private const float CenterDivisor = 2f;

	private readonly List<TextureRect> baits = new List<TextureRect>();

	public override void _Ready()
	{
		Visible = false;
		if (baitTexture == null || lostTexture == null) {
			GD.PushWarning("BaitDisplay: assign the Bait Texture and Lost Texture in the Inspector");
		}
	}

	public void ShowBait(int count)
	{
		foreach (TextureRect old in baits) {
			old.QueueFree();
		}
		baits.Clear();

		for (int i = 0; i < count; i++) {
			TextureRect bait = new TextureRect {
				Texture = baitTexture,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = baitSize,
				TextureFilter = TextureFilterEnum.Nearest,
			};
			AddChild(bait);
			baits.Add(bait);
		}
		Visible = true;
	}

	public void LoseBait(int baitLeft)
	{
		if (baitLeft < 0 || baitLeft >= baits.Count) {
			return;
		}

		TextureRect bait = baits[baitLeft];
		bait.PivotOffset = bait.Size / CenterDivisor;

		Tween tween = CreateTween();
		tween.SetPauseMode(Tween.TweenPauseMode.Process);
		tween.TweenProperty(bait, "scale", Vector2.One * popScale, popTime);
		for (int i = 0; i < wiggles; i++) {
			tween.TweenProperty(bait, "rotation", wiggleAngle, wiggleTime);
			tween.TweenProperty(bait, "rotation", -wiggleAngle, wiggleTime);
		}
		tween.TweenProperty(bait, "rotation", 0f, wiggleTime);
		tween.Parallel().TweenProperty(bait, "scale", Vector2.One, wiggleTime);
		tween.TweenCallback(Callable.From(() => bait.Texture = lostTexture));
	}
}
