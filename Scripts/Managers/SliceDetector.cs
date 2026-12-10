using Godot;
using System.Collections.Generic;

public partial class SliceDetector : Node2D
{
	[Signal]
	public delegate void IncorrectFishSlicedEventHandler();
	// References to the cursor, fish launcher, and HUD assigned in the Inspector.
	private CursorNode cursor;
	[Export] private FishLauncher fishLauncher;
	[Export] private GameHud gameHud;
	[Export] private ComboManager comboManager;
	// Minimum swipe speed required to slice fish, measured in pixels per second.
	[Export] private float minimumSwipeSpeed = 500f;

	// How many seconds of cursor movement are used to calculate swipe speed.
	[Export] private float historyDuration = 0.15f;

	// Controls the thickness of the blade trail.
	[Export] private float trailWidth = 12f;

	// Controls how long each trail point remains visible.
	[Export] private float trailDuration = 0.2f;

	[ExportGroup("Audio")]
	[Export] private float SliceSfxMinSpeed = 1400f;
	[Export] private float SliceSfxMinDistance = 60f;
	[Export] private float SliceSfxCooldown = 0.22f;

	// Controls the shape of the blade trail.
	private const float TrailEdgePosition = 0.15f;
	private const float TrailTaperWidth = 0.7f;
	private const float TrailCenterPosition = 0.5f;
	private const float ReArmDirectionDotThreshold = 0.2f;
	private Line2D bladeTrail;
	private bool slicing;
	private Vector2 previousPosition;
	private double elapsedTime;
	private int fishThisSwipe;
	private bool hasPlayedCuttingSound;
	private double lastCuttingSoundTime;
	private bool sliceSfxArmed = true;
	private float sliceSfxDistance;
	private Vector2 lastCuttingSoundDirection = Vector2.Zero;

	private readonly List<TimedSample> swipeHistory = new List<TimedSample>();
	private readonly List<TimedSample> trailSamples = new List<TimedSample>();
	private readonly HashSet<FlyingFishTarget> slicedFish = new HashSet<FlyingFishTarget>();

	// Stores a cursor position and the time it was recorded.
	private struct TimedSample
	{
		public Vector2 Position;
		public double Time;

		public TimedSample(Vector2 position, double time)
		{
			Position = position;
			Time = time;
		}
	}

	// Checks the required references, creates the blade trail, and connects cursor input signals.
	public override void _Ready()
	{
		cursor = GetTree().Root.GetNodeOrNull<CursorNode>("Cursor/CursorNode");

		if (cursor == null || fishLauncher == null || gameHud == null)
		{
			GD.PushError("SliceDetector: assign the cursor, fish launcher and HUD in the Inspector.");
			SetProcess(false);
			return;
		}

		bladeTrail = new Line2D();
		bladeTrail.Width = trailWidth;
		bladeTrail.DefaultColor = Colors.White;

		Gradient trailGradient = new Gradient();
		trailGradient.SetColor(0, new Color(1f, 1f, 1f, 0f));
		trailGradient.SetColor(1, new Color(1f, 1f, 1f, 0f));
		trailGradient.AddPoint(TrailEdgePosition, Colors.White);
		trailGradient.AddPoint(1f - TrailEdgePosition, Colors.White);

		// Tapers the sword slash to a point at both ends.
		bladeTrail.Gradient = trailGradient;
		Curve trailCurve = new Curve();
		trailCurve.AddPoint(new Vector2(0f, 0f));
		trailCurve.AddPoint(new Vector2(TrailEdgePosition, TrailTaperWidth));
		trailCurve.AddPoint(new Vector2(TrailCenterPosition, 1f));
		trailCurve.AddPoint(new Vector2(1f - TrailEdgePosition, TrailTaperWidth));
		trailCurve.AddPoint(new Vector2(1f, 0f));
		bladeTrail.WidthCurve = trailCurve;

		AddChild(bladeTrail);

		cursor.PrimaryPressed += OnPrimaryPressed;
		cursor.PrimaryReleased += OnPrimaryReleased;
	}

	public void StopSlicing()
	{
		slicing = false;
		sliceSfxArmed = true;
		sliceSfxDistance = 0f;
		lastCuttingSoundDirection = Vector2.Zero;

		if (cursor != null)
		{
			cursor.PrimaryPressed -= OnPrimaryPressed;
			cursor.PrimaryReleased -= OnPrimaryReleased;
		}
		bladeTrail?.ClearPoints();
		SetProcess(false);
	}

	// The cursor is an autoload that outlives this scene, so stop listening to it
	public override void _ExitTree()
	{
		if (cursor != null)
		{
			cursor.PrimaryPressed -= OnPrimaryPressed;
			cursor.PrimaryReleased -= OnPrimaryReleased;
		}
	}

