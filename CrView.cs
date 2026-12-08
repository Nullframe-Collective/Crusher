using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crusher;

internal sealed class CrView
{
    internal const float BossScale = 2f;

    private readonly Action<CrMessage> _send;
    private readonly HashSet<string> _failures = new();
    private readonly CrBoss _boss;
    private readonly CrRunner _runner;
    private readonly CrCrits _crits = new();
    private readonly CrMusic _music = new();
    private readonly Dictionary<IntPtr, PlayerNetworkController> _scaled = new();
    private readonly Dictionary<int, float> _predicted = new();
    private CrLook _look;
    private string _lookProfile;
    private IntPtr _lookAvatar;
    private float _received;
    private IntPtr _roundBoss;
    private (int Boss, float Until, float Pick)? _greet;

    internal CrView(Action<CrMessage> send)
    {
        _send = send;
        _boss = new CrBoss(this);
        _runner = new CrRunner(this);
    }

    internal CrSnapshot State { get; private set; } = new();

    internal CrPhase Phase => (CrPhase)State.Phase;

    internal int LocalId => GameAccess.LocalId;

    internal CrPlayerState Me => State.Players.FirstOrDefault(player => player.Id == LocalId);

    internal bool Live => Phase is CrPhase.Playing;

    internal bool IsCrusher => Phase is CrPhase.Playing or CrPhase.Ended && LocalId >= 0 && State.Crusher == LocalId;

    internal bool Participant => Me?.Participant == true;

    internal byte MyTeam => Me?.Team ?? CrTeam.None;

    internal float Clock => Mathf.Max(0f, State.Timer - (Time.time - _received));

    internal float Age => Mathf.Max(0f, Time.time - _received);

    internal CrBoss Boss => _boss;

    internal CrRunner Runner => _runner;

    internal void Send(CrMessage message) => _send(message);

    internal void Receive(CrMessage message)
    {
        switch (message.Kind)
        {
            case "state" when message.State != null:
                State = message.State;
                _received = Time.time;
                if (State.Rubble != null)
                {
                    Step("rubble", () => CrDestruction.Sync(CrRubble.Decode(State.Rubble),
                        id => _predicted.TryGetValue(id, out float at) && Time.time - at < 2f));
                }

                break;
            case "teleport":
                GameAccess.Teleport(GameAccess.LocalAvatar(), message.Point, Quaternion.Euler(0f, message.A, 0f));
                break;
            case "heal":
                GameAccess.SetHealth(GameAccess.LocalAvatar(), message.A);
                break;
            case "knock":
                _runner.Knock(message.Point, message.A);
                break;
            case "event":
                Step("event", () => OnEvent(message));
                break;
        }
    }

    internal void Update()
    {
        PlayerNetworkController avatar = GameAccess.LocalAvatar();
        Step("scale", Scale);
        Step("look", UpdateLook);
        Step("boss", () => _boss.Update(IsCrusher && Phase == CrPhase.Playing ? avatar : null));
        Step("runner", () => _runner.Update(Phase == CrPhase.Playing && Participant && !IsCrusher && GameAccess.Alive(avatar) ? avatar : null));
        Step("greet", Greet);
        Step("crits", () => _crits.Update(this));
        Step("music", () => _music.Update(this));
        Step("debris", CrDestruction.Update);
        Step("killzones", CrKillZones.Update);
        if (Phase is CrPhase.Countdown or CrPhase.Playing)
        {
            Step("rubble scan", CrDestruction.Prepare);
        }
    }

    internal void Smash(Vector3 center, float radius, float power, int max)
    {
        if (!IsCrusher || Phase != CrPhase.Playing)
        {
            return;
        }

        List<int> pieces = CrDestruction.Near(center, radius, max);
        if (pieces.Count == 0)
        {
            return;
        }

        float now = Time.time;
        foreach (int id in pieces)
        {
            _predicted[id] = now;
            CrDestruction.Break(id, center, power, true);
        }

        Send(CrMessage.Demolish(center, power, pieces, true));
    }

    internal void LateUpdate()
    {
        Step("scale late", Scale);
        Step("boss late", _boss.LateUpdate);
        Step("look late", () => _look?.LateUpdate(this));
        Step("fx", CrFx.Update);
        Step("ice", CrIce.Update);
    }

    internal void Leave()
    {
        Step("boss stop", () => _boss.Update(null));
        Step("runner stop", () => _runner.Update(null));
        Step("look stop", () => _look?.Detach());
        Step("killzones stop", CrKillZones.Release);
        _look = null;
        _crits.Clear();
        _music.Release();
        foreach (PlayerNetworkController avatar in _scaled.Values)
        {
            if (avatar)
            {
                avatar.transform.localScale = Vector3.one;
                CrSandboxScale.Forget(avatar);
            }
        }

        _scaled.Clear();
        Step("rubble stop", CrDestruction.Release);
        _predicted.Clear();
        CrFx.Release();
        CrIce.Release();
        CrAudio.Release();
        CrGlow.Release();
    }

