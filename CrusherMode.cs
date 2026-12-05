using CustomGameModesFramework;
using Il2Cpp;

namespace Crusher;

[GameModeInfo("Crusher", "VS CRUSHER", "12", "12", "12", "12", BaseMode = "SBX")]
public sealed class CrusherMode : CustomGameMode
{
    private CrHost _host;
    private CrView _view;
    private CrHud _hud;
    private UnityEngine.AudioSource _ambient;
    private bool _ambientMuted;

    internal static CrusherMode Current { get; private set; }

    internal CrHost Host => _host;

    internal CrView View => _view;

    public override bool UseNativeHUD => false;

    public override void ConfigureSettings(GameModeSettings settings)
    {
        settings.Choice("type", "Mode", "Normal", "Normal", "Competition");
        settings.Choice("profile", "Crusher", "Random", "Random", "King Lich");
        settings.Number("time", "Round time (minutes)", 20f, 5f, 40f);
        settings.Number("hp", "Crusher health (%)", 100f, 25f, 400f);
        settings.Number("players", "Minimum players", 2f, 1f, 12f);
        settings.Number("critevery", "Random crit every (seconds)", 55f, 20f, 180f);
        settings.Number("critlength", "Random crit length (seconds)", 5f, 0f, 15f);
    }

    public override void OnStart(RoomMultiplayerMenu instance)
    {
        Stop();
        Current = this;
        CrAssets.Load();
        _ambient = instance ? instance.GetComponent<UnityEngine.AudioSource>() : null;
        _ambientMuted = _ambient && _ambient.mute;
        _view =new CrView(message => CrChannel.ToHost(GameAccess.Network, message));
        _hud = new CrHud(_view);
        CrChannel.ReceivedByClient += OnClient;
        CrChannel.ReceivedByHost += OnHost;
        CrChannel.Active = true;
    }

    public override void OnGUI(RoomMultiplayerMenu instance)
    {
        _hud?.Draw();
    }

    public override void OnQuitRoom(RoomMultiplayerMenu instance)
    {
        Stop();
    }

    internal void Update()
    {
        if (_view == null)
        {
            return;
        }

        if (_ambient && !_ambient.mute)
        {
            _ambient.mute = true;
        }

        var manager = GameAccess.Network;
        if (Context?.IsHost == true && manager && manager.ServerManager.Started)
        {
            CrChannel.Register(manager);
            _host ??= new CrHost(new CrSettings
            {
                Profile = Text("profile", "Random"),
                RoundSeconds = Number("time", 20) * 60f,
                HealthScale = Number("hp", 100) / 100f,
                MinPlayers = (int)Number("players", 2),
                CritEvery = Number("critevery", 55),
                CritLength = Number("critlength", 5),
                Competition = Text("type", "Normal") == "Competition"
            });
            _host.Update(manager);
        }

        _view.Update();
    }

    internal void LateUpdate()
    {
        _view?.LateUpdate();
    }

    private float Number(string id, float fallback)
    {
        try
        {
            return Settings?.GetNumber(id) ?? fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private string Text(string id, string fallback)
    {
        try
        {
            return Settings?.GetString(id) ?? fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private void OnClient(CrMessage message) => _view?.Receive(message);

    private void OnHost(int clientId, CrMessage message) => _host?.Receive(clientId, message);

    private void Stop()
    {
        CrChannel.ReceivedByClient -= OnClient;
        CrChannel.ReceivedByHost -= OnHost;
        CrChannel.Active = false;
        CrChannel.Unregister();
        _view?.Leave();
        try
        {
            _host?.Release();
        }
        catch (Exception exception)
        {
            MelonLoader.MelonLogger.Warning("Crusher team restore failed: " + exception.Message);
        }

        if (_ambient)
        {
            _ambient.mute = _ambientMuted;
        }

        _ambient = null;
        _view = null;
        _hud = null;
        _host = null;
        if (Current == this)
        {
            Current = null;
        }
    }
}
