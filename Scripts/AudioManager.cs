using Godot;
using System.Collections.Generic;

// Plays all of the game's sound effects and music. Sound effects go through the SFX bus and music through
// the Music bus (set up in default_bus_layout.tres), so each can have its own volume.
// The sounds are picked in the Inspector on Scenes/AudioManager.tscn, and the files go in Assets/Audio.
// Every slot starts empty and an empty slot just plays nothing, so the game works before any sounds are chosen.
// Each scene starts its own music by calling AudioManager.Instance.PlayMusic(...) in its _Ready.
// The music crossfades when the track changes, and pauses while the game is paused.
public partial class AudioManager : Node
{
	// Lets any script call AudioManager.Instance.PlaySFX(AudioManager.Catch)
	public static AudioManager Instance { get; private set; }

	// Sound effect names for PlaySFX, UI.
	public const string MenuHover = "menu_hover";
	public const string MenuClick = "menu_click";
	public const string GameStart = "game_start";
	public const string PauseOpen = "pause_open";
	public const string PauseClose = "pause_close";
	public const string PointsTick = "points_tick";

	//Gone Fishing Specific SFX
	public const string Cast = "cast";
	public const string CannotCast = "cannot_cast";
	public const string BobberSplash = "bobber_splash";
	public const string Nibble = "nibble";
	public const string Bite = "bite";
	public const string Catch = "catch";
	public const string CaughtFishJingle = "caught_fish_jingle";
	public const string NewFish = "new_fish";
	public const string FishEscape = "fish_escape";



	//Fish Ninja Specific SFX
	public const string Slice = "slice";
	public const string LifeLost = "life_lost";
	public const string GameOver = "game_over";




	// Every sound effect name, comma separated, for the Inspector. Clickable uses it with PropertyHint.EnumSuggestion
	// to show these names as a dropdown on its hover and click sounds, while still allowing the field to be left blank for no sound.
	public const string SfxNames = MenuHover + "," + MenuClick + "," + Cast + "," + CannotCast + "," + BobberSplash + ","
		+ Nibble + "," + Bite + "," + Catch + "," + CaughtFishJingle + "," + NewFish + "," + FishEscape + ","
		+ Slice + "," + LifeLost + "," + GameOver + ","
		+ GameStart + "," + PauseOpen + "," + PauseClose + "," + PointsTick;

	// Music track names for PlayMusic
	public const string MenuMusic = "menu";
	public const string GoneFishingMusic = "gone_fishing";
	public const string FishNinjaMusic = "fish_ninja";

	private const string SfxBus = "SFX";
	private const string MusicBus = "Music";
	private const string VolumeDbRangeHint = "-24,12,0.5";
	private const int InvalidBusIndex = -1;
	// How many copies of the same sound effect can play over each other, like several slices in a row
	private const int VoicesPerSound = 4;
	private const float DefaultVolumeDb = 0.0f;
	private const float SilentLinearVolume = 0f;
	private const float FullLinearVolume = 1f;
	private const float DefaultCrossfadeSeconds = 0.75f;
	private const float MinCooldownSeconds = 0f;
	private const float DefaultMusicCooldownMinSeconds = 10.0f;
	private const float DefaultMusicCooldownMaxSeconds = 25.0f;

	// Assigned in the Inspector. Leave a slot empty for no sound.
	[ExportGroup("Sound Effects")]
	[Export] private AudioStream menuHoverSound;
	[Export] private AudioStream menuClickSound;
	[Export] private AudioStream gameStartSound;
	[Export] private AudioStream pauseOpenSound;
	[Export] private AudioStream pauseCloseSound;
	[Export] private AudioStream pointsTickSound;
	[Export] private AudioStream castSound;
	[Export] private AudioStream cannotCastSound;
	[Export] private AudioStream bobberSplashSound;
	[Export] private AudioStream nibbleSound;
	[Export] private AudioStream biteSound;
	[Export] private AudioStream catchSound;
	[Export] private AudioStream caughtFishJingleSound;
	[Export] private AudioStream newFishSound;
	[Export] private AudioStream fishEscapeSound;
	[Export] private AudioStream sliceSound;
	[Export] private AudioStream lifeLostSound;
	[Export] private AudioStream gameOverSound;

	[ExportSubgroup("Volume Offsets (dB)")]
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float menuHoverVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float menuClickVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float gameStartVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pauseOpenVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pauseCloseVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pointsTickVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float castVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float cannotCastVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float bobberSplashVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float nibbleVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float biteVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float catchVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float caughtFishJingleVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float newFishVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float fishEscapeVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float sliceVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float lifeLostVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float gameOverVolumeDb = DefaultVolumeDb;

	// Leave Loop off in each music file's Import settings so Finished fires and triggers the cooldown
	[ExportGroup("Music")]
	[Export] private AudioStream menuTrack;
	[Export] private AudioStream goneFishingTrack;
	[Export] private AudioStream fishNinjaTrack;
	[Export] private float crossfadeSeconds = DefaultCrossfadeSeconds;
	[Export] private float musicCooldownMinSeconds = DefaultMusicCooldownMinSeconds;
	[Export] private float musicCooldownMaxSeconds = DefaultMusicCooldownMaxSeconds;

	private readonly Dictionary<string, AudioStreamPlayer> sfxPlayers = new Dictionary<string, AudioStreamPlayer>();
	private readonly Dictionary<string, AudioStream> musicTracks = new Dictionary<string, AudioStream>();
	// Two music players, so one track can fade out while the next one fades in
	private AudioStreamPlayer musicA;
	private AudioStreamPlayer musicB;
	private AudioStreamPlayer currentMusic;
	private string currentTrack = "";
	private Tween crossfade;
	private Tween musicCooldownTween;