    internal PlayerNetworkController CrusherAvatar()
    {
        PlayerNetworkController avatar = Phase is CrPhase.Playing or CrPhase.Ended && State.Crusher >= 0 ? GameAccess.Avatar(State.Crusher) : null;
        if (Phase == CrPhase.Playing)
        {
            _roundBoss = avatar ? avatar.Pointer : IntPtr.Zero;
            return avatar;
        }

        return avatar && avatar.Pointer == _roundBoss ? avatar : null;
    }

    internal IEnumerable<PlayerNetworkController> Targets()
    {
        var alive = new HashSet<int>(State.Players.Where(player => player.Participant && player.Alive).Select(player => player.Id));
        return GameAccess.Players().Where(player => alive.Contains(player.OwnerId) && GameAccess.Alive(player));
    }

    internal void Step(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            if (_failures.Add(name + exception.Message))
            {
                MelonLogger.Warning("Crusher " + name + " failed: " + exception);
            }
        }
    }

    private void Scale()
    {
        PlayerNetworkController boss = CrusherAvatar();
        foreach (IntPtr pointer in _scaled.Keys.ToList())
        {
            PlayerNetworkController avatar = _scaled[pointer];
            if (!avatar || !boss || boss.Pointer != pointer)
            {
                if (avatar)
                {
                    avatar.transform.localScale = Vector3.one;
                    CrSandboxScale.Forget(avatar);
                }

                _scaled.Remove(pointer);
            }
        }

        if (boss)
        {
            if (Mathf.Abs(boss.transform.localScale.x - BossScale) > 0.01f)
            {
                boss.transform.localScale = Vector3.one * BossScale;
            }

            _scaled[boss.Pointer] = boss;
        }
    }

    private void UpdateLook()
    {
        PlayerNetworkController boss = CrusherAvatar();
        if (!boss || _lookProfile != State.Profile || _lookAvatar != boss.Pointer)
        {
            _look?.Detach();
            _look = null;
            _lookProfile = null;
            _lookAvatar = IntPtr.Zero;
        }

        if (boss && _look == null)
        {
            _look = CrProfiles.Look(State.Profile);
            _lookProfile = State.Profile;
            _lookAvatar = boss.Pointer;
            _look.Attach(boss, boss.IsOwner);
        }

        _look?.Update(this, boss);
    }

    private void Greet()
    {
        if (_greet is not { } greet)
        {
            return;
        }

        if (Time.time > greet.Until)
        {
            _greet = null;
            return;
        }

        if (Phase != CrPhase.Playing || State.Crusher != greet.Boss)
        {
            return;
        }

        _greet = null;
        var lines = new List<string>();
        for (int i = 1; CrAssets.Sound(State.Profile + "_greet_" + i) is { } clip && clip; i++)
        {
            lines.Add(State.Profile + "_greet_" + i);
        }

        if (lines.Count > 0)
        {
            CrAudio.Play2D(lines[Mathf.Clamp((int)(greet.Pick * lines.Count), 0, lines.Count - 1)], 0.6f);
        }
    }

    private void OnEvent(CrMessage message)
    {
        switch (message.Action)
        {
            case "round_start":
                CrAudio.Play2D("crusher_spawn", 0.9f);
                _greet = (message.Source, Time.time + 2f, message.A);
                return;
            case "players_win":
                CrAudio.Play2D("players_win", 0.9f);
                return;
            case "crusher_win":
                CrAudio.Play2D("crusher_win", 0.9f);
                return;
            case "crit":
                CrAudio.Play3D("crit_hit", message.Point, 1f, 60f);
                CrFx.Sparks(message.Point, 14, 9f, new Color(1f, 0.35f, 0.25f));
                return;
            case "minicrit":
                CrAudio.Play3D("crit_hit", message.Point, 0.6f, 50f, 1.25f);
                CrFx.Sparks(message.Point, 6, 6f, new Color(1f, 0.85f, 0.45f));
                return;
            case "wallhit":
                CrAudio.Play3D("charge_hit", message.Point, 0.8f, 30f, 1.3f);
                CrFx.Burst("frost", message.Point, 8, 3f, 0.6f, 0.6f, new Color(0.6f, 0.85f, 1f, 0.8f));
                return;
            case "break" when message.Pieces != null:
                foreach (int id in message.Pieces)
                {
                    CrDestruction.Break(id, message.Point, message.A, true);
                }

                return;
        }

        _look?.OnEvent(this, message);
    }
}
