using Godot;

// Wiimote calibration. Shows five targets one at a time 
// The player points at each one and presses A.
// The raw IR readings are then fitted to the targets to work out WiimoteManager's sensitivity and center offset, followed by a quick "point at the target" check and a choice to retry or accept. 
// Accepting saves the values in SaveManager, which get loaded back in at startup.
// Make sure to aim for the center of each target and not the edges
// Without a Wiimote connected, the mouse stands in for the IR camera.
public partial class CalibrationScreen : CanvasLayer
{
	// Emitted when the player accepts or cancels the calibration. The bool is true if accepted, false if canceled.
	[Signal] public delegate void FinishedEventHandler(bool accepted);
	// The calibration process has three steps: capturing the five targets, checking the result, and done (accept or retry). The step is used to decide what to do when the player presses A.
	private enum Step
	{
		Capturing,
		Checking,
		Done,
	}
	// Corner targets sit this far in from the edges of the screen
	private const float CornerInset = 150f;
	// Where the final check target appears as a fraction of the screen size. The check target is deliberately not at the center so the calibration is tested in a different part of the screen.
	private static readonly Vector2 CheckTargetSpot = new Vector2(0.3f, 0.65f);
	// The pointer must land within this many pixels of the check target to pass
	private const float CheckTolerance = 90f;
	// If the readings spread out less than this, the remote barely moved between targets and there's nothing to fit
	private const float MinReadingSpread = 1f;

	// Pretend remote used when no Wiimote is connected. Its readings are deliberately a bit off so calibration has something to correct and can be tested with a mouse.
	private static readonly Vector2 SimulatedRange = new Vector2(0.5f, 0.6f);
	private static readonly Vector2 SimulatedShift = new Vector2(40f, -30f);

	// Same IR camera and screen sizes WiimoteManager uses, so the math here matches its mapping
	private static readonly Vector2 IrCameraSize = new Vector2(1023f, 767f);
	private static readonly Vector2 ScreenSize = new Vector2(1920f, 1080f);
	// Divisor for finding midpoints/centers
	private const float MidpointDivisor = 2f;
	// Minimum number of target samples needed to fit a linear calibration
	private const int MinCalibrationTargets = 2;

	// Assigned in the Inspector
	[Export] private Control targetMarker;
	[Export] private Control checkMarker;
	[Export] private Label instructionsLabel;
	[Export] private Label progressLabel;
	[Export] private Label resultLabel;
	[Export] private Control buttonRow;
	[Export] private Button retryButton;
	[Export] private Button acceptButton;

	private WiimoteManager wiimote;
	private CanvasLayer cursorLayer;
	private CursorNode cursorNode;
	private Vector2[] targets;
	private Vector2[] recorded;
	private int index;
	private Step step;
	private Vector2 checkTarget;
	private Vector2 oldSensitivity;
	private Vector2 oldCenterOffset;
	private Vector2 newSensitivity;
	private Vector2 newCenterOffset;
	private ulong lastPressFrame = ulong.MaxValue;
	private bool usingRemote;
	// Checks all the slots are filled and the WiimoteManager autoload is present, then sets up the targets and starts capturing. Also remembers the current calibration for retry and cancel while subscribing to WiimoteManager's A button event.
	public override void _Ready()
	{
		if (targetMarker == null || checkMarker == null || instructionsLabel == null || progressLabel == null
				|| resultLabel == null || buttonRow == null || retryButton == null || acceptButton == null) {
			GD.PushError("CalibrationScreen: assign all the node slots in the Inspector");
			return;
		}

		wiimote = GetTree().Root.GetNodeOrNull<WiimoteManager>("WiimoteManager");
		if (wiimote == null) {
			GD.PushError("CalibrationScreen: the WiimoteManager autoload is missing");
			return;
		}
		cursorLayer = GetTree().Root.GetNodeOrNull<CanvasLayer>("Cursor");
		cursorNode = GetTree().Root.GetNodeOrNull<CursorNode>("Cursor/CursorNode");

		// Stay in Wiimote mode whenever the remote is connected and active in Wiimote
		// control mode, even before the player has aimed at the sensor bar.
		usingRemote = IsRemoteModeActive();

		oldSensitivity = wiimote.Sensitivity;
		oldCenterOffset = wiimote.CenterOffset;
		wiimote.OnWiimoteAClicked += OnAPressed;

		Vector2 size = GetViewport().GetVisibleRect().Size;
		targets = new Vector2[] {
			new Vector2(CornerInset, CornerInset),
			new Vector2(size.X - CornerInset, CornerInset),
			new Vector2(size.X - CornerInset, size.Y - CornerInset),
			new Vector2(CornerInset, size.Y - CornerInset),
			size / MidpointDivisor,
		};
		recorded = new Vector2[targets.Length];
		checkTarget = size * CheckTargetSpot;
		retryButton.MouseEntered += OnButtonMouseEntered;
		acceptButton.MouseEntered += OnButtonMouseEntered;

		StartCapture();
	}
	// Unsubscribe from WiimoteManager's A button event and ensure the crosshair stays visible when leaving the scene tree
	public override void _ExitTree()
	{
		if (wiimote != null) {
			wiimote.OnWiimoteAClicked -= OnAPressed;
		}
		EnsureCrosshairVisible();
	}
	// Handle left click and E key as A, and Escape key as back. The buttons are picked with A wherever the pointer is, so a remote can use them too.
	public override void _Input(InputEvent @event)
	{
		if (wiimote == null) {
			return;
		}

		if (@event.IsActionPressed("cursor_primary")) {
			GetViewport().SetInputAsHandled();
			OnAPressed();
		} else if (@event.IsActionPressed("back")) {
			GetViewport().SetInputAsHandled();
			Cancel();
		}
	}

