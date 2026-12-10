using Godot;

/// Virtual crosshair driven by the Wii Remote when IR tracking is active, or by
/// mouse movement and WASD/arrow keys when the remote is idle or disconnected.
public partial class CursorNode : Node2D
{
	[Signal] public delegate void PrimaryPressedEventHandler(Vector2 screenPosition);
	[Signal] public delegate void PrimaryReleasedEventHandler(Vector2 screenPosition);
	[Signal] public delegate void SecondaryPressedEventHandler(Vector2 screenPosition);
	[Signal] public delegate void RecalibratedEventHandler();

	private const float MinDeltaSeconds = 0.0001f;
	private const float MinCutoffFloor = 0.001f;
	private const float OneEuroUnit = 1.0f;

	[Export] public float KeyboardSpeed = 600f;
	// Suppresses stationary hand jitter when raw pointer movement stays inside this radius.
	[Export] private float deadzonePixels = 3.0f;
	// One-Euro filter tuning: low minCutoff smooths slow aiming, higher beta removes lag on fast flicks.
	[Export] private float oneEuroMinCutoff = 1.5f;
	[Export] private float oneEuroBeta = 0.015f;
	[Export] private float oneEuroDCutoff = 1.0f;
	[Export] public bool HideSystemCursor = true;

	[Export] public Color PressedTint = new Color(1f, 0.8f, 0.2f);

	private Vector2 _screenPosition;
	private WiimoteManager _wiimote;
	private OneEuroAxis _filterX;
	private OneEuroAxis _filterY;
	private bool _wasTracking;
	private WiimoteManager.ControlMode _lastControlMode = WiimoteManager.ControlMode.Wiimote;

	public Vector2 ScreenPosition
	{
		get => _screenPosition;
		set
		{
			_screenPosition = value.Clamp(Vector2.Zero, GetViewportRect().Size);

			if (InputManager.Instance != null)
			{
				InputManager.Instance.PointerPosition = _screenPosition;
			}
		}
	}

	public bool IsPrimaryHeld { get; private set; }

	public override void _Ready()
	{
		if (HideSystemCursor)
		{
			Input.MouseMode = Input.MouseModeEnum.Hidden;
		}

		_wiimote = GetTree().Root.GetNodeOrNull<WiimoteManager>("WiimoteManager");
		ScreenPosition = GetViewport().GetMousePosition();
		UpdateGlobalPosition();
	}

