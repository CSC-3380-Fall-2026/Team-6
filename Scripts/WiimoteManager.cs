using Godot;
using HidSharp;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Vector2 = Godot.Vector2;

public partial class WiimoteManager : Node2D
{
	// =========================================================================
	// HID Device & Protocol Constants
	// =========================================================================
	// Even though the Wii Remote connects over Bluetooth, Windows treats it like
	// a standard HID (Human Interface Device) — the same category as a USB mouse
	// or keyboard. HidSharp lets us talk to it by reading and writing raw byte
	// arrays ("reports") over that Bluetooth HID pipe.

	// Every hardware maker gets a unique Vendor ID. Nintendo's is 0x057E.
	// Our code scans Windows for any connected HID device broadcasting this ID.
	private const int NintendoVendorId = 0x057E;

	// Product IDs tell us which specific Nintendo device we found:
	// 0x0306 is the original Wii Remote (RVL-CNT-01).
	// 0x0330 is the newer Wii Remote Plus with MotionPlus built in (RVL-CNT-01-TR).
	private const int WiimoteProductIdStandard = 0x0306;
	private const int WiimoteProductIdPlus = 0x0330;

	// Every message ("report") sent to or from the Wii Remote fits in a 22-byte packet.
	// Byte 0 is always the Report ID (which tells us what kind of message it is),
	// and Bytes 1 & 2 always hold the core button states on incoming packets.
	private const int InputBufferSize = 22;
	private const int OutputReportSize = 22;
	private const int ReportIdIndex = 0;
	private const int ButtonByte1Index = 1;
	private const int ButtonByte2Index = 2;
	private const int MinCoreButtonReportSize = 3;
	private const int RegisterDataStartIndex = 6;

	// Report 0x11 controls the 4 blue player LEDs on the bottom of the remote.
	// Without sending this, all 4 LEDs just keep blinking after Bluetooth pairing!
	// The upper 4 bits map to LEDs 1-4 (0x10 = Player 1 LED on, 0x00 = all off).
	private const byte LedReport = 0x11;
	private const byte LedPlayer1Mask = 0x10;
	private const byte LedLowPowerMask = 0x80; // LED 4 solid while sleeping in KB/M mode
	private const byte LedAllOffMask = 0x00;

	// Report 0x12 tells the Wii Remote what kind of data to send us.
	// Common modes:
	//   0x30 = Core buttons only
	//   0x31 = Core buttons + accelerometer
	//   0x33 = Core buttons + accelerometer + 12-byte Extended IR camera data
	//   0x37 = Full-power mode (buttons + accel + IR + expansion port)
	// Setting the continuous flag (0x04) makes it stream updates ~100 times/sec
	// instead of only sending a packet when a button changes.
	private const byte ChangeOperatingMode = 0x12;
	private const byte NonContinuousReporting = 0x00;
	private const byte ContinuousReporting = 0x04;
	private const byte LowPowerWiimoteMode = 0x30;
	private const byte IrWiimoteMode = 0x33;

	// Reports 0x13 and 0x1A turn power to the front IR camera's pixel clock and
	// sensor logic on (0x04) or off (0x00). If these aren't on, the camera is blind.
	private const byte IrEnableRegister1 = 0x13;
	private const byte IrEnableRegister2 = 0x1A;
	private const byte IrEnableFlag = 0x04;
	private const byte IrDisableFlag = 0x00;

	// Report 0x16 writes directly into the Wii Remote's internal memory/registers.
	// The IR camera chip (a PixArt sensor) lives at memory address 0x04B000xx.
	// Sending 0x04 in the address-space byte targets those control registers,
	// followed by the address bytes 0xB0, 0x00, and the specific register offset.
	private const byte WriteMemoryReport = 0x16;
	private const byte ControlRegisterFlag = 0x04;
	private const byte MemoryAddressPart1 = 0xB0;
	private const byte MemoryAddressPart2 = 0x00;

	private const byte IrRegisterSensitivity1 = 0x00; // 0x04B00000: sensitivity block 1
	private const byte IrRegisterSensitivity2 = 0x1A; // 0x04B0001A: sensitivity block 2
	private const byte IrRegisterControl = 0x30;      // 0x04B00030: config lock/enable
	private const byte IrRegisterModeBlock = 0x33;    // 0x04B00033: IR data format (1=Basic, 3=Extended, 5=Full)

	private const byte IrConfigBeginValue = 0x01;
	private const byte IrCameraEnableValue = 0x08;
	private const byte IrExtendedModeValue = 0x03;

	// Windows Bluetooth HID does not close the handle or throw IOException when a
	// remote powers off.
	//This is the value we use to check for silence from the wiimote.
	// (continuous 0x33 reports normally arrive every ~10ms).
	private const int PacketTimeoutMs = 1500;
	// Prevents duplicate re-initialization calls when multiple 0x30 boot packets
	// arrive together as the remote wakes up.
	private const long ReinitCooldownMs = 1500;

	// The IR camera chip needs a short pause after each Bluetooth write to process
	// the command before receiving the next one; 50ms keeps setup reliable.
	private const int InitStepDelayMs = 50;

	// Standard Wii Level 3 IR sensitivity tuning values (documented by WiiBrew go check it out if you're curious).
	// These tell the PixArt sensor how bright/large an infrared LED from the
	// sensor bar needs to be before it counts as a tracked dot, filtering out noise.
	private static readonly byte[] IrSensitivityBlock1 = { 0x02, 0x00, 0x00, 0x71, 0x01, 0x00, 0xAA, 0x00, 0x64 };
	private static readonly byte[] IrSensitivityBlock2 = { 0x63, 0x03 };
	private static readonly byte[] IrConfigBeginData = { IrConfigBeginValue };
	private static readonly byte[] IrExtendedModeData = { IrExtendedModeValue };
	private static readonly byte[] IrCameraEnableData = { IrCameraEnableValue };

	// =========================================================================
	// IR & Core Button Parsing Constants
	// =========================================================================
	// In Mode 0x33 (Extended IR), the camera tracks up to 4 bright IR blobs
	// (3 bytes each, starting at byte 6). Tracking all 4 lets us keep locking onto
	// the two sensor bar LEDs even when stray lamps/reflections appear, and fall
	// back cleanly when one LED leaves the edge of the camera view.
	private const int MaxIrBlobs = 4;
	private const int IrStartByteIndex = 6;
	private const int IrBlobByteStride = 3;
	private const int BlobXOffset = 0;
	private const int BlobYOffset = 1;
	private const int BlobSharedOffset = 2;