	public override void _Process(double delta)
	{
		UpdateInputMode();
	}

	// Fits the sensitivity and center offset that make MapIrToScreen send each recorded X-flipped IR midpoint as close as possible to its target.
	// Returns false if the readings can't produce a usable calibration.
	public static bool TrySolve(Vector2[] rawIr, Vector2[] screenTargets, out Vector2 sensitivity, out Vector2 centerOffset)
	{
		sensitivity = Vector2.One;
		centerOffset = Vector2.Zero;
		if (rawIr == null || screenTargets == null) {
			return false;
		}
		int count = rawIr.Length;
		if (count < MinCalibrationTargets || count != screenTargets.Length) {
			return false;
		}

		// WiimoteManager.RawIrMidpoint is already X-flipped (1023 - xMidpoint), so MapIrToScreen
		// is a straight line directly on rawIr: screen = rawIr * slope + intercept.
		Vector2 camera = IrCameraSize;
		Vector2 meanIr = Vector2.Zero;
		Vector2 meanScreen = Vector2.Zero;
		for (int i = 0; i < count; i++) {
			meanIr += rawIr[i];
			meanScreen += screenTargets[i];
		}
		meanIr /= count;
		meanScreen /= count;

		Vector2 covariance = Vector2.Zero;
		Vector2 variance = Vector2.Zero;
		for (int i = 0; i < count; i++) {
			Vector2 ir = rawIr[i] - meanIr;
			covariance += ir * (screenTargets[i] - meanScreen);
			variance += ir * ir;
		}
		// The remote barely moved between targets, so there's nothing to fit
		if (variance.X < MinReadingSpread || variance.Y < MinReadingSpread) {
			return false;
		}

		Vector2 slope = covariance / variance;
		Vector2 intercept = meanScreen - slope * meanIr;

		// Turn the line back into WiimoteManager's terms
		Vector2 pixelsPerCameraUnit = ScreenSize / camera;
		Vector2 cameraCenter = camera / MidpointDivisor;
		sensitivity = slope / pixelsPerCameraUnit;
		centerOffset = cameraCenter * pixelsPerCameraUnit * (Vector2.One - sensitivity) - intercept;

		// A negative sensitivity means the targets came out flipped (pointed at in the wrong order)
		return sensitivity.X > 0f && sensitivity.Y > 0f && sensitivity.IsFinite() && centerOffset.IsFinite();
	}

	// Same math as WiimoteManager.ParseIrPointer(): RawIrMidpoint already flips X so moving
	// the remote right increases X, so map it directly without double-flipping.
	private static Vector2 MapIrToScreen(Vector2 rawIr, Vector2 sensitivity, Vector2 centerOffset)
	{
		Vector2 cameraCenter = IrCameraSize / MidpointDivisor;
		Vector2 centered = (rawIr - cameraCenter) * sensitivity;
		return (centered + cameraCenter) / IrCameraSize * ScreenSize - centerOffset;
	}

	// Called once at startup (by PauseMenu) so players don't need to recalibrate every time they play
	public static void ApplySavedCalibration(WiimoteManager wiimote)
	{
		if (SaveManager.Instance != null && SaveManager.Instance.HasWiimoteCalibration) {
			ApplyCalibration(wiimote, SaveManager.Instance.WiimoteSensitivity, SaveManager.Instance.WiimoteCenterOffset);
		}
	}

	// Sets the values WiimoteManager uses for every reading from then on
	private static void ApplyCalibration(WiimoteManager wiimote, Vector2 sensitivity, Vector2 centerOffset)
	{
		wiimote.Sensitivity = sensitivity;
		wiimote.CenterOffset = centerOffset;
	}

