using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Nodes.Screens.DailyRun;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Platform.Steam;
using MegaCrit.Sts2.Core.Saves;

namespace LanMultiplayer;

/// <summary>Adds "LAN: Host / Load / Abandon" next to the Steam buttons of the multiplayer menu.</summary>
[HarmonyPatch(typeof(NMultiplayerSubmenu))]
internal static class MultiplayerMenuPatch
{
    public const string ButtonPrefix = "Lan";

    private static readonly Action<NMultiplayerSubmenu> UpdateButtons =
        AccessTools.MethodDelegate<Action<NMultiplayerSubmenu>>(AccessTools.DeclaredMethod(typeof(NMultiplayerSubmenu), "UpdateButtons"));

    private static readonly Action<NMultiplayerSubmenu, NButton?> OnHostPressed =
        AccessTools.MethodDelegate<Action<NMultiplayerSubmenu, NButton?>>(AccessTools.DeclaredMethod(typeof(NMultiplayerSubmenu), "OnHostPressed"));

    private static readonly Action<NMultiplayerSubmenu, NButton?> StartLoad =
        AccessTools.MethodDelegate<Action<NMultiplayerSubmenu, NButton?>>(AccessTools.DeclaredMethod(typeof(NMultiplayerSubmenu), "StartLoad"));

    private static readonly Func<NMultiplayerSubmenu, Task> TryAbandon =
        AccessTools.MethodDelegate<Func<NMultiplayerSubmenu, Task>>(AccessTools.DeclaredMethod(typeof(NMultiplayerSubmenu), "TryAbandonMultiplayerRun"));

    // Prefix, so that we copy the buttons before the game connects its own handlers to them.
    [HarmonyPrefix, HarmonyPatch("_Ready")]
    private static void AddButtons(NMultiplayerSubmenu __instance)
    {
        // Without Steam the game's own buttons already work over LAN.
        if (!SteamInitializer.Initialized)
            return;

        AddButton(__instance, "HostButton", "HOST", () =>
        {
            if (!CheckPort())
                return;
            Lan.MenuActive = true;
            OnHostPressed(__instance, null);
        });
        AddButton(__instance, "LoadButton", "MP_LOAD", () =>
        {
            if (!CheckPort())
                return;
            Lan.MenuActive = true;
            StartLoad(__instance, null);
            if (SaveManager.Instance.HasMultiplayerRunSave)
                return;
            // The LAN save was broken: the game renamed it and disabled its own (Steam) load button.
            Lan.MenuActive = false;
            __instance.GetNode<NSubmenuButton>("ButtonContainer/LoadButton").Enable();
            UpdateButtons(__instance);
        });
        AddButton(__instance, "AbandonButton", "MP_ABANDON", () => TaskHelper.RunSafely(Abandon(__instance)));
    }

    private static async Task Abandon(NMultiplayerSubmenu menu)
    {
        Lan.MenuActive = true;
        try
        {
            await TryAbandon(menu);
        }
        finally
        {
            Lan.MenuActive = false;
            if (GodotObject.IsInstanceValid(menu))
                UpdateButtons(menu);
        }
    }

    [HarmonyPostfix, HarmonyPatch("OnSubmenuShown")]
    private static void Shown(NMultiplayerSubmenu __instance)
    {
        // Back in the menu: nothing is being hosted or joined any more.
        Lan.MenuActive = false;
        PlayerNames.RemoteHostName = null;
        UpdateButtons(__instance);
    }

    [HarmonyPostfix, HarmonyPatch("UpdateButtons")]
    private static void RefreshLanButtons(NMultiplayerSubmenu __instance)
    {
        if (!SteamInitializer.Initialized)
            return;
        var before = Lan.MenuActive;
        Lan.MenuActive = true;
        var hasSave = SaveManager.Instance.HasMultiplayerRunSave;
        Lan.MenuActive = before;

        SetVisible("HostButton", !hasSave);
        SetVisible("LoadButton", hasSave);
        SetVisible("AbandonButton", hasSave);
        Callable.From(() => FitToScreen(__instance)).CallDeferred();

        void SetVisible(string name, bool visible)
        {
            if (__instance.GetNodeOrNull<Control>($"ButtonContainer/{ButtonPrefix}{name}") is { } button)
                button.Visible = visible;
        }
    }

    /// <summary>With both a Steam and a LAN save there are five buttons, one more than fits on the screen.</summary>
    private static void FitToScreen(NMultiplayerSubmenu menu)
    {
        if (!GodotObject.IsInstanceValid(menu) || menu.GetNodeOrNull<Control>("ButtonContainer") is not { } container)
            return;
        var needed = container.GetCombinedMinimumSize().X;
        var scale = needed > 0 ? Math.Min(1f, menu.Size.X * 0.86f / needed) : 1f;
        container.PivotOffset = container.Size / 2;
        container.Scale = new Vector2(scale, scale);
    }

