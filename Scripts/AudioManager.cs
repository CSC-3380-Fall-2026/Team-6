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
	public const string Calibrating = "calibrating";
	public const string CalibrationComplete = "calibration_complete";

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
	public const string LevelUp = "level_up";



	//Flying Fish Specific SFX
	public const string CuttingNoise = "cutting_noise";
	public const string ComboBubble = "combo_bubble";
	public const string ComboLost = "combo_lost";
	public const string RampUp = "ramp_up";
	public const string LifeLost = "life_lost";
	public const string GameOver = "game_over";




	// Every sound effect name, comma separated, for the Inspector. Clickable uses it with PropertyHint.EnumSuggestion
	// to show these names as a dropdown on its hover and click sounds, while still allowing the field to be left blank for no sound.
	public const string SfxNames = MenuHover + "," + MenuClick + "," + Cast + "," + CannotCast + "," + BobberSplash + ","
		+ Nibble + "," + Bite + "," + Catch + "," + CaughtFishJingle + "," + NewFish + "," + FishEscape + "," + LevelUp + ","
		+ CuttingNoise + "," + ComboBubble + "," + ComboLost + "," + RampUp + "," + LifeLost + "," + GameOver + ","
		+ GameStart + "," + PauseOpen + "," + PauseClose + "," + PointsTick + "," + Calibrating + "," + CalibrationComplete;

	// Music track names for PlayMusic
	public const string MenuMusic = "menu";
	public const string GoneFishingMusic = "gone_fishing";
	public const string FlyingFishMusic = "flying_fish";

	// Ambience track and one-shot names
	public const string PondAmbience = "pond_ambience";
	public const string OceanAmbience = "ocean_ambience";
	public const string FrogCroak = "frog_croak";
	public const string Seagull = "seagull";

	private const string SfxBus = "SFX";
	private const string MusicBus = "Music";
	private const string AmbienceBus = "Ambience";
	private const string VolumeDbRangeHint = "-24,12,0.5";
	private const string PitchRangeHint = "0.5,2.0,0.01";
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
	private const float DefaultFlyingFishCooldownMinSeconds = 5.0f;
	private const float DefaultFlyingFishCooldownMaxSeconds = 12.0f;
	private const float MinFadeSeconds = 0f;
	private const float DefaultAmbienceFadeSeconds = 1.5f;
	private const float DefaultSeagullMinIntervalSeconds = 6.0f;
	private const float DefaultSeagullMaxIntervalSeconds = 15.0f;
	private const float MinSeagullIntervalSeconds = 0.1f;
	private const float DefaultMissedSplashMinPitch = 0.9f;
	private const float DefaultMissedSplashMaxPitch = 1.15f;
	private const float MinPitchScale = 0.01f;

	// Assigned in the Inspector. Leave a slot empty for no sound.
	[ExportGroup("Sound Effects")]
	[Export] private AudioStream menuHoverSound;
	[Export] private AudioStream menuClickSound;
	[Export] private AudioStream gameStartSound;
	[Export] private AudioStream pauseOpenSound;
	[Export] private AudioStream pauseCloseSound;
	[Export] private AudioStream pointsTickSound;
	[Export] private AudioStream calibratingSound;
	[Export] private AudioStream calibrationCompleteSound;
	[Export] private AudioStream castSound;
	[Export] private AudioStream cannotCastSound;
	[Export] private AudioStream bobberSplashSound;
	[Export] private AudioStream nibbleSound;
	[Export] private AudioStream biteSound;
	[Export] private AudioStream catchSound;
	[Export] private AudioStream caughtFishJingleSound;
	[Export] private AudioStream newFishSound;
	[Export] private AudioStream fishEscapeSound;
	[Export] private AudioStream levelUpSound;
	[Export] private AudioStream cuttingNoiseSound;
	[Export] private AudioStream comboBubbleSound;
	[Export] private AudioStream comboLostSound;
	[Export] private AudioStream rampUpSound;
	// Assign Bad Cut.wav here
	[Export] private AudioStream lifeLostSound;
	[Export] private AudioStream gameOverSound;
	// Assign Water Splash 1 - Retro.wav and Water Splash 2 - Retro.wav here for Flying Fish missed fish
	[Export] private AudioStream missedFishSplash1Sound;
	[Export] private AudioStream missedFishSplash2Sound;

	[ExportSubgroup("Volume Offsets (dB)")]
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float menuHoverVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float menuClickVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float gameStartVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pauseOpenVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pauseCloseVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pointsTickVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float calibratingVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float calibrationCompleteVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float castVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float cannotCastVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float bobberSplashVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float nibbleVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float biteVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float catchVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float caughtFishJingleVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float newFishVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float fishEscapeVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float levelUpVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float cuttingNoiseVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float comboBubbleVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float comboLostVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float rampUpVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float lifeLostVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float gameOverVolumeDb = DefaultVolumeDb;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float missedFishSplashVolumeDb = DefaultVolumeDb;

	[ExportSubgroup("Missed Splash Pitch Randomization")]
	[Export(PropertyHint.Range, PitchRangeHint)] private float missedFishSplashMinPitch = DefaultMissedSplashMinPitch;
	[Export(PropertyHint.Range, PitchRangeHint)] private float missedFishSplashMaxPitch = DefaultMissedSplashMaxPitch;

	// Leave Loop off in each music file's Import settings so Finished fires and triggers the cooldown

	// Music Attribution (educational / non-commercial coursework):
	// Artist: River Master — Album: The Angler's Dream
	// - Main Menu: "24 Professional Angler"
	// - Gone Fishing: "11 Exploring Upstream"
	// - Flying Fish: "22 Chasing The Big One", "23 Giant Golden Trevally Battle"
	[ExportGroup("Music")]
	[Export] private AudioStream menuTrack;
	[Export] private AudioStream goneFishingTrack;
	[Export] private AudioStream flyingFishTrack1;
	[Export] private AudioStream flyingFishTrack2;
	[Export] private float crossfadeSeconds = DefaultCrossfadeSeconds;
	[Export] private float musicCooldownMinSeconds = DefaultMusicCooldownMinSeconds;
	[Export] private float musicCooldownMaxSeconds = DefaultMusicCooldownMaxSeconds;
	[Export] private float flyingFishCooldownMinSeconds = DefaultFlyingFishCooldownMinSeconds;
	[Export] private float flyingFishCooldownMaxSeconds = DefaultFlyingFishCooldownMaxSeconds;

	[ExportGroup("Ambience")]
	[Export] private AudioStream pondAmbienceTrack;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float pondAmbienceVolumeDb = DefaultVolumeDb;
	[Export] private AudioStream oceanAmbienceTrack;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float oceanAmbienceVolumeDb = DefaultVolumeDb;
	[Export] private AudioStream frogCroakSound;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float frogCroakVolumeDb = DefaultVolumeDb;
	[Export] private AudioStream seagullSound;
	[Export(PropertyHint.Range, VolumeDbRangeHint)] private float seagullVolumeDb = DefaultVolumeDb;
	[Export] private float seagullMinIntervalSeconds = DefaultSeagullMinIntervalSeconds;
	[Export] private float seagullMaxIntervalSeconds = DefaultSeagullMaxIntervalSeconds;
	[Export] private float ambienceFadeSeconds = DefaultAmbienceFadeSeconds;

	private readonly Dictionary<string, AudioStreamPlayer> sfxPlayers = new Dictionary<string, AudioStreamPlayer>();
	private readonly Dictionary<string, AudioStream> musicTracks = new Dictionary<string, AudioStream>();
	private readonly Dictionary<string, AudioStream> ambienceTracks = new Dictionary<string, AudioStream>();
	private readonly Dictionary<string, float> ambienceTrackVolumesDb = new Dictionary<string, float>();
	private readonly Dictionary<string, AudioStreamPlayer> ambienceSfxPlayers = new Dictionary<string, AudioStreamPlayer>();
	private readonly List<AudioStreamPlayer> missedSplashPlayers = new List<AudioStreamPlayer>();
	// Two music players, so one track can fade out while the next one fades in
	private AudioStreamPlayer musicA;
	private AudioStreamPlayer musicB;
	private AudioStreamPlayer currentMusic;
	private AudioStreamPlayer ambiencePlayer;
	private AudioStreamPlayer oceanAmbiencePlayer;
	private Timer seagullTimer;
	private string currentTrack = "";
	private string gapAmbienceTrack = "";
	private bool gapAmbienceActive;
	private bool oceanAmbienceActive;
	private bool seagullTimerActive;
	private int flyingFishTrackIndex;
	private int nextMissedSplashPlayerIndex;
	private Tween crossfade;
	private Tween musicCooldownTween;
	private Tween ambienceFadeTween;
	private Tween oceanAmbienceFadeTween;
	private bool continuousPondAmbienceActive;

	public override void _Ready()
	{
		if (Instance != null) {
			QueueFree();
			return;
		}
		Instance = this;

		if (AudioServer.GetBusIndex(SfxBus) == InvalidBusIndex
			|| AudioServer.GetBusIndex(MusicBus) == InvalidBusIndex
			|| AudioServer.GetBusIndex(AmbienceBus) == InvalidBusIndex) {
			GD.PushWarning("AudioManager: the SFX, Music or Ambience bus is missing from default_bus_layout.tres, so missing buses play on Master");
		}

		AddSfx(MenuHover, menuHoverSound, menuHoverVolumeDb);
		AddSfx(MenuClick, menuClickSound, menuClickVolumeDb);
		AddSfx(GameStart, gameStartSound, gameStartVolumeDb);
		AddSfx(PauseOpen, pauseOpenSound, pauseOpenVolumeDb);
		AddSfx(PauseClose, pauseCloseSound, pauseCloseVolumeDb);
		AddSfx(PointsTick, pointsTickSound, pointsTickVolumeDb);
		AddSfx(Calibrating, calibratingSound, calibratingVolumeDb);
		AddSfx(CalibrationComplete, calibrationCompleteSound, calibrationCompleteVolumeDb);
		AddSfx(Cast, castSound, castVolumeDb);
		AddSfx(CannotCast, cannotCastSound, cannotCastVolumeDb);
		AddSfx(BobberSplash, bobberSplashSound, bobberSplashVolumeDb);
		AddSfx(Nibble, nibbleSound, nibbleVolumeDb);
		AddSfx(Bite, biteSound, biteVolumeDb);
		AddSfx(Catch, catchSound, catchVolumeDb);
		AddSfx(CaughtFishJingle, caughtFishJingleSound, caughtFishJingleVolumeDb);
		AddSfx(NewFish, newFishSound, newFishVolumeDb);
		AddSfx(FishEscape, fishEscapeSound, fishEscapeVolumeDb);
		AddSfx(LevelUp, levelUpSound, levelUpVolumeDb, ProcessModeEnum.Always);
		AddSfx(CuttingNoise, cuttingNoiseSound, cuttingNoiseVolumeDb);
		AddSfx(ComboBubble, comboBubbleSound, comboBubbleVolumeDb);
		AddSfx(ComboLost, comboLostSound, comboLostVolumeDb);
		AddSfx(RampUp, rampUpSound, rampUpVolumeDb);
		AddSfx(LifeLost, lifeLostSound, lifeLostVolumeDb);
		AddSfx(GameOver, gameOverSound, gameOverVolumeDb);
		InitMissedSplashPlayers();

		musicTracks[MenuMusic] = menuTrack;
		musicTracks[GoneFishingMusic] = goneFishingTrack;
		musicA = AddMusicPlayer("MusicA");
		musicB = AddMusicPlayer("MusicB");
		currentMusic = musicA;

		ambienceTracks[PondAmbience] = pondAmbienceTrack;
		ambienceTrackVolumesDb[PondAmbience] = pondAmbienceVolumeDb;
		ambiencePlayer = AddAmbiencePlayer("AmbiencePlayer");
		oceanAmbiencePlayer = AddOceanAmbiencePlayer();
		AddAmbienceSfx(FrogCroak, frogCroakSound, frogCroakVolumeDb);
		AddAmbienceSfx(Seagull, seagullSound, seagullVolumeDb);
		seagullTimer = new Timer {
			Name = "SeagullTimer",
			OneShot = true,
			ProcessMode = ProcessModeEnum.Pausable,
		};
		seagullTimer.Timeout += OnSeagullTimerTimeout;
		AddChild(seagullTimer);

		// The player's saved volumes from the settings screen
		VolumeSettings.ApplySaved();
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

	// Plays an ambient one-shot sound effect routed through the Ambience bus.
	public void PlayAmbienceSFX(string name)
	{
		if (string.IsNullOrEmpty(name)) {
			return;
		}
		if (!ambienceSfxPlayers.TryGetValue(name, out AudioStreamPlayer player)) {
			GD.PushError($"AudioManager: there's no ambience sound effect called '{name}'");
			return;
		}
		if (player.Stream != null) {
			player.Play();
		}
	}

	// Sets the ambience track to fade in during music cooldown gaps for the current scene.
	public void SetGapAmbience(string track)
	{
		if (string.IsNullOrEmpty(track)) {
			ClearGapAmbience();
			return;
		}
		if (!ambienceTracks.ContainsKey(track)) {
			GD.PushError($"AudioManager: there's no ambience track called '{track}'");
			return;
		}
		gapAmbienceTrack = track;
	}

	// Clears the gap ambience track and fades out any active gap ambience.
	public void ClearGapAmbience()
	{
		gapAmbienceTrack = "";
		FadeOutGapAmbience();
	}

	// Plays a 50/50 random pick between missedFishSplash1Sound and missedFishSplash2Sound with inspector-configured pitch randomization.
	public void PlayMissedFishSplash()
	{
		AudioStream chosenStream = PickMissedSplashStream();
		if (chosenStream == null || missedSplashPlayers.Count == 0) {
			return;
		}

		float minPitch = Mathf.Max(MinPitchScale, Mathf.Min(missedFishSplashMinPitch, missedFishSplashMaxPitch));
		float maxPitch = Mathf.Max(minPitch, Mathf.Max(missedFishSplashMinPitch, missedFishSplashMaxPitch));
		float pitch = (float)GD.RandRange(minPitch, maxPitch);

		AudioStreamPlayer player = missedSplashPlayers[nextMissedSplashPlayerIndex];
		nextMissedSplashPlayerIndex = (nextMissedSplashPlayerIndex + 1) % missedSplashPlayers.Count;
		player.Stream = chosenStream;
		player.PitchScale = pitch;
		player.VolumeDb = missedFishSplashVolumeDb;
		player.Play();
	}

	// Starts Flying Fish's alternating music, continuous ocean ambience loop, and intermittent seagull timer.
	public void StartFlyingFishAudio()
	{
		PlayMusic(FlyingFishMusic);
		StartOceanAmbience();
		StartSeagullTimer();
	}

	// Cleanly stops Flying Fish's music cooldown, ocean loop, and seagull timer when leaving the scene.
	public void StopFlyingFishAudio()
	{
		if (currentTrack == FlyingFishMusic) {
			currentTrack = "";
		}
		musicCooldownTween?.Kill();
		oceanAmbienceActive = false;
		oceanAmbienceFadeTween?.Kill();
		oceanAmbiencePlayer?.Stop();
		seagullTimerActive = false;
		seagullTimer?.Stop();
		if (ambienceSfxPlayers.TryGetValue(Seagull, out AudioStreamPlayer seagullPlayer)) {
			seagullPlayer.Stop();
		}
	}

	// Starts continuous Pond ambience on the Ambience bus with a smooth fade-in.
	public void StartPondAmbience()
	{
		if (!ambienceTracks.TryGetValue(PondAmbience, out AudioStream stream) || stream == null) {
			return;
		}
		continuousPondAmbienceActive = true;
		float volumeDb = ambienceTrackVolumesDb.TryGetValue(PondAmbience, out float configuredDb)
			? configuredDb
			: DefaultVolumeDb;
		FadeInAmbiencePlayer(ambiencePlayer, stream, volumeDb, ref ambienceFadeTween);
	}

	// Smoothly fades out continuous Pond ambience.
	public void StopPondAmbience()
	{
		continuousPondAmbienceActive = false;
		if (!gapAmbienceActive) {
			FadeOutAmbiencePlayer(ambiencePlayer, ref ambienceFadeTween);
		}
	}

	// Starts continuous Ocean ambience on the Ambience bus with a smooth fade-in.
	public void StartOceanAmbience()
	{
		oceanAmbienceActive = true;
		if (oceanAmbiencePlayer == null) {
			return;
		}
		FadeInAmbiencePlayer(oceanAmbiencePlayer, oceanAmbienceTrack, oceanAmbienceVolumeDb, ref oceanAmbienceFadeTween);
	}

	// Smoothly fades out continuous Ocean ambience.
	public void StopOceanAmbience()
	{
		oceanAmbienceActive = false;
		FadeOutAmbiencePlayer(oceanAmbiencePlayer, ref oceanAmbienceFadeTween);
	}

	// Fades out any currently playing music and cancels active music cooldown timers.
	public void StopMusic()
	{
		musicCooldownTween?.Kill();
		if (string.IsNullOrEmpty(currentTrack) && (currentMusic == null || !currentMusic.Playing)) {
			return;
		}
		currentTrack = "";
		CrossfadeToStream(null);
	}

	// Crossfades from the current music to one of the track names above. Call it from a scene's _Ready.
	// Asking for the track that's already playing keeps it going, and an empty slot just fades the music out.
	public void PlayMusic(string track)
	{
		if (track == FlyingFishMusic) {
			if (currentTrack == FlyingFishMusic) {
				return;
			}
			currentTrack = FlyingFishMusic;
			CrossfadeToStream(PickInitialFlyingFishTrack());
			return;
		}

		if (!musicTracks.TryGetValue(track, out AudioStream stream)) {
			GD.PushError($"AudioManager: there's no music track called '{track}'");
			return;
		}
		if (track == currentTrack) {
			return;
		}
		currentTrack = track;
		CrossfadeToStream(stream);
	}

	private void CrossfadeToStream(AudioStream stream)
	{
		AudioStreamPlayer fadingOut = currentMusic;
		currentMusic = currentMusic == musicA ? musicB : musicA;

		musicCooldownTween?.Kill();
		FadeOutGapAmbience();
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

	private void AddSfx(
		string name,
		AudioStream stream,
		float volumeDb = DefaultVolumeDb,
		ProcessModeEnum processMode = ProcessModeEnum.Inherit)
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = name,
			Stream = stream,
			Bus = SfxBus,
			VolumeDb = volumeDb,
			MaxPolyphony = VoicesPerSound,
			ProcessMode = processMode,
		};
		AddChild(player);
		sfxPlayers[name] = player;
	}

	private void InitMissedSplashPlayers()
	{
		for (int i = 0; i < VoicesPerSound; i++) {
			AudioStreamPlayer player = new AudioStreamPlayer {
				Name = $"MissedFishSplash{i}",
				Bus = SfxBus,
				VolumeDb = missedFishSplashVolumeDb,
			};
			AddChild(player);
			missedSplashPlayers.Add(player);
		}
	}

	private AudioStream PickMissedSplashStream()
	{
		if (missedFishSplash1Sound != null && missedFishSplash2Sound != null) {
			return GD.Randf() < 0.5f ? missedFishSplash1Sound : missedFishSplash2Sound;
		}
		return missedFishSplash1Sound ?? missedFishSplash2Sound;
	}

	private AudioStream PickInitialFlyingFishTrack()
	{
		if (flyingFishTrack1 != null && flyingFishTrack2 != null) {
			flyingFishTrackIndex = GD.Randf() < 0.5f ? 0 : 1;
			return GetFlyingFishTrack(flyingFishTrackIndex);
		}
		flyingFishTrackIndex = flyingFishTrack1 != null ? 0 : 1;
		return GetFlyingFishTrack(flyingFishTrackIndex);
	}

	private AudioStream GetFlyingFishTrack(int index)
	{
		return index == 0 ? flyingFishTrack1 : flyingFishTrack2;
	}

	private AudioStreamPlayer AddMusicPlayer(string name)
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = name,
			Bus = MusicBus,
			// This manager keeps running while paused so menu sounds still play, but the music pauses
			ProcessMode = ProcessModeEnum.Pausable,
		};
		// Waits a random cooldown before replaying or alternating tracks
		player.Finished += () => {
			if (player != currentMusic || player.Stream == null) {
				return;
			}
			if (currentTrack == FlyingFishMusic) {
				StartFlyingFishMusicCooldown(player);
				return;
			}

			FadeInGapAmbience();
			StartMusicCooldown(player, musicCooldownMinSeconds, musicCooldownMaxSeconds, () => {
				FadeOutGapAmbience();
				player.Play();
			});
		};
		AddChild(player);
		return player;
	}

	private void StartFlyingFishMusicCooldown(AudioStreamPlayer player)
	{
		StartMusicCooldown(player, flyingFishCooldownMinSeconds, flyingFishCooldownMaxSeconds, () => {
			if (currentTrack != FlyingFishMusic) {
				return;
			}
			int nextIndex = 1 - flyingFishTrackIndex;
			AudioStream nextStream = GetFlyingFishTrack(nextIndex);
			if (nextStream != null) {
				flyingFishTrackIndex = nextIndex;
				player.Stream = nextStream;
			}
			if (player.Stream != null) {
				player.VolumeLinear = FullLinearVolume;
				player.Play();
			}
		});
	}

	private void StartMusicCooldown(
		AudioStreamPlayer player,
		float configuredMin,
		float configuredMax,
		System.Action onCooldownFinished)
	{
		musicCooldownTween?.Kill();
		float minDelay = Mathf.Max(MinCooldownSeconds, configuredMin);
		float maxDelay = Mathf.Max(minDelay, configuredMax);
		float delay = (float)GD.RandRange(minDelay, maxDelay);
		musicCooldownTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Stop);
		musicCooldownTween.TweenInterval(delay);
		musicCooldownTween.TweenCallback(Callable.From(() => {
			if (player == currentMusic && player.Stream != null) {
				onCooldownFinished();
			}
		}));
	}

	private AudioStreamPlayer AddOceanAmbiencePlayer()
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = "OceanAmbiencePlayer",
			Stream = oceanAmbienceTrack,
			Bus = AmbienceBus,
			VolumeDb = oceanAmbienceVolumeDb,
			ProcessMode = ProcessModeEnum.Pausable,
		};
		player.Finished += () => {
			if (oceanAmbienceActive && player.Stream != null) {
				player.Play();
			}
		};
		AddChild(player);
		return player;
	}

	private void StartSeagullTimer()
	{
		seagullTimerActive = true;
		ScheduleNextSeagull();
	}

	private void ScheduleNextSeagull()
	{
		if (!seagullTimerActive || seagullTimer == null) {
			return;
		}
		if (!ambienceSfxPlayers.TryGetValue(Seagull, out AudioStreamPlayer player) || player.Stream == null) {
			return;
		}
		float minInterval = Mathf.Max(MinSeagullIntervalSeconds, seagullMinIntervalSeconds);
		float maxInterval = Mathf.Max(minInterval, seagullMaxIntervalSeconds);
		seagullTimer.Start(GD.RandRange(minInterval, maxInterval));
	}

	private void OnSeagullTimerTimeout()
	{
		if (!seagullTimerActive) {
			return;
		}
		PlayAmbienceSFX(Seagull);
		ScheduleNextSeagull();
	}

	//All this is just so our ambience mixes in well with the music without playing over it.
	private AudioStreamPlayer AddAmbiencePlayer(string name)
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = name,
			Bus = AmbienceBus,
			ProcessMode = ProcessModeEnum.Pausable,
		};
		player.Finished += () => {
			if ((gapAmbienceActive || continuousPondAmbienceActive) && player.Stream != null) {
				player.Play();
			}
		};
		AddChild(player);
		return player;
	}

	private void AddAmbienceSfx(string name, AudioStream stream, float volumeDb = DefaultVolumeDb)
	{
		AudioStreamPlayer player = new AudioStreamPlayer {
			Name = name,
			Stream = stream,
			Bus = AmbienceBus,
			VolumeDb = volumeDb,
			MaxPolyphony = VoicesPerSound,
			ProcessMode = ProcessModeEnum.Pausable,
		};
		AddChild(player);
		ambienceSfxPlayers[name] = player;
	}

	
	private void FadeInGapAmbience()
	{
		if (ambiencePlayer == null || string.IsNullOrEmpty(gapAmbienceTrack)) {
			return;
		}
		if (!ambienceTracks.TryGetValue(gapAmbienceTrack, out AudioStream stream) || stream == null) {
			return;
		}

		gapAmbienceActive = true;
		float targetVolumeDb = ambienceTrackVolumesDb.TryGetValue(gapAmbienceTrack, out float volumeDb)
			? volumeDb
			: DefaultVolumeDb;
		FadeInAmbiencePlayer(ambiencePlayer, stream, targetVolumeDb, ref ambienceFadeTween);
	}

	private void FadeOutGapAmbience()
	{
		gapAmbienceActive = false;
		if (continuousPondAmbienceActive) {
			return;
		}
		FadeOutAmbiencePlayer(ambiencePlayer, ref ambienceFadeTween);
	}

	private void FadeInAmbiencePlayer(
		AudioStreamPlayer player,
		AudioStream stream,
		float volumeDb,
		ref Tween fadeTween)
	{
		if (player == null || stream == null) {
			return;
		}

		fadeTween?.Kill();
		float targetLinearVolume = Mathf.DbToLinear(volumeDb);
		player.Stream = stream;

		if (ambienceFadeSeconds <= MinFadeSeconds) {
			player.VolumeLinear = targetLinearVolume;
			if (!player.Playing) {
				player.Play();
			}
			return;
		}

		if (!player.Playing) {
			player.VolumeLinear = SilentLinearVolume;
			player.Play();
		}
		fadeTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Stop);
		fadeTween.TweenProperty(player, "volume_linear", targetLinearVolume, ambienceFadeSeconds);
	}

	private void FadeOutAmbiencePlayer(AudioStreamPlayer player, ref Tween fadeTween)
	{
		fadeTween?.Kill();

		if (player == null || !player.Playing) {
			return;
		}

		if (ambienceFadeSeconds <= MinFadeSeconds) {
			player.Stop();
			player.VolumeLinear = SilentLinearVolume;
			return;
		}

		fadeTween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Stop);
		fadeTween.TweenProperty(player, "volume_linear", SilentLinearVolume, ambienceFadeSeconds);
		fadeTween.TweenCallback(Callable.From(() => {
			player.Stop();
		}));
	}
}
