using Godot;

// Made a river and fish in it
public partial class VolumeRiver : Control
{
	[Signal] public delegate void VolumeDragChangedEventHandler(int percent);
	[Signal] public delegate void VolumeDragEndedEventHandler();

	// The river aspects
	private const float RiverHeight = 40f;
	private const int RiverCornerRadius = 20;
	private const int RiverBorderWidth = 3;
	private const float BankMargin = 34f;
	private const int RipplesPerLane = 5;
	private const float RippleLength = 16f;
	private const float RippleWidth = 2f;
	private const float RippleSpeed = 40f; 
	private const float RippleLaneGap = 8f; 
	private const int PebbleCount = 9;
	private const float PebbleRadius = 2.5f;
	// The fish
	private const float FishScale = 2.2f;
	private const float FishFramesPerSecond = 8f;
	private const float FishFacingUpstream = Mathf.Pi / 2f;
	private const float FishWiggle = 0.08f; // radians it sways from side to side
	private const float FishWiggleSpeed = 5f;
	private const float SwimSpeed = 1.5f; // how much of the river it covers per second
	// The percent above the fish
	private const int LabelFontSize = 26;
	private const int LabelOutlineSize = 8;
	private const float LabelGap = 2f;

	private static readonly Color DeepWater = new Color(0.1f, 0.33f, 0.52f);
	private static readonly Color SwumWater = new Color(0.27f, 0.66f, 0.86f);
	private static readonly Color MutedWater = new Color(0.45f, 0.5f, 0.55f);
	private static readonly Color RiverEdge = new Color(0.04f, 0.1f, 0.22f);
	private static readonly Color RippleColor = new Color(1f, 1f, 1f, 0.35f);
	private static readonly Color PebbleColor = new Color(0.86f, 0.79f, 0.56f);
	private static readonly Color MutedFish = new Color(0.6f, 0.6f, 0.6f, 0.6f);

	// The fish's swimming sprite sheet from the assets
	public Texture2D Fish { get; set; }

	private int percent = VolumeSettings.MaxPercent;
	private bool muted;
	// 0 at the left bank and 1 at the right. Catches up to the level so the fish swims there.
	private float fishProgress = 1f;
	private float time;
	private StyleBoxFlat riverStyle;
	private StyleBoxFlat swumStyle;
	private CursorNode cursor;
	private bool isDragging;
	private int lastDraggedPercent = -1;

	public override void _Ready()
	{
		riverStyle = RoundedBox(DeepWater, RiverBorderWidth, RiverCornerRadius);
		swumStyle = RoundedBox(SwumWater, 0, RiverCornerRadius - RiverBorderWidth);
		MouseFilter = MouseFilterEnum.Stop;

		cursor = GetTree().Root.GetNodeOrNull<CursorNode>("Cursor/CursorNode");
		if (cursor != null) {
			cursor.PrimaryPressed += OnCursorPrimaryPressed;
			cursor.PrimaryReleased += OnCursorPrimaryReleased;
		}
	}

	public override void _ExitTree()
	{
		isDragging = false;
		if (cursor != null) {
			cursor.PrimaryPressed -= OnCursorPrimaryPressed;
			cursor.PrimaryReleased -= OnCursorPrimaryReleased;
		}
	}

	// Shows a new level. With swim the fish swims there, otherwise it starts there, mainly for when the screen opens
	public void ShowLevel(int newPercent, bool isMuted, bool swim)
	{
		percent = newPercent;
		muted = isMuted;
		if (!swim) {
			fishProgress = Level;
		}
		QueueRedraw();
	}

	private float Level => percent / (float)VolumeSettings.MaxPercent;

	public override void _Process(double delta)
	{
		time += (float)delta;
		if (isDragging && cursor != null) {
			if (!cursor.IsPrimaryHeld) {
				EndDrag();
			} else {
				UpdatePercentFromScreenPosition(cursor.ScreenPosition);
			}
		}
		fishProgress = Mathf.MoveToward(fishProgress, Level, SwimSpeed * (float)delta);
		QueueRedraw();
	}

	public override void _GuiInput(InputEvent @event)
	{
		// Fallback when CursorNode autoload is absent (e.g., running the scene directly).
		if (cursor != null) {
			return;
		}

		if (@event is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left) {
			if (mouseButton.Pressed) {
				BeginDrag(GetGlobalMousePosition());
			} else if (isDragging) {
				EndDrag();
			}
			AcceptEvent();
		} else if (isDragging && @event is InputEventMouseMotion) {
			UpdatePercentFromScreenPosition(GetGlobalMousePosition());
			AcceptEvent();
		}
	}

	private void OnCursorPrimaryPressed(Vector2 screenPosition)
	{
		if (!IsVisibleInTree()) {
			return;
		}

		Vector2 localPos = ScreenToLocal(screenPosition);
		if (new Rect2(Vector2.Zero, Size).HasPoint(localPos)) {
			BeginDrag(screenPosition);
		}
	}

	private void OnCursorPrimaryReleased(Vector2 screenPosition)
	{
		if (isDragging) {
			EndDrag();
		}
	}

	private void BeginDrag(Vector2 screenPosition)
	{
		isDragging = true;
		lastDraggedPercent = -1;
		UpdatePercentFromScreenPosition(screenPosition);
	}