    private static void AddButton(NMultiplayerSubmenu menu, string original, string locKey, Action onPressed)
    {
        var source = menu.GetNode<NSubmenuButton>($"ButtonContainer/{original}");
        var button = (NSubmenuButton)source.Duplicate();
        button.Name = ButtonPrefix + original;
        // The hover glow is a shader parameter; without a copy both buttons would light up together.
        var background = button.GetNode<Control>("BgPanel");
        background.Material = (Material)background.Material.Duplicate();

        var container = source.GetParent();
        container.AddChild(button);
        container.MoveChild(button, source.GetIndex() + 1);
        button.SetIconAndLocalization(locKey);
        button.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ => onPressed()));
    }

    private static bool CheckPort()
    {
        var port = LanConfig.Current.HostPort;
        if (Lan.IsPortFree(port))
            return true;
        Popup(Lan.Text(
            $"UDP port {port} is already in use. Close the other program (or the second copy of the game) and try again.",
            $"UDP-порт {port} уже занят. Закройте другую программу (или вторую копию игры) и попробуйте снова."));
        return false;
    }

    public static void Popup(string text)
    {
        var popup = NErrorPopup.Create("LAN", text, showReportBugButton: false);
        if (popup != null)
            NModalContainer.Instance?.Add(popup);
    }
}

[HarmonyPatch(typeof(NSubmenuButton), nameof(NSubmenuButton.RefreshLabels))]
internal static class LanButtonTitlePatch
{
    private static void Postfix(NSubmenuButton __instance, MegaLabel ____title)
    {
        if (__instance.Name.ToString().StartsWith(MultiplayerMenuPatch.ButtonPrefix))
            ____title.SetTextAutoSize($"LAN: {____title.Text}");
    }
}

/// <summary>Adds the "join by IP" panel to the friends screen.</summary>
[HarmonyPatch(typeof(NJoinFriendScreen))]
internal static class JoinScreenPatch
{
    // Without Steam the game immediately joins 127.0.0.1 here. Let the player type the address instead.
    [HarmonyPrefix, HarmonyPatch("FastMpJoin")]
    private static bool SkipAutoJoin(ref Task __result)
    {
        if (Lan.LaunchedWithFastMp)
            return true;
        __result = Task.CompletedTask;
        return false;
    }

    [HarmonyPostfix, HarmonyPatch("_Ready")]
    private static void AddPanel(NJoinFriendScreen __instance)
    {
        var font = __instance.GetNode<MegaLabel>("TitleLabel").GetThemeFont("font");

        var panel = new PanelContainer { Name = "LanPanel" };
        panel.AddThemeStyleboxOverride("panel", LanUi.Box(new Color(0.09f, 0.13f, 0.17f, 0.95f), 24));
        var rows = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        rows.AddThemeConstantOverride("separation", 12);
        panel.AddChild(rows);

        rows.AddChild(LanUi.Label(font, Lan.Text("LAN game", "Игра по LAN"), 32, LanUi.Gold));
        rows.AddChild(LanUi.Label(font, Lan.Text("Your name", "Ваше имя"), 22, LanUi.Cream));
        var name = LanUi.Input(font, LanConfig.LocalName, "");
        name.MaxLength = LanConfig.MaxNameLength;
        rows.AddChild(name);
        rows.AddChild(LanUi.Label(font, Lan.Text("Host IP address", "IP-адрес хоста"), 22, LanUi.Cream));
        var address = LanUi.Input(font, LanConfig.Current.LastAddress, "192.168.0.10");
        rows.AddChild(address);
        var join = LanUi.Button(font, Lan.Text("Join", "Подключиться"), 26);
        rows.AddChild(join);
        var status = LanUi.Label(font, "", 20, new Color(1f, 0.45f, 0.4f));
        status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        rows.AddChild(status);

        name.TextChanged += text =>
        {
            LanConfig.Current.PlayerName = LanConfig.CleanName(text);
            LanConfig.Save();
        };

        void Submit() => TaskHelper.RunSafely(Join(__instance, address, join, status));
        join.Pressed += Submit;
        address.TextSubmitted += _ => Submit();

        __instance.AddChild(panel);
        // Below the loading overlay, so that it also covers our panel while connecting.
        __instance.MoveChild(panel, __instance.GetNode("%LoadingOverlay").GetIndex());
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.OffsetLeft = 450;
        panel.OffsetRight = 810;
        panel.OffsetTop = -190;
        panel.OffsetBottom = 190;
    }

