using Godot;
using System.Collections.Generic;
using System.Linq;

// Shows every fish in Gone Fishing, one card each, from common to legendary.
// Fish the player has caught (in any play session) show their picture, name, rarity and points.
// Fish not caught yet show as a dark silhouette, so the player can see how many are left to find.
// Point the crosshair at Back and press A, or just press B, to go back.
public partial class FishCollectionScreen : Control
{
	// Assigned in the Inspector so the nodes can be moved or renamed in the scene.
	// The cards are built in code and added to cardGrid.
	[Export] private GridContainer cardGrid;
	[Export] private Label speciesLabel;
	[Export] private Button backButton;

	// Border colors for common, uncommon, rare, epic and legendary fish, the same as the catch cards in Gone Fishing
	[Export] private Color[] rarityColors =
	{
		new Color("c8c8c8"),
		new Color("6edc78"),
		new Color("5aaaff"),
		new Color("be6eff"),
		new Color("ffc83c"),
	};

	private const string SpeciesMessage = "Species {0}/{1}"; // {0} is how many kinds were caught, {1} how many there are
	private const string PointsMessage = "·  {0} pts";
	private const string UnknownName = "???";
	private const string NotCaughtMessage = "Not caught yet";

	// Card look
	private const int IconHeight = 64; // the fish frames are 32 pixels tall, so this draws them at twice the size
	private const int NameFontSize = 28;
	private const int DetailFontSize = 22;
	private const int CardPadding = 10;
	private const int CardBorder = 4;
	private const int CardCornerRadius = 20;
	private const int RowSpacing = 4;
	private const int DetailSpacing = 8;
	private static readonly Color CaughtCardColor = new Color(0.101960786f, 0.20784314f, 0.40392157f); // same navy as the high score panels
	private static readonly Color CaughtNameColor = Colors.White;
	private static readonly Color PointsColor = new Color(0.5882353f, 0.8039216f, 0.9411765f); // same light blue as the HUD titles
	private static readonly Color UncaughtCardColor = new Color(0.58f, 0.74f, 0.8f);
	private static readonly Color UncaughtBorderColor = new Color(0.101960786f, 0.20784314f, 0.40392157f, 0.25f);
	private static readonly Color UncaughtTextColor = new Color(0.101960786f, 0.20784314f, 0.40392157f, 0.8f);
	// Multiplying every pixel of the picture by this dark color leaves just the fish's shape
	private static readonly Color SilhouetteColor = new Color(0.06f, 0.12f, 0.22f, 0.85f);

	private WiimoteManager wiimote;

	public override void _Ready()
	{
		// Same track as the main menu, so it keeps playing instead of restarting
		AudioManager.Instance?.PlayMusic(AudioManager.MenuMusic);

		if (cardGrid == null || speciesLabel == null || backButton == null) {
			GD.PushError("FishCollectionScreen: assign the CardGrid, SpeciesLabel and BackButton in the Inspector");
			return;
		}

		backButton.Pressed += GoBack;
		wiimote = GetTree().Root.GetNodeOrNull<WiimoteManager>("WiimoteManager");
		if (wiimote != null) {
			wiimote.OnWiimoteBClicked += OnBPressed;
		}

		ShowCollection();
	}

	public override void _ExitTree()
	{
		if (wiimote != null) {
			wiimote.OnWiimoteBClicked -= OnBPressed;
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("back")) {
			GetViewport().SetInputAsHandled();
			GoBack();
		}
	}

	private void ShowCollection()
	{
		List<FishData> allFish = FishRegistry.GetAllFish()
			.OrderBy(fish => fish.Rarity)
			.ThenBy(fish => fish.Points)
			.ThenBy(fish => fish.FishName)
			.ToList();

		int caughtCount = 0;
		foreach (FishData fish in allFish) {
			bool caught = IsCaught(fish);
			if (caught) {
				caughtCount++;
			}
			cardGrid.AddChild(MakeCard(fish, caught));
		}

		speciesLabel.Text = string.Format(SpeciesMessage, caughtCount, allFish.Count);
	}

	private static bool IsCaught(FishData fish)
	{
		return SaveManager.Instance != null && SaveManager.Instance.HasCaughtFish(fish.FishName);
	}

	// A caught fish: picture, name, then rarity and points. A fish not caught yet: dark silhouette and "???".
	private Control MakeCard(FishData fish, bool caught)
	{
		PanelContainer card = new PanelContainer {
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		Color border = caught ? RarityColor(fish.Rarity) : UncaughtBorderColor;
		card.AddThemeStyleboxOverride("panel", MakeCardStyle(caught ? CaughtCardColor : UncaughtCardColor, border));

		VBoxContainer rows = new VBoxContainer {
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore,
		};
		rows.AddThemeConstantOverride("separation", RowSpacing);
		card.AddChild(rows);

		rows.AddChild(new TextureRect {
			Texture = fish.GoneFishingIcon,
			CustomMinimumSize = new Vector2(0, IconHeight),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			TextureFilter = TextureFilterEnum.Nearest,
			Modulate = caught ? Colors.White : SilhouetteColor,
			MouseFilter = MouseFilterEnum.Ignore,
		});

		if (caught) {
			rows.AddChild(MakeLabel(fish.FishName, NameFontSize, CaughtNameColor));

			HBoxContainer details = new HBoxContainer {
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = MouseFilterEnum.Ignore,
			};
			details.AddThemeConstantOverride("separation", DetailSpacing);
			details.AddChild(MakeLabel(fish.Rarity.ToString(), DetailFontSize, RarityColor(fish.Rarity)));
			details.AddChild(MakeLabel(string.Format(PointsMessage, fish.Points), DetailFontSize, PointsColor));
			rows.AddChild(details);
		} else {
			rows.AddChild(MakeLabel(UnknownName, NameFontSize, UncaughtTextColor));
			rows.AddChild(MakeLabel(NotCaughtMessage, DetailFontSize, UncaughtTextColor));
		}

		return card;
	}

	private static StyleBoxFlat MakeCardStyle(Color background, Color border)
	{
		StyleBoxFlat style = new StyleBoxFlat {
			BgColor = background,
			BorderColor = border,
		};
		style.SetBorderWidthAll(CardBorder);
		style.SetCornerRadiusAll(CardCornerRadius);
		style.SetContentMarginAll(CardPadding);
		return style;
	}

	private static Label MakeLabel(string text, int fontSize, Color color)
	{
		return new Label {
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore,
			LabelSettings = new LabelSettings { FontSize = fontSize, FontColor = color },
		};
	}

	private Color RarityColor(FishRarity rarity)
	{
		int index = (int)rarity;
		if (rarityColors == null || index < 0 || index >= rarityColors.Length) {
			return Colors.White;
		}
		return rarityColors[index];
	}

	// The remote's B still arrives while the game is paused, so ignore it then (the pause menu is on top)
	private void OnBPressed()
	{
		if (CanProcess()) {
			GoBack();
		}
	}

	// Returns to whichever screen opened this one
	private void GoBack()
	{
		SceneManager.Instance.ChangeScene(SceneManager.Instance.PreviousScene);
	}
}