	private const byte IrEmptyByte = 0xFF;
	private const byte IrXAxisBitmask = 0x30;
	private const byte IrYAxisBitmask = 0xC0;
	private const int IrXAxisShift = 4;
	private const int IrYAxisShift = 2;
	private const float MidpointDivisor = 2.0f;

	// Valid sensor-bar dot separation bounds in 1024x768 camera coordinates, plus
	// tie-breaking weight favoring wider horizontal spacing on initial pair lock.
	private const float MinBlobPairDistance = 20.0f;
	private const float MaxBlobPairDistance = 950.0f;
	private const float HorizontalSeparationWeight = 0.15f;
	private const long TrackingLossResetMs = 400;

	// The PixArt camera outputs 10-bit coordinates: X from 0..1023, Y from 0..767.
	private const float IrCameraMaxWidth = 1023.0f;
	private const float IrCameraMaxHeight = 767.0f;

	// Our game viewport is designed for 1920x1080 (scaled by Godot's canvas_items mode).
	private const float ScreenWidth = 1920.0f;
	private const float ScreenHeight = 1080.0f;

	// Bitwise masking saves Bluetooth bandwidth by packing 8 buttons into 1 byte.
	// Example:
	//   00001010  (Incoming buffer[2]: A is pressed, B is not, something else is)
	// & 00001000  (ButtonAMask: 0x08)
	// ----------
	//   00001000  (Non-zero result -> A button is currently pressed!)
	private const byte ButtonAMask = 0x08;
	private const byte ButtonBMask = 0x04;
	private const byte ButtonPlusMask = 0x10;  // Checked on buffer[1]
	private const byte ButtonOneMask = 0x02;
	private const byte ButtonTwoMask = 0x01;
	private const byte ButtonMinusMask = 0x10; // Checked on buffer[2]
	private const byte ButtonHomeMask = 0x80;  // Checked on buffer[2]
	private const Key ToggleModeFallbackKey = Key.F8;

	private const string WiiAAction = "wii_a_button";
	private const string WiiBAction = "wii_b_trigger";
	private const string WiiPlusAction = "wii_+_button";

	// Background Bluetooth auto-pairing timings and concurrency guard states.
	// After BluetoothSetServiceState enables the HID profile, Windows PnP can take
	// several seconds (up to ~10s here: 20 polls x 500ms) to finish mounting the
	// HID driver before DeviceList.Local.GetHidDevices(0x057E) can see it.
	private const int DefaultBluetoothScanIntervalMs = 2000;
	private const int DefaultBluetoothPostPairCooldownMs = 3000;
	private const int InitialBluetoothScanDelayMs = 1000;
	private const int PostPairHidPollIntervalMs = 500;
	private const int MaxPostPairHidPollAttempts = 20;
	private const int MinBluetoothLoopDelayMs = 100;
	private const int HidConnectIdle = 0;
	private const int HidConnectInProgress = 1;

	public enum ControlMode
	{
		Wiimote,
		KeyboardMouse
	}

	// =========================================================================
	// State, Thread Synchronization & Public API
	// =========================================================================

	// Because Bluetooth reading runs on a background thread while Godot's _Process()
	// runs on the main thread, locks prevent both threads from reading/writing the
	// HID stream or cursor coordinates at the exact same instant.
	private readonly object _streamLock = new object();
	private readonly object _cursorLock = new object();
	private readonly object _hidWriteLock = new object();
	private readonly object _modeLock = new object();

	private HidDevice _connectedDevice;
	private HidStream _dataStream;

	// 'volatile' tells C# not to cache these flags in a CPU register so changes
	// made on the main thread (like shutting down) are seen immediately by the
	// background Bluetooth thread.
	private volatile ControlMode _controlMode = ControlMode.Wiimote;
	private volatile bool _isReading;
	private volatile bool _isReceivingPackets;
	private volatile bool _isShuttingDown;
	private bool _shutdownCompleted;
	private long _lastInitTimestampMs;
	// CancellationTokenSource lets us cancel pending Task.Delay waits and signal
	// any active Bluetooth scan to stop cleanly when the game exits.
	private CancellationTokenSource _bluetoothScanCts;
	private volatile bool _isBluetoothScanRunning;

	// Atomic busy flag (0 = idle, 1 = connecting) used with Interlocked.CompareExchange
	// so two background threads can never try to open the HID stream at the same time.
	private int _hidConnectState = HidConnectIdle;
	private bool _hasLoggedNoController;

	private volatile bool _isAPressed;
	private volatile bool _isBPressed;
	private volatile bool _isPlusPressed;
	private volatile bool _isOnePressed;
	private volatile bool _isTwoPressed;
	private volatile bool _isMinusPressed;
	private volatile bool _isHomePressed;

	// Previous-frame button states so holding a button down only triggers one
	// click instead of firing 100 times a second.
	private bool _wasAPressed;
	private bool _wasBPressed;
	private bool _wasPlusPressed;
	private bool _wasOnePressed;
	private bool _wasTwoPressed;
	private bool _wasMinusPressed;
	private bool _wasHomePressed;

	private Vector2 _cursorPosition = Vector2.Zero;
	private Vector2 _rawIrMidpoint = Vector2.Zero;
	private bool _hasIrTracking;
	private int _visibleDotCount;

	// Pre-allocated blob buffer avoids GC pressure on the 100 Hz reader thread.
	private readonly Vector2[] _validBlobs = new Vector2[MaxIrBlobs];
	private bool _hasPreviousPair;
	private Vector2 _lastDotA;
	private Vector2 _lastDotB;
	private Vector2 _lastHalfVector;
	private long _lastValidTrackingMs;

	[Export] public Vector2 Sensitivity = new Vector2(2.4f, 1.8f);
	// Screen pixels subtracted from the mapped cursor position; updated by CalibrationScreen.
	[Export] public Vector2 CenterOffset = Vector2.Zero;

	/// <summary>
	/// Enables background Windows Bluetooth auto-pairing for Wii Remotes in SYNC or 1+2 mode.
	/// </summary>
	[Export] public bool EnableBluetoothAutoPair { get; set; } = true;

	/// <summary>
	/// Delay in milliseconds between disconnected Bluetooth auto-pair scans.
	/// </summary>
	[Export] public int BluetoothScanIntervalMs { get; set; } = DefaultBluetoothScanIntervalMs;

	/// <summary>
	/// Cooldown in milliseconds after a successful Bluetooth pair or error before scanning again.
	/// </summary>
	[Export] public int BluetoothPostPairCooldownMs { get; set; } = DefaultBluetoothPostPairCooldownMs;