    private static async Task Join(NJoinFriendScreen screen, LineEdit address, Button join, Label status)
    {
        if (join.Disabled)
            return;
        status.Text = "";
        if (!Lan.TryParseAddress(address.Text, out var host, out var port))
        {
            status.Text = Lan.Text("Enter an address like 192.168.0.10", "Введите адрес вида 192.168.0.10");
            return;
        }

        join.Disabled = true;
        try
        {
            var ip = await Lan.Resolve(host);
            if (!GodotObject.IsInstanceValid(screen) || !screen.IsVisibleInTree())
                return;
            if (ip == null)
            {
                status.Text = Lan.Text("No computer with this name was found", "Компьютер с таким именем не найден");
                return;
            }

            LanConfig.Current.LastAddress = address.Text.Trim();
            LanConfig.Save();
            await screen.JoinGameAsync(new ENetClientConnectionInitializer(LanConfig.LocalId, ip, port));
        }
        finally
        {
            if (GodotObject.IsInstanceValid(join))
                join.Disabled = false;
        }
    }
}

/// <summary>Shows the host's addresses in the lobby, so that they can be told to the others.</summary>
[HarmonyPatch]
internal static class HostAddressPatch
{
    private const string NodeName = "LanAddresses";

    private static IEnumerable<MethodBase> TargetMethods()
    {
        Type[] screens =
        [
            typeof(NCharacterSelectScreen), typeof(NCustomRunScreen), typeof(NDailyRunScreen),
            typeof(NMultiplayerLoadGameScreen), typeof(NCustomRunLoadScreen), typeof(NDailyRunLoadScreen)
        ];
        string[] names =
        [
            "InitializeMultiplayerAsHost", "InitializeMultiplayerAsClient", "InitializeSingleplayer",
            "InitializeAsHost", "InitializeAsClient"
        ];
        return screens.SelectMany(s => AccessTools.GetDeclaredMethods(s)).Where(m => names.Contains(m.Name));
    }

    private static void Postfix(NSubmenu __instance, object[] __args)
    {
        // Screens are reused, so always drop the panel of the previous lobby.
        if (__instance.GetNodeOrNull(NodeName) is { } old)
        {
            __instance.RemoveChild(old);
            old.QueueFree();
        }

        var net = __args.OfType<INetGameService>().FirstOrDefault();
        if (!Lan.IsLan(net) || net!.Type != NetGameType.Host)
            return;

        var font = GD.Load<Font>("res://themes/kreon_bold_glyph_space_one.tres");
        var rows = new VBoxContainer { Name = NodeName };
        rows.AddChild(LanUi.Label(font, Lan.Text("LAN address (click to copy)", "LAN-адрес (клик — копировать)"), 20, LanUi.Cream));
        foreach (var ip in Lan.LocalAddresses().Take(4))
        {
            var port = LanConfig.Current.HostPort;
            var text = port == LanConfig.DefaultPort ? ip : $"{ip}:{port}";
            var button = LanUi.Button(font, text, 24);
            button.FocusMode = Control.FocusModeEnum.None;
            button.Pressed += () => DisplayServer.ClipboardSet(text);
            rows.AddChild(button);
        }

        __instance.AddChild(rows);
        rows.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, Control.LayoutPresetMode.Minsize, 12);
    }
}

internal static class LanUi
{
    public static readonly Color Gold = new(0.94f, 0.78f, 0.32f);
    public static readonly Color Cream = new(1f, 0.96f, 0.89f);

    public static StyleBoxFlat Box(Color color, int margin)
    {
        var box = new StyleBoxFlat { BgColor = color };
        box.SetCornerRadiusAll(10);
        box.SetContentMarginAll(margin);
        return box;
    }

    public static Label Label(Font font, string text, int size, Color color)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    public static LineEdit Input(Font font, string text, string placeholder)
    {
        var input = new NMegaLineEdit
        {
            Text = text, PlaceholderText = placeholder, Alignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0, 48), FocusMode = Control.FocusModeEnum.All
        };
        input.AddThemeFontOverride("font", font);
        input.AddThemeFontSizeOverride("font_size", 24);
        input.AddThemeStyleboxOverride("normal", Box(new Color(0f, 0f, 0f, 0.45f), 8));
        return input;
    }

    public static Button Button(Font font, string text, int size)
    {
        var button = new Button { Text = text };
        button.AddThemeFontOverride("font", font);
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_color", Cream);
        button.AddThemeStyleboxOverride("normal", Box(new Color(0.16f, 0.36f, 0.42f, 0.95f), 8));
        button.AddThemeStyleboxOverride("hover", Box(new Color(0.22f, 0.48f, 0.55f, 0.95f), 8));
        button.AddThemeStyleboxOverride("pressed", Box(new Color(0.12f, 0.27f, 0.32f, 0.95f), 8));
        button.AddThemeStyleboxOverride("disabled", Box(new Color(0.2f, 0.2f, 0.2f, 0.8f), 8));
        return button;
    }
}
