using Godot;

// The settings screen: a VolumeRow for each audio bus and a Back button. The main menu and the pause menu open it
// on top of themselves and free it when Finished fires. Back, Esc and the remote's B all close it.
// It keeps running while the game is paused, so it works from the pause menu and the game stays paused.
public partial class SettingsScreen : CanvasLayer
{
	[Signal] public delegate void FinishedEventHandler();

	// Assigned in the Inspector
	[Export] private Button backButton;

	private WiimoteManager wiimote;
	private bool finished;

	public override void _Ready()
	{
		if (backButton == null) {
			GD.PushError("SettingsScreen: assign the Back button in the Inspector");
		} else {
			backButton.Pressed += Finish;
		}

		wiimote = GetTree().Root.GetNodeOrNull<WiimoteManager>("WiimoteManager");
		if (wiimote != null) {
			wiimote.OnWiimoteBClicked += Finish;
		}
	}

	// The remote is an autoload that outlives this screen, so stop listening to it
	public override void _ExitTree()
	{
		if (wiimote != null) {
			wiimote.OnWiimoteBClicked -= Finish;
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("back")) {
			GetViewport().SetInputAsHandled();
			Finish();
		}
	}

	// Only fires once, even if Back and B land in the same frame
	private void Finish()
	{
		if (finished) {
			return;
		}
		finished = true;
		EmitSignal(SignalName.Finished);
	}
}