	/// <summary>
	/// Prints detailed Win32 Bluetooth discovery and pairing diagnostics to the Godot Output log.
	/// </summary>
	[Export] public bool VerboseBluetoothLogging { get; set; } = false;

	public ControlMode CurrentControlMode
	{
		get => _controlMode;
		private set => _controlMode = value;
	}

	public Vector2 CurrentAimPosition { get; private set; }

	// True only while we have an open HID stream AND live packets are flowing.
	// If the remote powers off on Windows, the stream stays open but packets stop,
	// so gating on _isReceivingPackets lets Godot fall back to mouse/keyboard.

	//The idea is that by keeping the stream back open you can just turn the wiimote back on.
	public bool IsWiimoteActive
	{
		get
		{
			lock (_streamLock)
			{
				return _dataStream != null && _isReceivingPackets;
			}
		}
	}

	// Thread-safe getter for the latest IR-mapped screen coordinates.
	public Vector2 CursorPosition
	{
		get
		{
			lock (_cursorLock)
			{
				return _cursorPosition;
			}
		}
	}

	public bool HasIrTracking
	{
		get
		{
			lock (_cursorLock)
			{
				return _hasIrTracking;
			}
		}
	}

	public int VisibleDotCount
	{
		get
		{
			lock (_cursorLock)
			{
				return _visibleDotCount;
			}
		}
	}

	// X-flipped camera midpoint (0..1023, 0..767) before calibration/screen scaling.
	public Vector2 RawIrMidpoint
	{
		get
		{
			lock (_cursorLock)
			{
				return _rawIrMidpoint;
			}
		}
	}

	public event Action OnWiimoteAClicked;
	public event Action OnWiimoteBClicked;
	public event Action OnWiimotePlusClicked;
	public event Action OnWiimote1Clicked;
	public event Action OnWiimote2Clicked;
	public event Action OnWiimoteMinusClicked;
	public event Action<ControlMode> OnControlModeChanged;

	// =========================================================================
	// Godot Lifecycle & Shutdown
	// =========================================================================

	public override void _Ready()
	{
		OnWiimoteAClicked += HandleWiimoteA;
		OnWiimoteBClicked += HandleWiimoteB;
		OnWiimotePlusClicked += HandleWiimotePlus;

		// Run Bluetooth discovery on a separate background thread so Godot doesn't
		// freeze the window while Windows scans HID devices.
		Task.Run(() => ConnectToWiimoteGuarded(forceReconnect: false));
		StartBluetoothAutoPairLoop();
	}

	public override void _Notification(int what)
	{
		// Catch the OS window close button (X) early so we can turn off the remote's
		// LEDs and IR camera before the app process exits.
		if (what == NotificationWMCloseRequest)
		{
			ShutdownWiimote();
		}
	}

	public override void _ExitTree()
	{
		OnWiimoteAClicked -= HandleWiimoteA;
		OnWiimoteBClicked -= HandleWiimoteB;
		OnWiimotePlusClicked -= HandleWiimotePlus;

		StopBluetoothAutoPairLoop();
		ShutdownWiimote();
	}

	private void ShutdownWiimote()
	{
		HidStream stream;
		lock (_streamLock)
		{
			// Guard so _Notification and _ExitTree don't shut down twice.
			if (_shutdownCompleted)
			{
				return;
			}

			_shutdownCompleted = true;
			_isShuttingDown = true;
			_isReading = false;
			stream = _dataStream;
		}

		StopBluetoothAutoPairLoop();

		if (stream != null)
		{
			// Best-effort power down of LEDs and IR camera so the remote isn't left
			// draining batteries with its camera active after the game closes.
			try
			{
				WriteReport(stream, new byte[] { LedReport, LedAllOffMask });
				WriteReport(stream, new byte[] { IrEnableRegister1, IrDisableFlag });
				WriteReport(stream, new byte[] { IrEnableRegister2, IrDisableFlag });
			}
			catch
			{
				// Ignore write failures if the remote already disconnected earlier.
			}
		}

		// Disposing the stream also unblocks the background thread's stream.Read().
		CleanupConnection();
	}

	private void CleanupConnection(HidStream expectedStream = null)
	{
		lock (_streamLock)
		{
			// If an old ReadIncomingData() thread exits after a newer stream has already
			// replaced _dataStream, ignore its cleanup so it doesn't close the new stream.
			if (expectedStream != null && !ReferenceEquals(_dataStream, expectedStream))
			{
				return;
			}

			_isReading = false;
			_isReceivingPackets = false;

			if (_dataStream != null)
			{
				try
				{
					_dataStream.Dispose();
				}
				catch (Exception ex)
				{
					if (!_isShuttingDown)
					{
						GD.PushWarning($"Non-critical error disposing Wiimote stream: {ex.Message}");
					}
				}
				finally
				{
					_dataStream = null;
				}
			}

			_connectedDevice = null;
		}

		ResetTrackingState();
	}

	private void ResetTrackingState()
	{
		lock (_cursorLock)
		{
			_hasIrTracking = false;
			_visibleDotCount = 0;
			_hasPreviousPair = false;
			_lastValidTrackingMs = 0;
		}
	}

	public void ToggleControlMode()
	{
		ControlMode nextMode;
		lock (_modeLock)
		{
			nextMode = _controlMode == ControlMode.Wiimote
				? ControlMode.KeyboardMouse
				: ControlMode.Wiimote;
		}

		SetControlMode(nextMode);
	}

	public void SetControlMode(ControlMode mode)
	{
		lock (_modeLock)
		{
			if (_controlMode == mode)
			{
				return;
			}

			CurrentControlMode = mode;
		}

		Callable.From(() => OnControlModeChanged?.Invoke(mode)).CallDeferred();

		if (mode == ControlMode.KeyboardMouse)
		{
			EnterLowPowerMode();
		}
		else
		{
			ExitLowPowerMode();
		}
	}

	private void EnterLowPowerMode()
	{
		ResetTrackingState();

		if (_wasAPressed || _isAPressed)
		{
			_isAPressed = false;
			_wasAPressed = false;
			Callable.From(() => SimulateMouseClick(false)).CallDeferred();
		}

		Task.Run(WriteLowPowerStateReports);
		GD.Print("Switched to Keyboard & Mouse mode (Wiimote in low-power 0x30 state).");
	}