	// Turns a screen position into a simulated X-flipped IR midpoint matching
	// WiimoteManager.RawIrMidpoint, squeezed into part of the camera view and shifted.
	private static Vector2 SimulatedIr(Vector2 screenPosition)
	{
		Vector2 camera = IrCameraSize;
		Vector2 screen = ScreenSize;
		Vector2 fromCenter = (screenPosition - screen / MidpointDivisor) / screen * camera * SimulatedRange;
		return camera / MidpointDivisor + fromCenter + SimulatedShift;
	}
	// Starts the capture step, restoring the old calibration and showing the first target. The player points at each target in turn and presses A to record it.
	private void StartCapture()
	{
		step = Step.Capturing;
		index = 0;
		if (usingRemote) {
			ApplyCalibration(wiimote, oldSensitivity, oldCenterOffset);
		}

		// Keep the virtual crosshair visible during capture as well as Check/Done so the player
		// always has live aiming feedback while the OS cursor is hidden.
		EnsureCrosshairVisible();

		if (usingRemote) {
			instructionsLabel.Text = "Point the Wii Remote at the center of each target and press A.";
		} else {
			instructionsLabel.Text = "Mouse mode active (no active Wii Remote input). Point at the center of each target and click (or press E).";
		}
		resultLabel.Text = "";
		checkMarker.Visible = false;
		buttonRow.Visible = false;
		ShowTarget();
	}
	// Moves the target marker to the current target and updates the progress label. Called at the start of capture and after each target is recorded.
	private void ShowTarget()
	{
		MoveMarker(targetMarker, targets[index]);
		progressLabel.Text = $"Target {index + 1} of {targets.Length}";
	}
	// Called when the player presses A. Depending on the step, it either records a target, checks the calibration, or presses a button under the pointer.
	private void OnAPressed()
	{
		// A left click arrives twice, so only take one per frame since it fires both cursor_primary and WiimoteManager.OnWiimoteAClicked in the same frames.
		ulong frame = Engine.GetProcessFrames();
		if (frame == lastPressFrame) {
			return;
		}
		lastPressFrame = frame;

		if (step == Step.Capturing) {
			CaptureTarget();
		} else if (step == Step.Checking) {
			FinishCheck();
		} else {
			PressButtonUnderPointer();
		}
	}
	// Reads the current raw IR reading and stores it in the recorded array. If all targets have been recorded, it fits a new sensitivity and center offset. If that fails, it shows an error and lets the player retry. Otherwise, it starts the check step.
	private void CaptureTarget()
	{
		if (!TryReadRawIr(out Vector2 raw)) {
			resultLabel.Text = "The remote can't see the sensor bar. Point it at the screen and try again.";
			return;
		}

		AudioManager.Instance?.PlaySFX(AudioManager.Calibrating);
		resultLabel.Text = "";
		recorded[index] = raw;
		index++;
		if (index < targets.Length) {
			ShowTarget();
			return;
		}

		if (!TrySolve(recorded, targets, out newSensitivity, out newCenterOffset)) {
			instructionsLabel.Text = "That calibration didn't work.";
			resultLabel.Text = "Make sure to point at each target in turn, then try again.";
			targetMarker.Visible = false;
			ShowChoice(false);
			return;
		}
		StartCheck();
	}
	// Applies the new calibration and shows the check target. CursorNode renders the single calibrated crosshair.
	private void StartCheck()
	{
		step = Step.Checking;
		if (usingRemote) {
			ApplyCalibration(wiimote, newSensitivity, newCenterOffset);
		}
		EnsureCrosshairVisible();

		MoveMarker(targetMarker, checkTarget);
		checkMarker.Visible = false;
		instructionsLabel.Text = "Last step: point at the target and press A to check the calibration.";
		progressLabel.Text = "Check";
	}
	// Reads the current raw IR reading, maps it to the screen with the new calibration, and compares it to the check target. Shows how far off it was and lets the player accept or retry.
	private void FinishCheck()
	{
		if (!TryReadRawIr(out Vector2 raw)) {
			resultLabel.Text = "The remote can't see the sensor bar. Point it at the screen and try again.";
			return;
		}

		AudioManager.Instance?.PlaySFX(AudioManager.Calibrating);
		float miss = MapIrToScreen(raw, newSensitivity, newCenterOffset).DistanceTo(checkTarget);
		if (miss <= CheckTolerance) {
			resultLabel.Text = $"Looks good! The pointer landed {miss:0} pixels from the target.";
		} else {
			resultLabel.Text = $"The pointer landed {miss:0} pixels from the target, so you may want to retry.";
		}
		instructionsLabel.Text = "Accept this calibration, or retry it.";
		ShowChoice(true);
	}
	// Shows the retry and accept buttons. Accept is hidden only when the calibration couldn't be worked out
	private void ShowChoice(bool canAccept)
	{
		step = Step.Done;
		buttonRow.Visible = true;
		acceptButton.Visible = canAccept;
		EnsureCrosshairVisible();
	}