	private void EndDrag()
	{
		if (!isDragging) {
			return;
		}
		isDragging = false;
		lastDraggedPercent = -1;
		EmitSignal(SignalName.VolumeDragEnded);
	}

	private void UpdatePercentFromScreenPosition(Vector2 screenPosition)
	{
		Vector2 localPos = ScreenToLocal(screenPosition);
		float minX = BankMargin;
		float maxX = Mathf.Max(minX + 1f, Size.X - BankMargin);
		float ratio = Mathf.Clamp((localPos.X - minX) / (maxX - minX), 0f, 1f);
		int draggedPercent = Mathf.RoundToInt(Mathf.Lerp(VolumeSettings.MinPercent, VolumeSettings.MaxPercent, ratio));

		if (draggedPercent == lastDraggedPercent) {
			return;
		}
		lastDraggedPercent = draggedPercent;
		EmitSignal(SignalName.VolumeDragChanged, draggedPercent);
	}

	private Vector2 ScreenToLocal(Vector2 screenPosition)
	{
		return GetGlobalTransformWithCanvas().AffineInverse() * screenPosition;
	}

	public override void _Draw()
	{
		Rect2 river = new Rect2(0f, Size.Y - RiverHeight, Size.X, RiverHeight);
		float fishX = Mathf.Lerp(river.Position.X + BankMargin, river.End.X - BankMargin, fishProgress);

		riverStyle.BgColor = muted ? MutedWater : DeepWater;
		DrawStyleBox(riverStyle, river);
		if (!muted && fishProgress > 0f) {
			// At least as wide as it is tall, so the rounded end still looks right near 0%
			float swumWidth = Mathf.Max(fishX - river.Position.X, RiverHeight);
			DrawStyleBox(swumStyle, new Rect2(river.Position, new Vector2(swumWidth, RiverHeight)).Grow(-RiverBorderWidth));
		}

		DrawRipples(river);
		for (int i = 1; i <= PebbleCount; i++) {
			float x = Mathf.Lerp(river.Position.X + BankMargin, river.End.X - BankMargin, i / (float)(PebbleCount + 1));
			DrawCircle(new Vector2(x, river.End.Y - RiverBorderWidth - PebbleRadius * 2f), PebbleRadius, PebbleColor);
		}

		DrawFish(new Vector2(fishX, river.GetCenter().Y));
		DrawLevelLabel(fishX, river.Position.Y);
	}

	// Short white lines drifting left to look like a current
	private void DrawRipples(Rect2 river)
	{
		float left = river.Position.X + RiverCornerRadius;
		float travel = river.Size.X - RiverCornerRadius * 2f - RippleLength;
		float spacing = travel / RipplesPerLane;
		float[] lanes = { -RippleLaneGap, RippleLaneGap };
		for (int lane = 0; lane < lanes.Length; lane++) {
			for (int i = 0; i < RipplesPerLane; i++) {
				// The second lane is shifted half a gap so the ripples don't line up
				float x = left + Mathf.PosMod(i * spacing + lane * spacing / 2f - time * RippleSpeed, travel);
				float y = river.GetCenter().Y + lanes[lane];
				DrawLine(new Vector2(x, y), new Vector2(x + RippleLength, y), RippleColor, RippleWidth);
			}
		}
	}

	private void DrawFish(Vector2 position)
	{
		if (Fish == null) {
			return;
		}
		int frameSize = Fish.GetHeight();
		int frames = Mathf.Max(1, Fish.GetWidth() / frameSize);
		int frame = (int)(time * FishFramesPerSecond) % frames;
		float sway = Mathf.Sin(time * FishWiggleSpeed) * FishWiggle;

		DrawSetTransform(position, FishFacingUpstream + sway, Vector2.One * FishScale);
		Rect2 onScreen = new Rect2(-frameSize / 2f, -frameSize / 2f, frameSize, frameSize);
		Rect2 inSheet = new Rect2(frame * frameSize, 0f, frameSize, frameSize);
		DrawTextureRectRegion(Fish, onScreen, inSheet, muted ? MutedFish : Colors.White);
		DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
	}

	// The percent, or "Muted", centered over the fish but kept inside the bar
	private void DrawLevelLabel(float fishX, float riverTop)
	{
		string text = muted ? "Muted" : $"{percent}%";
		Font font = GetThemeDefaultFont();
		Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1, LabelFontSize);
		float x = Mathf.Clamp(fishX - size.X / 2f, 0f, Size.X - size.X);
		Vector2 baseline = new Vector2(x, riverTop - LabelGap - font.GetDescent(LabelFontSize));
		DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, LabelFontSize, LabelOutlineSize, RiverEdge);
		DrawString(font, baseline, text, HorizontalAlignment.Left, -1, LabelFontSize, Colors.White);
	}

	private static StyleBoxFlat RoundedBox(Color color, int border, int cornerRadius)
	{
		StyleBoxFlat box = new StyleBoxFlat { BgColor = color, BorderColor = RiverEdge };
		box.SetBorderWidthAll(border);
		box.SetCornerRadiusAll(cornerRadius);
		return box;
	}
}