	private void ExitLowPowerMode()
	{
		// Stamp cooldown before queuing background init so any trailing 0x30 packet
		// arriving in the read loop does not trigger a duplicate auto-reinit.
		Interlocked.Exchange(ref _lastInitTimestampMs, System.Environment.TickCount64);

		bool hasStream;
		lock (_streamLock)
		{
			hasStream = _dataStream != null;
		}

		if (hasStream)
		{
			Task.Run(() =>
			{
				if (!_isShuttingDown && CurrentControlMode == ControlMode.Wiimote)
				{
					InitializeWiimote();
				}
			});
		}

		GD.Print("Switched back to Wiimote mode.");
	}

	private void WriteLowPowerStateReports()
	{
		lock (_hidWriteLock)
		{
			if (_isShuttingDown || CurrentControlMode != ControlMode.KeyboardMouse)
			{
				return;
			}

			HidStream stream;
			lock (_streamLock)
			{
				stream = _dataStream;
			}

			if (stream == null)
			{
				return;
			}

			try
			{
				// Put the remote into non-continuous 0x30 (core buttons only), turn off the
				// IR camera pixel clock/sensor, and hold LED 4 solid while in KB/M mode.
				WriteReportAndDelay(stream, new byte[] { ChangeOperatingMode, NonContinuousReporting, LowPowerWiimoteMode });
				WriteReportAndDelay(stream, new byte[] { IrEnableRegister1, IrDisableFlag });
				WriteReportAndDelay(stream, new byte[] { IrEnableRegister2, IrDisableFlag });
				WriteReportAndDelay(stream, new byte[] { LedReport, LedLowPowerMask });
			}
			catch (Exception ex)
			{
				if (!_isShuttingDown)
				{
					GD.PushWarning($"Error switching Wiimote to low-power mode: {ex.Message}");
				}
			}
		}
	}

	// =========================================================================
	// Windows Bluetooth Auto-Pairing
	// =========================================================================

	private void LogBluetoothDiagnostic(string message)
	{
		if (!VerboseBluetoothLogging)
		{
			return;
		}

		GD.Print($"[WiimoteBT] {message}");
	}

	// Starts the background Bluetooth discovery loop when the autoload enters the tree.
	// Runs asynchronously so blocking Win32 Bluetooth inquiries never freeze Godot.
	private void StartBluetoothAutoPairLoop()
	{
		if (!EnableBluetoothAutoPair)
		{
			LogBluetoothDiagnostic("StartBluetoothAutoPairLoop skipped: EnableBluetoothAutoPair is false.");
			return;
		}

		if (!OperatingSystem.IsWindows())
		{
			LogBluetoothDiagnostic("StartBluetoothAutoPairLoop skipped: non-Windows platform.");
			return;
		}

		if (_isBluetoothScanRunning)
		{
			LogBluetoothDiagnostic("StartBluetoothAutoPairLoop skipped: scan loop already running.");
			return;
		}

		if (_isShuttingDown)
		{
			LogBluetoothDiagnostic("StartBluetoothAutoPairLoop skipped: shutting down.");
			return;
		}
		//This sets up things in the following order: Cancels previous signals -> Attaches a controller to cancel cleanly later -> run pair loop.
		StopBluetoothAutoPairLoop();
		_bluetoothScanCts = new CancellationTokenSource();
		_isBluetoothScanRunning = true;
		LogBluetoothDiagnostic($"Starting Bluetooth auto-pair loop (scanInterval={BluetoothScanIntervalMs}ms, postPairCooldown={BluetoothPostPairCooldownMs}ms).");
		_ = RunBluetoothAutoPairLoopAsync(_bluetoothScanCts.Token);
	}

	// Cancels and disposes the CancellationTokenSource on exit/shutdown so any
	// sleeping Task.Delay or in-flight scan aborts immediately without hanging teardown.
	private void StopBluetoothAutoPairLoop()
	{
		CancellationTokenSource cts = _bluetoothScanCts;
		_bluetoothScanCts = null;
		if (cts == null)
		{
			return;
		}

		LogBluetoothDiagnostic("Stopping Bluetooth auto-pair loop.");

		try
		{
			cts.Cancel();
		}
		catch (ObjectDisposedException)
		{
		}
		finally
		{
			cts.Dispose();
		}
	}

	// Periodically checks for newly woken or discoverable Wii Remotes whenever no
	// remote is currently active (never scans while tracking or sleeping in Phase 3).
	//This lets you put aside the wii remote without the game searching for another one.
	private async Task RunBluetoothAutoPairLoopAsync(CancellationToken cancellationToken)
	{
		try
		{
			LogBluetoothDiagnostic($"Bluetooth auto-pair loop waiting initial {InitialBluetoothScanDelayMs}ms...");
			await Task.Delay(InitialBluetoothScanDelayMs, cancellationToken);

			while (!cancellationToken.IsCancellationRequested && !_isShuttingDown)
			{
				int nextDelayMs = Math.Max(MinBluetoothLoopDelayMs, BluetoothScanIntervalMs);

				if (!IsWiimoteActive)
				{
					try
					{
						// Picks up an already-paired remote woken up after launch without thrashing an existing open stream.
						bool openedNewStream = await Task.Run(() => ConnectToWiimoteGuarded(forceReconnect: false), cancellationToken);

						if (openedNewStream)
						{
							LogBluetoothDiagnostic("Existing/woken HID Wiimote stream opened; skipping Bluetooth inquiry.");
							nextDelayMs = Math.Max(MinBluetoothLoopDelayMs, BluetoothPostPairCooldownMs);
						}
						else if (!IsWiimoteActive && !cancellationToken.IsCancellationRequested && !_isShuttingDown)
						{
							Action<string> diagnosticLogger = VerboseBluetoothLogging ? LogBluetoothDiagnostic : null;
							bool connected = await WiimoteBluetoothPairer.TryAutoConnectAsync(cancellationToken, diagnosticLogger);
							if (connected)
							{
								GD.Print("Bluetooth auto-pair succeeded.");

								// Wait for Windows PnP to finish mounting the Bluetooth HID driver and poll
								// until HidSharp sees the new device (or we hit the 10-second cap).
								bool postPairConnected = false;
								for (int attempt = 0; attempt < MaxPostPairHidPollAttempts; attempt++)
								{
									await Task.Delay(PostPairHidPollIntervalMs, cancellationToken);
									bool shouldForceCleanup = attempt == 0;
									postPairConnected = await Task.Run(() => ConnectToWiimoteGuarded(forceReconnect: shouldForceCleanup, isPostPairPoll: true), cancellationToken);
									if (postPairConnected || IsWiimoteActive)
									{
										break;
									}
								}

								LogBluetoothDiagnostic($"Post-pair HID mount poll finished: connected={postPairConnected}, active={IsWiimoteActive}.");
								nextDelayMs = Math.Max(MinBluetoothLoopDelayMs, BluetoothPostPairCooldownMs);
							}
							else
							{
								LogBluetoothDiagnostic("TryAutoConnectAsync returned false.");
							}
						}
					}
					catch (OperationCanceledException)
					{
						break;
					}
					catch (ObjectDisposedException)
					{
						break;
					}
					catch (Exception ex)
					{
						GD.PushWarning($"Bluetooth auto-pair scan error: {ex.Message}");
						nextDelayMs = Math.Max(MinBluetoothLoopDelayMs, BluetoothPostPairCooldownMs);
					}
				}

				await Task.Delay(nextDelayMs, cancellationToken);
			}
		}
		catch (OperationCanceledException)
		{
			// Expected when stopping the auto-pair loop during teardown. (teardown is when the game is shutting down basically in this case).
		}
		catch (ObjectDisposedException)
		{
			// Expected if the CancellationTokenSource is disposed concurrently on teardown.
		}
		finally
		{
			_isBluetoothScanRunning = false;
			LogBluetoothDiagnostic("Bluetooth auto-pair loop exited.");
		}
	}