	public override void _ExitTree()
	{
		if (HideSystemCursor)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
		}
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventMouseMotion motion)
		{
			ScreenPosition = motion.Position;
		}
		else if (@event.IsActionPressed("cursor_primary"))
		{
			SetPrimaryHeld(true);
		}
		else if (@event.IsActionReleased("cursor_primary"))
		{
			SetPrimaryHeld(false);
		}
		else if (@event.IsActionPressed("cursor_secondary"))
		{
			EmitSignal(SignalName.SecondaryPressed, ScreenPosition);
		}
		else if (@event.IsActionPressed("cursor_recalibrate"))
		{
			Recalibrate();
		}
	}

	public override void _Process(double delta)
	{
		float dt = Mathf.Max((float)delta, MinDeltaSeconds);

		Vector2 direction = Input.GetVector("cursor_left", "cursor_right", "cursor_up", "cursor_down");
		if (direction != Vector2.Zero)
		{
			ScreenPosition += direction * KeyboardSpeed * dt;
			GetViewport().WarpMouse(ScreenPosition);
		}

		_wiimote ??= GetTree().Root.GetNodeOrNull<WiimoteManager>("WiimoteManager");
		if (_wiimote != null && _wiimote.CurrentControlMode != _lastControlMode)
		{
			_lastControlMode = _wiimote.CurrentControlMode;
			if (_lastControlMode == WiimoteManager.ControlMode.Wiimote)
			{
				// Reset One-Euro state immediately on mode return so re-entry snaps cleanly.
				ResetOneEuroFilter();
				_wasTracking = false;
			}
		}

		bool hasLiveTracking = _wiimote != null
			&& _wiimote.IsWiimoteActive
			&& _wiimote.HasIrTracking
			&& _wiimote.CurrentControlMode == WiimoteManager.ControlMode.Wiimote;

		// Only filter and warp the OS mouse while in Wiimote mode with live IR lock;
		// in KeyboardMouse mode or when tracking is lost, let mouse and keyboard drive
		// the crosshair with zero warping or snapping.
		if (InputManager.Instance != null && hasLiveTracking)
		{
			Vector2 viewportSize = GetViewportRect().Size;
			Vector2 clampedTarget = InputManager.Instance.PointerPosition.Clamp(Vector2.Zero, viewportSize);

			if (!_wasTracking)
			{
				// Reset the filter on re-entry so the cursor snaps cleanly to the new aim point.
				ResetOneEuroFilter();
				Vector2 snapped = FilterPosition(clampedTarget, dt).Clamp(Vector2.Zero, viewportSize);
				_screenPosition = snapped;
			}
			else if (clampedTarget.DistanceTo(_screenPosition) >= deadzonePixels)
			{
				Vector2 filtered = FilterPosition(clampedTarget, dt);
				_screenPosition = filtered.Clamp(Vector2.Zero, viewportSize);
			}

			GetViewport().WarpMouse(_screenPosition);
		}
		else if (_wasTracking)
		{
			ResetOneEuroFilter();
		}

		_wasTracking = hasLiveTracking;
		UpdateGlobalPosition();
	}

	/// Snaps cursor back to the middle of the screen and resets filter history.
	public void Recalibrate()
	{
		ResetOneEuroFilter();
		ScreenPosition = GetViewportRect().GetCenter();
		GetViewport().WarpMouse(ScreenPosition);
		EmitSignal(SignalName.Recalibrated);
	}

	private Vector2 FilterPosition(Vector2 target, float dt)
	{
		float x = _filterX.Filter(target.X, dt, oneEuroMinCutoff, oneEuroBeta, oneEuroDCutoff);
		float y = _filterY.Filter(target.Y, dt, oneEuroMinCutoff, oneEuroBeta, oneEuroDCutoff);
		return new Vector2(x, y);
	}

	private void ResetOneEuroFilter()
	{
		_filterX.Reset();
		_filterY.Reset();
	}

	private void SetPrimaryHeld(bool held)
	{
		IsPrimaryHeld = held;
		Modulate = held ? PressedTint : Colors.White;
		EmitSignal(held ? SignalName.PrimaryPressed : SignalName.PrimaryReleased, ScreenPosition);
	}

	private void UpdateGlobalPosition()
	{
		GlobalPosition = GetCanvasTransform().AffineInverse() * ScreenPosition;
	}

	private struct OneEuroAxis
	{
		private bool _initialized;
		private float _prevRaw;
		private float _filteredValue;
		private float _filteredDerivative;

		public void Reset()
		{
			_initialized = false;
			_prevRaw = 0f;
			_filteredValue = 0f;
			_filteredDerivative = 0f;
		}

		public float Filter(float raw, float dt, float minCutoff, float beta, float dCutoff)
		{
			if (!_initialized)
			{
				_initialized = true;
				_prevRaw = raw;
				_filteredValue = raw;
				_filteredDerivative = 0f;
				return raw;
			}

			float rawDerivative = (raw - _prevRaw) / dt;
			_prevRaw = raw;

			float dAlpha = SmoothingFactor(dt, dCutoff);
			_filteredDerivative = Mathf.Lerp(_filteredDerivative, rawDerivative, dAlpha);

			// Increase cutoff frequency proportionally to speed so fast swipes have minimal lag.
			float adaptiveCutoff = minCutoff + (beta * Mathf.Abs(_filteredDerivative));
			float alpha = SmoothingFactor(dt, adaptiveCutoff);
			_filteredValue = Mathf.Lerp(_filteredValue, raw, alpha);
			return _filteredValue;
		}

		private static float SmoothingFactor(float dt, float cutoff)
		{
			float safeCutoff = Mathf.Max(cutoff, MinCutoffFloor);
			float tau = OneEuroUnit / (Mathf.Tau * safeCutoff);
			return dt / (dt + tau);
		}
	}
}