	public override void _Ready()
	{
		if (Instance != null) {
			QueueFree();
			return;
		}
		Instance = this;

		if (AudioServer.GetBusIndex(SfxBus) == InvalidBusIndex || AudioServer.GetBusIndex(MusicBus) == InvalidBusIndex) {
			GD.PushWarning("AudioManager: the SFX and Music buses are missing from default_bus_layout.tres, so everything plays on Master");
		}

		AddSfx(MenuHover, menuHoverSound, menuHoverVolumeDb);
		AddSfx(MenuClick, menuClickSound, menuClickVolumeDb);
		AddSfx(GameStart, gameStartSound, gameStartVolumeDb);
		AddSfx(PauseOpen, pauseOpenSound, pauseOpenVolumeDb);
		AddSfx(PauseClose, pauseCloseSound, pauseCloseVolumeDb);
		AddSfx(PointsTick, pointsTickSound, pointsTickVolumeDb);
		AddSfx(Cast, castSound, castVolumeDb);
		AddSfx(CannotCast, cannotCastSound, cannotCastVolumeDb);
		AddSfx(BobberSplash, bobberSplashSound, bobberSplashVolumeDb);
		AddSfx(Nibble, nibbleSound, nibbleVolumeDb);
		AddSfx(Bite, biteSound, biteVolumeDb);
		AddSfx(Catch, catchSound, catchVolumeDb);
		AddSfx(CaughtFishJingle, caughtFishJingleSound, caughtFishJingleVolumeDb);
		AddSfx(NewFish, newFishSound, newFishVolumeDb);
		AddSfx(FishEscape, fishEscapeSound, fishEscapeVolumeDb);
		AddSfx(Slice, sliceSound, sliceVolumeDb);
		AddSfx(LifeLost, lifeLostSound, lifeLostVolumeDb);
		AddSfx(GameOver, gameOverSound, gameOverVolumeDb);

		musicTracks[MenuMusic] = menuTrack;
		musicTracks[GoneFishingMusic] = goneFishingTrack;
		musicTracks[FishNinjaMusic] = fishNinjaTrack;
		musicA = AddMusicPlayer("MusicA");
		musicB = AddMusicPlayer("MusicB");
		currentMusic = musicA;
	}

	// Plays one of the sound effect names above. Does nothing if that sound hasn't been picked yet.
	public void PlaySFX(string name)
	{
		if (string.IsNullOrEmpty(name)) {
			return;
		}
		if (!sfxPlayers.TryGetValue(name, out AudioStreamPlayer player)) {
			GD.PushError($"AudioManager: there's no sound effect called '{name}'");
			return;
		}
		if (player.Stream != null) {
			player.Play();
		}
	}

	// Crossfades from the current music to one of the track names above. Call it from a scene's _Ready.
	// Asking for the track that's already playing keeps it going, and an empty slot just fades the music out.
	public void PlayMusic(string track)
	{
		if (!musicTracks.TryGetValue(track, out AudioStream stream)) {
			GD.PushError($"AudioManager: there's no music track called '{track}'");
			return;
		}
		if (track == currentTrack) {
			return;
		}
		currentTrack = track;

		AudioStreamPlayer fadingOut = currentMusic;
		currentMusic = currentMusic == musicA ? musicB : musicA;

		musicCooldownTween?.Kill();
		crossfade?.Kill();
		// Stop makes the fade wait along with the music while the game is paused
		crossfade = CreateTween().SetParallel().SetPauseMode(Tween.TweenPauseMode.Stop);
		crossfade.TweenProperty(fadingOut, "volume_linear", SilentLinearVolume, crossfadeSeconds);
		if (stream != null) {
			currentMusic.Stream = stream;
			currentMusic.VolumeLinear = SilentLinearVolume;
			currentMusic.Play();
			crossfade.TweenProperty(currentMusic, "volume_linear", FullLinearVolume, crossfadeSeconds);
		}
		crossfade.Chain().TweenCallback(Callable.From(fadingOut.Stop));
	}

	private void AddSfx(string name, AudioStream stream, float volumeDb = DefaultVolumeDb)
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = name,
			Stream = stream,
			Bus = SfxBus,
			VolumeDb = volumeDb,
			MaxPolyphony = VoicesPerSound,
		};
		AddChild(player);
		sfxPlayers[name] = player;
	}

	private AudioStreamPlayer AddMusicPlayer(string name)
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = name,
			Bus = MusicBus,
			// This manager keeps running while paused so menu sounds still play, but the music pauses
			ProcessMode = ProcessModeEnum.Pausable,
		};
		// Waits a random cooldown before replaying the track
		player.Finished += () => {
			if (player == currentMusic && player.Stream != null) {
				musicCooldownTween?.Kill();
				float minDelay = Mathf.Max(MinCooldownSeconds, musicCooldownMinSeconds);
				float maxDelay = Mathf.Max(minDelay, musicCooldownMaxSeconds);
				float delay = (float)GD.RandRange(minDelay, maxDelay);
				musicCooldownTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Stop);
				musicCooldownTween.TweenInterval(delay);
				musicCooldownTween.TweenCallback(Callable.From(() => {
					if (player == currentMusic && player.Stream != null) {
						player.Play();
					}
				}));
			}
		};
		AddChild(player);
		return player;
	}
}