	// Serializes HID connection attempts across startup and the auto-pair loop.
	// When forceReconnect is false, an existing open reader stream is left alone so
	// a permanently paired remote can wake on it; when true, any dead stream is cleared first.
	private bool ConnectToWiimoteGuarded(bool forceReconnect, bool isPostPairPoll = false)
	{
		if (_isShuttingDown || IsWiimoteActive)
		{
			return false;
		}

		if (!forceReconnect)
		{
			lock (_streamLock)
			{
				// Keep an existing open reader stream alive so a permanently paired remote can wake on it. This means you don't have to pair every time, yay!
				if (_dataStream != null && _isReading)
				{
					return false;
				}
			}
		}

		if (Interlocked.CompareExchange(ref _hidConnectState, HidConnectInProgress, HidConnectIdle) != HidConnectIdle)
		{
			return false;
		}

		try
		{
			if (forceReconnect)
			{
				CleanupStaleDisconnectedStream();
			}

			return ConnectToWiimote(isPostPairPoll);
		}
		finally
		{
			Interlocked.Exchange(ref _hidConnectState, HidConnectIdle);
		}
	}

	private void CleanupStaleDisconnectedStream()
	{
		bool hasStaleStream;
		lock (_streamLock)
		{
			hasStaleStream = _dataStream != null && !_isReceivingPackets;
		}

		if (hasStaleStream)
		{
			CleanupConnection();
		}
	}

	// =========================================================================
	// HID Connection & IR Camera Initialization
	// =========================================================================

	private bool ConnectToWiimote(bool isPostPairPoll = false)
	{
		try
		{
			bool foundAnyNintendoDevice = false;

			// Ask HidSharp for all HID devices matching Nintendo's Vendor ID (0x057E).
			foreach (HidDevice device in DeviceList.Local.GetHidDevices(NintendoVendorId))
			{
				if (_isShuttingDown)
				{
					return false;
				}

				foundAnyNintendoDevice = true;
				LogBluetoothDiagnostic($"Found Nintendo HID device: ProductID=0x{device.ProductID:X4}, Path={device.DevicePath}");

				if (device.ProductID != WiimoteProductIdStandard && device.ProductID != WiimoteProductIdPlus)
				{
					continue;
				}

				bool tryOpenSucceeded = device.TryOpen(out HidStream openedStream);
				LogBluetoothDiagnostic($"HidDevice.TryOpen(ProductID=0x{device.ProductID:X4}, Path={device.DevicePath}) {(tryOpenSucceeded ? "succeeded" : "failed")}.");
				if (!tryOpenSucceeded)
				{
					continue;
				}

				openedStream.ReadTimeout = PacketTimeoutMs;

				lock (_streamLock)
				{
					if (_isShuttingDown)
					{
						openedStream.Dispose();
						return false;
					}

					_connectedDevice = device;
					_dataStream = openedStream;
				}

				GD.Print($"Successfully opened native HID stream: {device.DevicePath}");

				InitializeWiimote();

				if (_isShuttingDown)
				{
					CleanupConnection();
					return false;
				}

				// Start the continuous Bluetooth reading loop on its own worker thread.
				_isReading = true;
				Task.Run(ReadIncomingData);
				_hasLoggedNoController = false;
				return true;
			}

			if (isPostPairPoll && !foundAnyNintendoDevice)
			{
				LogBluetoothDiagnostic("Post-pair HID poll: no Nintendo HID devices mounted yet.");
			}

			if (!IsWiimoteActive && !_hasLoggedNoController)
			{
				_hasLoggedNoController = true;
				GD.Print("No controller found, using mouse.");
			}

			return false;
		}
		catch (Exception ex)
		{
			if (!_isShuttingDown)
			{
				GD.PushError($"Error initializing native Wiimote HID connection: {ex.Message}");
			}
			CleanupConnection();
			return false;
		}
	}

	//You'll see a lot of the primary wiimote logic here, I tried to write it out step by step. Reach out to me (Ford) for any questions.
	private void InitializeWiimote()
	{
		lock (_hidWriteLock)
		{
			HidStream stream;
			lock (_streamLock)
			{
				stream = _dataStream;
			}

			if (stream == null || _isShuttingDown || CurrentControlMode != ControlMode.Wiimote)
			{
				return;
			}

			Interlocked.Exchange(ref _lastInitTimestampMs, System.Environment.TickCount64);

			try
			{
				// 1. Tell the Wiimote to continuously stream Buttons + Accel + IR data (0x33 is hex code here, stored in a constant variable. This turns on every wiimote function.).
				WriteReportAndDelay(stream, new byte[] { ChangeOperatingMode, ContinuousReporting, IrWiimoteMode });

				// 2-3. Power on the IR camera's pixel clock and sensor logic.
				WriteReportAndDelay(stream, new byte[] { IrEnableRegister1, IrEnableFlag });
				WriteReportAndDelay(stream, new byte[] { IrEnableRegister2, IrEnableFlag });

				// 4. Unlock camera registers for configuration (write 0x01 to 0x04B00030).
				WriteRegisterAndDelay(stream, IrRegisterControl, IrConfigBeginData);

				// 5-6. Load Wii Level 3 sensitivity presets so the camera reliably sees
				//      the sensor bar LEDs without picking up dim background noise.
				// I grabbed this from other sources who reverse engineered the sensitivity that Nintendo used.
				WriteRegisterAndDelay(stream, IrRegisterSensitivity1, IrSensitivityBlock1);
				WriteRegisterAndDelay(stream, IrRegisterSensitivity2, IrSensitivityBlock2);

				// 7. Set the camera to Extended Mode (0x03 -> 0x04B00033) so it packs
				//    10-bit X/Y coordinates in the exact layout ParseIrPointer() expects.
				WriteRegisterAndDelay(stream, IrRegisterModeBlock, IrExtendedModeData);

				// 8. Lock/enable the camera with the new settings (0x08 -> 0x04B00030).
				WriteRegisterAndDelay(stream, IrRegisterControl, IrCameraEnableData);

				// 9. Turn on Player 1's LED solidly (0x11, 0x10) so the 4 pairing LEDs
				//    stop blinking and the player knows the controller is connected.
				// Optional obviously, but it's nice!
				WriteReportAndDelay(stream, new byte[] { LedReport, LedPlayer1Mask });
			}
			catch (Exception ex)
			{
				if (!_isShuttingDown)
				{
					GD.PushError($"Error initializing Wiimote reporting mode: {ex.Message}");
				}
			}
		}
	}

