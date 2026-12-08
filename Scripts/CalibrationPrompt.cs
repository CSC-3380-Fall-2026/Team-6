using Godot;

// Startup popup shown once per session when an active Wii Remote is detected on the main menu.
// Lets the player jump straight into CalibrationScreen or dismiss and keep default/saved settings.
public partial class CalibrationPrompt : CanvasLayer
{
	[Signal] public delegate void CalibrateRequestedEventHandler();
	[Signal] public delegate void DismissedEventHandler();

	private const string SendToCalibratePath = "ButtonContainer/SendToCalibrate";
	private const string UseDefaultPath = "ButtonContainer/UseDefault";
	private const string CloseButtonPath = "CloseButton";

	[Export] private Button sendToCalibrateButton;
	[Export] private Button useDefaultButton;
	[Export] private Button closeButton;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;

		sendToCalibrateButton ??= GetNodeOrNull<Button>(SendToCalibratePath);
		useDefaultButton ??= GetNodeOrNull<Button>(UseDefaultPath);
		closeButton ??= GetNodeOrNull<Button>(CloseButtonPath);

		if (sendToCalibrateButton == null || useDefaultButton == null || closeButton == null) {
			GD.PushError("CalibrationPrompt: missing required button nodes.");
			return;
		}

		sendToCalibrateButton.Pressed += OnCalibratePressed;
		useDefaultButton.Pressed += OnDismissPressed;
		closeButton.Pressed += OnDismissPressed;
	}

	public override void _ExitTree()
	{
		if (sendToCalibrateButton != null) {
			sendToCalibrateButton.Pressed -= OnCalibratePressed;
		}
		if (useDefaultButton != null) {
			useDefaultButton.Pressed -= OnDismissPressed;
		}
		if (closeButton != null) {
			closeButton.Pressed -= OnDismissPressed;
		}
	}

	private void OnCalibratePressed()
	{
		EmitSignal(SignalName.CalibrateRequested);
		QueueFree();
	}

	private void OnDismissPressed()
	{
		EmitSignal(SignalName.Dismissed);
		QueueFree();
	}
}