	// The buttons are picked with A wherever the visible crosshair is.
	private void PressButtonUnderPointer()
	{
		Vector2 pointer = GetUiPointer();
		if (retryButton.IsVisibleInTree() && retryButton.GetGlobalRect().HasPoint(pointer)) {
			AudioManager.Instance?.PlaySFX(AudioManager.MenuClick);
			StartCapture();
		} else if (acceptButton.IsVisibleInTree() && acceptButton.GetGlobalRect().HasPoint(pointer)) {
			Accept();
		}
	}

	private static void OnButtonMouseEntered()
	{
		AudioManager.Instance?.PlaySFX(AudioManager.MenuHover);
	}
	// Returns true only when the Wii Remote is connected, streaming packets, and in Wiimote control mode.
	private bool IsRemoteModeActive()
	{
		return wiimote != null
			&& wiimote.IsWiimoteActive
			&& wiimote.CurrentControlMode == WiimoteManager.ControlMode.Wiimote;
	}

	// Polls for live transitions between Wiimote and Keyboard/Mouse mode (Home, F8, or disconnect/reconnect)
	// and restarts the calibration run so real IR readings and simulated mouse readings are never mixed.
	private void UpdateInputMode()
	{
		if (wiimote == null || targets == null || recorded == null) {
			return;
		}

		bool remoteNow = IsRemoteModeActive();
		if (remoteNow == usingRemote) {
			return;
		}

		usingRemote = remoteNow;
		if (wiimote != null) {
			ApplyCalibration(wiimote, oldSensitivity, oldCenterOffset);
		}
		if (recorded != null) {
			System.Array.Clear(recorded);
		}
		newSensitivity = Vector2.One;
		newCenterOffset = Vector2.Zero;

		StartCapture();
		resultLabel.Text = usingRemote
			? "Switched to Wii Remote mode. Calibration restarted."
			: "Switched to Mouse mode. Calibration restarted.";
	}

	// Saves the new calibration in SaveManager when calibrating with an active Wiimote and emits the Finished signal with true.
	// Mouse simulation skips saving so it never overwrites a real Wiimote calibration.
	private void Accept()
	{
		AudioManager.Instance?.PlaySFX(AudioManager.CalibrationComplete);
		if (usingRemote && IsRemoteModeActive()) {
			ApplyCalibration(wiimote, newSensitivity, newCenterOffset);
			if (SaveManager.Instance != null) {
				SaveManager.Instance.WiimoteSensitivity = newSensitivity;
				SaveManager.Instance.WiimoteCenterOffset = newCenterOffset;
			}
		}
		EmitSignal(SignalName.Finished, true);
	}
	// Restores the old calibration when using a Wiimote and emits the Finished signal with false.
	private void Cancel()
	{
		if (usingRemote && wiimote != null) {
			ApplyCalibration(wiimote, oldSensitivity, oldCenterOffset);
		}
		EmitSignal(SignalName.Finished, false);
	}
	// Reads HasIrTracking and RawIrMidpoint directly from WiimoteManager so holding steady on a target never triggers
	// a false timeout and StartCheck() calibration updates cannot race against inverse screen math.
	private bool TryReadRawIr(out Vector2 raw)
	{
		if (usingRemote) {
			if (!IsRemoteModeActive() || !wiimote.HasIrTracking) {
				raw = Vector2.Zero;
				return false;
			}
			raw = wiimote.RawIrMidpoint;
			return true;
		}
		raw = SimulatedIr(GetPointer());
		return true;
	}
	// Hit-test UI buttons against the smoothed CursorNode crosshair so clicks match what the player sees.
	private Vector2 GetUiPointer()
	{
		if (cursorNode != null) {
			return cursorNode.ScreenPosition;
		}
		return GetPointer();
	}
	// Returns the current pointer position in screen coordinates.
	private Vector2 GetPointer()
	{
		if (InputManager.Instance != null) {
			return InputManager.Instance.PointerPosition;
		}
		return GetViewport().GetMousePosition();
	}
	// Moves a marker to the given screen position and makes it visible. The marker's position is its top left corner, so the center is adjusted to match the given position.
	private static void MoveMarker(Control marker, Vector2 center)
	{
		marker.Position = center - marker.Size / MidpointDivisor;
		marker.Visible = true;
	}
	// Keeps the global Cursor CanvasLayer and CursorNode visible across every calibration phase.
	private void EnsureCrosshairVisible()
	{
		if (cursorLayer != null) {
			cursorLayer.Visible = true;
		}
		if (cursorNode != null) {
			cursorNode.Visible = true;
		}
	}
}