	private void WriteReportAndDelay(HidStream stream, byte[] report)
	{
		if (_isShuttingDown)
		{
			return;
		}

		WriteReport(stream, report);
		Thread.Sleep(InitStepDelayMs);
	}

	//This is confusing, so I'll break it down a little with commenting.
	//This method serves as a helper method for InitializeWiimote().
	//It gives the bytes that the IR camera is expecting.
	private void WriteRegisterAndDelay(HidStream stream, byte registerOffset, byte[] data)
	{
		if (_isShuttingDown)
		{
			return;
		}

		// Build a full 22-byte 0x16 memory-write packet. 22 is the fixed size set of the wiimote HID output:
		
		byte[] report = new byte[OutputReportSize];
		report[0] = WriteMemoryReport; //Tells the wii remote that this packet is to write to the register.
		report[1] = ControlRegisterFlag; //Targets the hardware control registers at report[1]
		report[2] = MemoryAddressPart1; 
		report[3] = MemoryAddressPart2; //Both 2 and 3 form the bit address of the IR camera settings.
		report[4] = registerOffset; //this one sets the wii remote mode (like low power mode or full settings mode.)
		report[5] = (byte)data.Length; //Tells the Wiiremote how much of the 22 byte address left is simply padding to be ignored.
		//Copies into the packet, starts at index 6.
		//We start at index 6 because the first 5 indices were used for the settings we just filled above ^^^.
		Array.Copy(data, 0, report, RegisterDataStartIndex, data.Length); 

		WriteReport(stream, report);
		//Very small delay to make sure the camera finishes transmitting the packet before running this method again.
		Thread.Sleep(InitStepDelayMs);
	}

	private static void WriteReport(HidStream stream, byte[] report)
	{
		// On Windows, HidSharp sends this over the HID Interrupt OUT pipe (WriteFile)
		// and automatically pads short reports up to the device's 22-byte output size.
		stream.Write(report, 0, report.Length);
	}

	// =========================================================================
	// Background Packet Reader & Parsing
	// =========================================================================

	private void ReadIncomingData()
	{
		HidStream stream;
		lock (_streamLock)
		{
			stream = _dataStream;
		}

		if (stream == null)
		{
			return;
		}

		byte[] buffer = new byte[InputBufferSize];

		try
		{
			while (_isReading && !_isShuttingDown)
			{
				int bytesRead;
				try
				{
					// Blocks until the Wii Remote sends its next Bluetooth HID packet,
					// or throws TimeoutException after PacketTimeoutMs of silence.
					bytesRead = stream.Read(buffer, 0, buffer.Length);
				}
				catch (TimeoutException)
				{
					// Low-power 0x30 mode only transmits when a button is pressed, so read
					// timeouts are expected in KeyboardMouse mode and must not mark disconnect.
					if (CurrentControlMode == ControlMode.KeyboardMouse)
					{
						continue;
					}

					// On Windows Bluetooth HID, holding Power turns the remote off without
					// closing the handle or throwing IOException. Mark it inactive so the
					// mouse unlocks, while keeping this loop alive to catch wake-up packets.
					
					//This allows you to turn it back on and use it again, basically.
					if (_isReceivingPackets)
					{
						_isReceivingPackets = false;
						ResetTrackingState();

						if (_wasAPressed || _isAPressed)
						{
							_isAPressed = false;
							_wasAPressed = false;
							Callable.From(() => SimulateMouseClick(false)).CallDeferred();
						}

						GD.Print("Wiimote timed out / powered off; falling back to mouse and keyboard.");
					}

					continue;
				}

				if (bytesRead < MinCoreButtonReportSize)
				{
					continue;
				}

				// Check Home rising edge in both modes so pressing Home toggles cleanly
				// without firing other button events on that packet.
				if (HandleHomeButtonToggle(buffer))
				{
					continue;
				}

				if (CurrentControlMode == ControlMode.KeyboardMouse)
				{
					// Ignore all other buttons, IR data, and 0x30 auto-reinit while
					// intentionally sleeping in Keyboard & Mouse mode.
					continue;
				}

				// When a powered-off Wii Remote turns back on, it reconnects to this open
				// stream in default Mode 0x30 (buttons only, IR off, LEDs blinking). Detect
				// non-0x33 reports and re-run setup so IR pointing and Player 1 LED resume.

				//The user should be able to simply turn the wiimote back on... hopefully.
				if (buffer[ReportIdIndex] != IrWiimoteMode)
				{
					if (System.Environment.TickCount64 - Interlocked.Read(ref _lastInitTimestampMs) >= ReinitCooldownMs)
					{
						GD.Print("Wiimote reconnected in default mode; re-initializing IR and Player 1 LED...");
						InitializeWiimote();
					}

					// Ignore button clicks on the wake-up packet itself so turning the remote
					// on doesn't accidentally click whatever is under the cursor.
					if (_isReceivingPackets)
					{
						ParseCoreButtons(buffer);
					}

					continue;
				}

				_isReceivingPackets = true;
				ParseCoreButtons(buffer);

				if (bytesRead >= IrStartByteIndex + IrBlobByteStride)
				{
					ParseIrPointer(buffer, bytesRead);
				}
			}
		}
		catch (ObjectDisposedException)
		{
			// Expected when ShutdownWiimote disposes the stream to unblock Read().
		}
		catch (IOException ex)
		{
			// Happens if the remote turns off, goes out of range, or loses batteries.
			if (!_isShuttingDown)
			{
				GD.PushWarning($"Wiimote disconnected: {ex.Message}");
			}
		}
		catch (Exception ex)
		{
			if (!_isShuttingDown)
			{
				GD.PushError($"Data not reading from Wii Remote properly: {ex.Message}");
			}
		}
		finally
		{
			// If the player was holding A when the remote disconnected, send a synthetic
			// mouse-up to Godot so left-click doesn't get stuck pressed down.
			if (_wasAPressed || _isAPressed)
			{
				_isAPressed = false;
				_wasAPressed = false;
				Callable.From(() => SimulateMouseClick(false)).CallDeferred();
			}

			// Clear _dataStream so IsWiimoteActive flips to false and mouse control resumes.
			CleanupConnection(stream);
		}
	}

