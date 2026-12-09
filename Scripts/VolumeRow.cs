using Godot;

// Settings screen volume row, with a fish swimming up a river. Mute button as well
public partial class VolumeRow : HBoxContainer
{
	// Master, Music, SFX or Ambience, as named in default_bus_layout.tres
	[Export] private string bus = VolumeSettings.Master;
	// Name shown at the start of the row
	[Export] private string title = "Master";
	// The fish that swims in this row's river, used already made fish
	[Export] private Texture2D fish;

	// Assigned in the Inspector
	[Export] private Label nameLabel;
	[Export] private Button minusButton;
	[Export] private Button plusButton;
	[Export] private Button muteButton;
	[Export] private VolumeRiver river;

	private bool dragChangedVolume;

	public override void _Ready()
	{
		if (nameLabel == null || minusButton == null || plusButton == null || muteButton == null || river == null) {
			GD.PushError("VolumeRow: assign the name label, the three buttons and the river in the Inspector");
			return;
		}

		nameLabel.Text = title;
		river.Fish = fish;
		river.VolumeDragChanged += OnRiverDragChanged;
		river.VolumeDragEnded += OnRiverDragEnded;
		minusButton.Pressed += () => ChangeVolume(-VolumeSettings.Step);
		plusButton.Pressed += () => ChangeVolume(VolumeSettings.Step);
		muteButton.Pressed += ToggleMute;
		Refresh(false);
	}

	public override void _ExitTree()
	{
		if (river != null) {
			river.VolumeDragChanged -= OnRiverDragChanged;
			river.VolumeDragEnded -= OnRiverDragEnded;
		}
	}

	private void OnRiverDragChanged(int percent)
	{
		int clamped = Mathf.Clamp(percent, VolumeSettings.MinPercent, VolumeSettings.MaxPercent);
		if (clamped == VolumeSettings.GetPercent(bus)) {
			return;
		}
		dragChangedVolume = true;
		VolumeSettings.SetPercent(bus, clamped);
		Refresh(false);
	}

	private void OnRiverDragEnded()
	{
		if (!dragChangedVolume) {
			return;
		}
		dragChangedVolume = false;
		PlayPreview();
	}

	private void ChangeVolume(int change)
	{
		VolumeSettings.SetPercent(bus, VolumeSettings.GetPercent(bus) + change);
		Refresh(true);
		PlayPreview();
	}

	private void ToggleMute()
	{
		VolumeSettings.SetMuted(bus, !VolumeSettings.IsMuted(bus));
		Refresh(true);
		PlayPreview();
	}
	// Code that refreshes the river and mute button. Fish swims there instead of jumping to look cool.
	// Passes false if screen opens so the fish starts in place
	private void Refresh(bool swim)
	{
		bool muted = VolumeSettings.IsMuted(bus);
		river.ShowLevel(VolumeSettings.GetPercent(bus), muted, swim);
		muteButton.Text = muted ? "Unmute" : "Mute";
	}

	// Put some of the audio we have as an indicator of what the sound volume will sound like
	private void PlayPreview()
	{
		if (bus == VolumeSettings.Ambience) {
			AudioManager.Instance?.PlayAmbienceSFX(AudioManager.FrogCroak);
		} else if (bus != VolumeSettings.Music) {
			AudioManager.Instance?.PlaySFX(AudioManager.BobberSplash);
		}
	}
}