	// Tracks cursor movement, calculates swipe speed, checks for fish intersections, and updates the fading trail.
	public override void _Process(double delta)
	{
		elapsedTime += delta;

		while (trailSamples.Count > 0 &&
			   elapsedTime - trailSamples[0].Time > trailDuration)
		{
			trailSamples.RemoveAt(0);
		}

		bladeTrail.ClearPoints();

		foreach (TimedSample sample in trailSamples)
		{
			bladeTrail.AddPoint(ScreenToLocal(sample.Position));
		}

		if (!slicing)
		{
			return;
		}

		Vector2 currentPosition = cursor.ScreenPosition;
		Vector2 frameDelta = currentPosition - previousPosition;
		float frameDistanceSquared = frameDelta.LengthSquared();

		if (frameDistanceSquared < 1f)
		{
			// Cursor stopped moving: reset accumulated swipe distance and re-arm for the next swipe.
			sliceSfxDistance = 0f;
			sliceSfxArmed = true;
			return;
		}
		swipeHistory.Add(new TimedSample(currentPosition, elapsedTime));

		while (swipeHistory.Count > 1 &&
			   elapsedTime - swipeHistory[0].Time > historyDuration)
		{
			swipeHistory.RemoveAt(0);
		}
		bool swipeIsFast = false;
		float currentSwipeSpeed = 0f;
		if (swipeHistory.Count >= 2)
		{
			TimedSample oldest = swipeHistory[0];
			double timePassed = elapsedTime - oldest.Time;

			if (timePassed > 0.001)
			{
				currentSwipeSpeed = oldest.Position.DistanceTo(currentPosition) / (float)timePassed;

				if (currentSwipeSpeed >= minimumSwipeSpeed)
				{
					swipeIsFast = true;
					CheckForSlices(previousPosition, currentPosition);
				}
			}
		}

		UpdateSliceSfx(frameDelta, Mathf.Sqrt(frameDistanceSquared), currentSwipeSpeed);

		if (swipeIsFast)
		{
			trailSamples.Add(new TimedSample(currentPosition, elapsedTime));
			bladeTrail.AddPoint(ScreenToLocal(currentPosition));
		}

		previousPosition = currentPosition;
	}

	private void UpdateSliceSfx(Vector2 frameDelta, float frameDistance, float currentSwipeSpeed)
	{
		if (currentSwipeSpeed < SliceSfxMinSpeed)
		{
			sliceSfxDistance = 0f;
			sliceSfxArmed = true;
			return;
		}

		Vector2 moveDirection = frameDelta / frameDistance;
		if (!sliceSfxArmed
			&& lastCuttingSoundDirection != Vector2.Zero
			&& moveDirection.Dot(lastCuttingSoundDirection) < ReArmDirectionDotThreshold)
		{
			sliceSfxArmed = true;
			sliceSfxDistance = 0f;
		}

		if (!sliceSfxArmed)
		{
			return;
		}

		sliceSfxDistance += frameDistance;
		bool cooldownReady = !hasPlayedCuttingSound || elapsedTime - lastCuttingSoundTime >= SliceSfxCooldown;
		if (sliceSfxDistance >= SliceSfxMinDistance && cooldownReady)
		{
			AudioManager.Instance?.PlaySFX(AudioManager.CuttingNoise);
			hasPlayedCuttingSound = true;
			lastCuttingSoundTime = elapsedTime;
			sliceSfxArmed = false;
			sliceSfxDistance = 0f;
			lastCuttingSoundDirection = moveDirection;
		}
	}

	// Starts a new swipe, resets its movement history, and begins drawing the blade trail.
	private void OnPrimaryPressed(Vector2 position)
	{
		slicing = true;
		previousPosition = position;
		fishThisSwipe = 0;
		sliceSfxArmed = true;
		sliceSfxDistance = 0f;
		lastCuttingSoundDirection = Vector2.Zero;

		swipeHistory.Clear();
		swipeHistory.Add(new TimedSample(position, elapsedTime));

		trailSamples.Clear();
		trailSamples.Add(new TimedSample(position, elapsedTime));

		bladeTrail.ClearPoints();
		bladeTrail.AddPoint(ScreenToLocal(position));
	}

	// Stops slicing and clears the swipe history while allowing the trail to fade.
	private void OnPrimaryReleased(Vector2 position)
	{
		slicing = false;
		sliceSfxArmed = true;
		sliceSfxDistance = 0f;
		lastCuttingSoundDirection = Vector2.Zero;
		swipeHistory.Clear();
		comboManager?.SwipeEnded(fishThisSwipe, position);
		fishThisSwipe = 0;
	}

	private void OnFishSliced(FlyingFishTarget fish, Vector2 direction)
	{
		int points = comboManager != null ? comboManager.FishCut(fish) : fish.Data.Points;
		gameHud.AddScore(points);

		ScorePopup popup = new ScorePopup();
		fish.GetParent().AddChild(popup);
		popup.GlobalPosition = fish.GlobalPosition;
		popup.Setup(points);
	}

	// Checks active fish for intersections with the current swipe and awards points to sliced fish.
	private void CheckForSlices(Vector2 from, Vector2 to)
	{
		foreach (FlyingFishTarget fish in fishLauncher.InFlight)
		{
			if (fish == null || !GodotObject.IsInstanceValid(fish))
			{
				continue;
			}

			if (slicedFish.Contains(fish))
			{
				continue;
			}

			if (!fish.IntersectsSwipe(from, to))
			{
				continue;
			}

			slicedFish.Add(fish);
			fish.TreeExited += () => slicedFish.Remove(fish);

			if (!fish.ShouldCut)
			{
				EmitSignal(SignalName.IncorrectFishSliced);
				continue;
			}

			fish.Sliced += OnFishSliced;
			fish.Split(to - from);
			fishThisSwipe++;
		}
	}

	// Converts a viewport screen position into the local coordinate space used by the blade trail.
	private Vector2 ScreenToLocal(Vector2 position)
	{
		return GetGlobalTransformWithCanvas().AffineInverse() * position;
	}
}