	private bool HandleHomeButtonToggle(byte[] buffer)
	{
		_isHomePressed = (buffer[ButtonByte2Index] & ButtonHomeMask) != 0;
		bool homeJustPressed = _isHomePressed && !_wasHomePressed;
		_wasHomePressed = _isHomePressed;

		if (!homeJustPressed)
		{
			return false;
		}

		ToggleControlMode();
		return true;
	}

	private void ParseCoreButtons(byte[] buffer)
	{
		// Godot's UI and scene tree aren't thread-safe, so CallDeferred queues our
		// button callbacks to run safely on Godot's main thread on the next frame.
		_isAPressed = (buffer[ButtonByte2Index] & ButtonAMask) != 0;
		if (_isAPressed && !_wasAPressed)
		{
			Callable.From(() => SimulateMouseClick(true)).CallDeferred();
		}
		else if (!_isAPressed && _wasAPressed)
		{
			Callable.From(() => SimulateMouseClick(false)).CallDeferred();
		}

		_isBPressed = (buffer[ButtonByte2Index] & ButtonBMask) != 0;
		if (_isBPressed && !_wasBPressed)
		{
			Callable.From(() => OnWiimoteBClicked?.Invoke()).CallDeferred();
		}

		_isPlusPressed = (buffer[ButtonByte1Index] & ButtonPlusMask) != 0;
		if (_isPlusPressed && !_wasPlusPressed)
		{
			Callable.From(() => OnWiimotePlusClicked?.Invoke()).CallDeferred();
		}

		_isOnePressed = (buffer[ButtonByte2Index] & ButtonOneMask) != 0;
		if (_isOnePressed && !_wasOnePressed)
		{
			Callable.From(() => OnWiimote1Clicked?.Invoke()).CallDeferred();
		}

		_isTwoPressed = (buffer[ButtonByte2Index] & ButtonTwoMask) != 0;
		if (_isTwoPressed && !_wasTwoPressed)
		{
			Callable.From(() => OnWiimote2Clicked?.Invoke()).CallDeferred();
		}

		_isMinusPressed = (buffer[ButtonByte2Index] & ButtonMinusMask) != 0;
		if (_isMinusPressed && !_wasMinusPressed)
		{
			Callable.From(() => OnWiimoteMinusClicked?.Invoke()).CallDeferred();
		}

		_wasAPressed = _isAPressed;
		_wasBPressed = _isBPressed;
		_wasPlusPressed = _isPlusPressed;
		_wasOnePressed = _isOnePressed;
		_wasTwoPressed = _isTwoPressed;
		_wasMinusPressed = _isMinusPressed;
	}

	private void ParseIrPointer(byte[] buffer, int bytesRead)
	{
		int availableSlots = Mathf.Min(MaxIrBlobs, (bytesRead - IrStartByteIndex) / IrBlobByteStride);
		int count = 0;

		// Nintendo packs 10-bit X and Y coordinates into 8-bit bytes by storing the
		// lower 8 bits in their own bytes and squeezing the top 2 bits of BOTH X and Y
		// into a single shared byte:
		//   Shared byte bits 4-5 (0x30) = top 2 bits of X (shift left 4 -> bits 8-9)
		//   Shared byte bits 6-7 (0xC0) = top 2 bits of Y (shift left 2 -> bits 8-9)
		for (int i = 0; i < availableSlots; i++)
		{
			int offset = IrStartByteIndex + (i * IrBlobByteStride);
			byte xLow = buffer[offset + BlobXOffset];
			byte yLow = buffer[offset + BlobYOffset];
			byte shared = buffer[offset + BlobSharedOffset];

			if (!IsIrBlobValid(xLow, yLow, shared))
			{
				continue;
			}

			int blobX = xLow | ((shared & IrXAxisBitmask) << IrXAxisShift);
			int blobY = yLow | ((shared & IrYAxisBitmask) << IrYAxisShift);
			_validBlobs[count] = new Vector2(blobX, blobY);
			count++;
		}

		long nowMs = System.Environment.TickCount64;
		Vector2 rawMidpoint = Vector2.Zero;
		int trackedDots = 0;
		bool hasTracking = false;

		lock (_cursorLock)
		{
			if (count >= 2)
			{
				if (TrySelectBlobPair(count, out Vector2 dotA, out Vector2 dotB))
				{
					_lastDotA = dotA;
					_lastDotB = dotB;
					_lastHalfVector = (dotB - dotA) / MidpointDivisor;
					_hasPreviousPair = true;
					_lastValidTrackingMs = nowMs;

					rawMidpoint = (dotA + dotB) / MidpointDivisor;
					trackedDots = count;
					hasTracking = true;
				}
			}
			else if (count == 1 && _hasPreviousPair)
			{
				// At the edges of the camera view one sensor-bar LED drops out first.
				// Match the remaining blob to whichever tracked dot it was closer to and
				// reconstruct the virtual midpoint using the last known half-bar vector.
				Vector2 blob = _validBlobs[0];
				if (blob.DistanceSquaredTo(_lastDotA) <= blob.DistanceSquaredTo(_lastDotB))
				{
					rawMidpoint = blob + _lastHalfVector;
					_lastDotA = blob;
					_lastDotB = blob + (_lastHalfVector * MidpointDivisor);
				}
				else
				{
					rawMidpoint = blob - _lastHalfVector;
					_lastDotB = blob;
					_lastDotA = blob - (_lastHalfVector * MidpointDivisor);
				}

				_lastValidTrackingMs = nowMs;
				trackedDots = 1;
				hasTracking = true;
			}

			if (!hasTracking)
			{
				_hasIrTracking = false;
				_visibleDotCount = 0;
				if (_hasPreviousPair && (nowMs - _lastValidTrackingMs) > TrackingLossResetMs)
				{
					_hasPreviousPair = false;
				}
				return;
			}
		}

		// Invert the optical pinhole effect so moving the remote right increases X.
		Vector2 invertedMidpoint = new Vector2(IrCameraMaxWidth - rawMidpoint.X, rawMidpoint.Y);

		Vector2 sensitivity = Sensitivity;
		Vector2 centerOffset = CenterOffset;

		// Scale around the center of the camera view, convert to 0.0..1.0 percentage,
		// and map onto our 1920x1080 screen coordinates minus calibration offset.
		float centeredX = (invertedMidpoint.X - (IrCameraMaxWidth / MidpointDivisor)) * sensitivity.X;
		float centeredY = (invertedMidpoint.Y - (IrCameraMaxHeight / MidpointDivisor)) * sensitivity.Y;

		float normalizedX = (centeredX + (IrCameraMaxWidth / MidpointDivisor)) / IrCameraMaxWidth;
		float normalizedY = (centeredY + (IrCameraMaxHeight / MidpointDivisor)) / IrCameraMaxHeight;

		Vector2 mappedPosition = new Vector2(normalizedX * ScreenWidth, normalizedY * ScreenHeight) - centerOffset;
		lock (_cursorLock)
		{
			_rawIrMidpoint = invertedMidpoint;
			_cursorPosition = mappedPosition;
			_hasIrTracking = true;
			_visibleDotCount = trackedDots;
		}
	}

	private bool TrySelectBlobPair(int count, out Vector2 bestA, out Vector2 bestB)
	{
		bestA = Vector2.Zero;
		bestB = Vector2.Zero;
		float bestScore = float.MaxValue;
		bool found = false;

		for (int i = 0; i < count; i++)
		{
			for (int j = i + 1; j < count; j++)
			{
				Vector2 first = _validBlobs[i];
				Vector2 second = _validBlobs[j];
				float distance = first.DistanceTo(second);

				if (distance < MinBlobPairDistance || distance > MaxBlobPairDistance)
				{
					continue;
				}

				if (_hasPreviousPair)
				{
					// This is part of the "using all four IR Camera sensors" logic.
					// It plugs up 3 and 4 with the closest thing to 1 and 2 to ensure consistent IR tracking.
					float directCost = first.DistanceTo(_lastDotA) + second.DistanceTo(_lastDotB);
					if (directCost < bestScore)
					{
						bestScore = directCost;
						bestA = first;
						bestB = second;
						found = true;
					}

					float swappedCost = second.DistanceTo(_lastDotA) + first.DistanceTo(_lastDotB);
					if (swappedCost < bestScore)
					{
						bestScore = swappedCost;
						bestA = second;
						bestB = first;
						found = true;
					}
				}
				else
				{
					// Initial lock: favor level horizontal pairs with clean separation.
					float dx = Mathf.Abs(first.X - second.X);
					float dy = Mathf.Abs(first.Y - second.Y);
					float score = dy - (dx * HorizontalSeparationWeight);

					if (score < bestScore)
					{
						bestScore = score;
						if (first.X <= second.X)
						{
							bestA = first;
							bestB = second;
						}
						else
						{
							bestA = second;
							bestB = first;
						}
						found = true;
					}
				}
			}
		}

		return found;
	}

	// Empty Extended IR slots fill all 3 bytes with 0xFF. Checking only the X low byte
	// would falsely drop real dots whenever X lands on 255, 511, 767, or 1023 (0x*FF). This was a problem before...
	private static bool IsIrBlobValid(byte xLow, byte yLow, byte sizeAndHigh)
	{
		return !(xLow == IrEmptyByte && yLow == IrEmptyByte && sizeAndHigh == IrEmptyByte);
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo && keyEvent.Keycode == ToggleModeFallbackKey)
		{
			ToggleControlMode();
		}
	}

	//Code down here is intended to help play nice with Godot.
	public override void _Process(double delta) //This is tracked in Godot frames, it happens constantly.
	{
		bool wiimoteActive = IsWiimoteActive;
		bool hasTracking = wiimoteActive && HasIrTracking;

		// Only drive PointerPosition from the Wiimote while in Wiimote mode with live IR
		// lock; in KeyboardMouse mode or when tracking is lost, let mouse/keyboard drive it.
		if (CurrentControlMode == ControlMode.KeyboardMouse)
		{
			CurrentAimPosition = GetGlobalMousePosition();
		}
		else if (!wiimoteActive)
		{
			CurrentAimPosition = GetGlobalMousePosition();
			if (InputManager.Instance != null)
			{
				InputManager.Instance.PointerPosition = CurrentAimPosition;
			}
		}
		else if (hasTracking)
		{
			CurrentAimPosition = CursorPosition;
			if (InputManager.Instance != null)
			{
				InputManager.Instance.PointerPosition = CurrentAimPosition;
			}
		}
		else
		{
			CurrentAimPosition = InputManager.Instance != null
				? InputManager.Instance.PointerPosition
				: GetGlobalMousePosition();
		}

		if (Input.IsActionJustPressed(WiiAAction))
		{
			OnWiimoteAClicked?.Invoke();
			GD.Print("Wiimote 'A button' clicked at: " + CurrentAimPosition);
		}

		if (Input.IsActionJustPressed(WiiBAction))
		{
			OnWiimoteBClicked?.Invoke();
			GD.Print("Wiimote 'B button' clicked at: " + CurrentAimPosition);
		}

		if (Input.IsActionJustPressed(WiiPlusAction))
		{
			OnWiimotePlusClicked?.Invoke();
			GD.Print("Wiimote '+ button' clicked.");
		}
	}

	//Makes the 'A' button act as a left click in Godot.
	private void SimulateMouseClick(bool isDown)
	{
		if (!IsInsideTree())
		{
			return;
		}

		if (isDown && CurrentControlMode == ControlMode.KeyboardMouse)
		{
			return;
		}
		InputEventMouseButton clickEvent = new InputEventMouseButton
		{
			ButtonIndex = MouseButton.Left,
			Pressed = isDown,
			ButtonMask = isDown ? MouseButtonMask.Left : 0,
		};

		// Input events expect window pixels, so convert from viewport coordinates given by Godot.
		Vector2 exactMousePos = GetViewport().GetScreenTransform() * GetViewport().GetMousePosition();
		clickEvent.Position = exactMousePos;
		clickEvent.GlobalPosition = exactMousePos;

		Input.ParseInputEvent(clickEvent);
	}

	private void HandleWiimoteA()
	{
		GD.Print("Wiimote 'A button' clicked!");
	}

	private void HandleWiimoteB()
	{
		GD.Print("Wiimote 'B button' clicked!");
	}

	private void HandleWiimotePlus()
	{
		GD.Print("Wiimote '+' clicked!");
	}
}
