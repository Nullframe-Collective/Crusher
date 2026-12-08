using Il2CppInterop.Runtime;
using Il2Cpp;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadByTubbies;

internal sealed class DbtView
{
    private readonly Action<DbtMessage> _send;
    private readonly DbtProps _props = new();
    private readonly DbtAuras _auras = new();
    private readonly HashSet<string> _failures = new();
    private readonly HashSet<Renderer> _lockerHidden = new();
    private float _nextLocker;
    private readonly float _killerSpeed;
    private FPScontroller _speedController;
    private (float Walk, float Run, float Crouch) _speeds;
    private Light _killerLight;
    private int _killerLightOwner = -1;
    private static Texture2D _stainCookie;
    private Transform _eye;
    private Vector3 _eyeRest;
    private float _eyeLift;
    private float _busyEnd;
    private float _busyTotal = 1f;
    private Camera _weaponCamera;
    private CharacterController _frozenBody;
    private Vector3? _glueBase;
    internal bool TravelAiming { get; private set; }
    internal int TravelAim { get; private set; } = -1;
    private Vector3? _dropBase;
    private Camera _spectator;
    private int _watching = -1;
    private float _spectatorYaw;
    private float _spectatorPitch = 15f;
    private float _spectatorDistance = SpectatorDistance;
    private int _spectatorMask;
    private const float SpectatorDistance = 4f;
    private float _nextAttack;
    private float _nextSelfKill;
    private float _nextRagdollCameras;
    private float _bodyOffSince = -1f;
    private bool _holding;
    private bool _latched;
    private readonly HashSet<Renderer> _hiddenGear = new();
    private readonly HashSet<Canvas> _hiddenHud = new();
    private float _nextGear;
    private float _latchedAt;
    private float _received;
    private readonly Dictionary<int, (Transform Root, Transform Visual)> _bots = new();
    private readonly Dictionary<int, (Vector3 Position, float Time, Vector3 Velocity)> _botTracks = new();
    private static Shader _shader;
    private readonly DbtAtmosphere _atmosphere = new();
    private readonly DbtOrbit _orbit = new();
    private readonly DbtMarks _marks = new();
    private readonly DbtEffects _effects = new();
    private readonly DbtSoundscape _soundscape = new();
    private readonly DbtKillerLook _killerLook = new();
    private readonly DbtViewModel _viewModel = new();
    private bool _lunging;
    private float _lungeStart;
    internal readonly DbtSkillCheck Skill = new();
    private float _nextBeat;
    private FPScontroller _jumpController;
    private bool _jumpWas;
    private float _nudgeUntil;
    private float _nudgeSide;
    private float _nextAttempt;
    private int _lastWiggle;
    private Vector3 _vaultFrom;
    private Vector3 _vaultTo;
    private float _vaultStart;
    private float _vaultUntil;
    private float _nextPallet;
    private readonly HashSet<int> _dropped = new();
    private const float VaultSeconds = 0.7f;
    private float _diveStart = -1f;
    private Vector3 _diveFrom;

    internal DbtView(Action<DbtMessage> send, float killerSpeed, bool killerCamera)
    {
        _send = send;
        _killerSpeed = killerSpeed;
        _killerCameraAllowed = killerCamera;
    }

    private readonly bool _killerCameraAllowed;
    private bool _killerCamera;

    internal bool KillerOutside => IsKiller && _killerCamera;

    internal DbtSnapshot State { get; private set; } = new();

    internal int LocalId => GameAccess.LocalId;

    internal DbtPhase Phase => (DbtPhase)State.Phase;

    internal DbtPlayerState Me => State.Players.FirstOrDefault(player => player.Id == LocalId);

    internal bool IsKiller => Phase == DbtPhase.Playing && State.Killer == LocalId && LocalId >= 0;

    internal DbtStatus MyStatus => Me is { Killer: false } me ? (DbtStatus)me.Status : DbtStatus.Healthy;

    internal bool Spectating => Phase == DbtPhase.Playing && !IsKiller && MyStatus is DbtStatus.Dead or DbtStatus.Escaped;

    internal bool CanRespawn => Phase != DbtPhase.Playing || IsKiller || !Spectating;

    internal float Clock => Mathf.Max(0f, State.Timer - (Time.time - _received) * State.TimerRate);

    internal void Receive(DbtMessage message)
    {
        switch (message.Kind)
        {
            case "state" when message.State != null:
                State = message.State;
                _received = Time.time;
                break;
            case "teleport":
                GameAccess.Teleport(GameAccess.LocalAvatar(), new Vector3(message.X, message.Y, message.Z), Quaternion.Euler(0f, message.Yaw, 0f));
                break;
            case "nudge":
                _nudgeSide = message.X;
                _nudgeUntil = Time.time + 0.22f;
                break;
        }
    }

    internal void Update()
    {
        PlayerNetworkController avatar = GameAccess.LocalAvatar();
        Step("atmosphere", _atmosphere.Apply);
        Step("props", () => _props.Sync(State, Camera));
        Step("bots", UpdateBots);
        Step("hidden", HideHidden);
        Step("auras", () => _auras.Update(this, _props));
        Step("weapons", HideWeapons);
        Step("gear", HideGear);
        Step("fences", DbtFences.Update);
        Step("light", UpdateKillerLight);
        Step("effects", () => _effects.Update(this));
        Step("soundscape", () => _soundscape.Update(this));
        Step("look", () => _killerLook.Update(this));
        if (_killerCameraAllowed && IsKiller && Input.GetKeyDown(KeyCode.F5))
        {
            _killerCamera = !_killerCamera;
        }

        _viewModel.Update(IsKiller && !Spectating && !_killerCamera);
        if (!IsKiller)
        {
            _lunging = false;
            _killerCamera = false;
        }
        Step("marks", () => _marks.Update(this, IsKiller));
        RaiseEye(avatar);
        Heartbeat(avatar);
        if (avatar)
        {
            GameAccess.ResetFall(avatar);
            ApplySpeed(avatar, SpeedFactor());
            BlockJump(avatar);
            Nudge(avatar);
        }

        if (Phase == DbtPhase.Playing && avatar && Spectating && Time.time >= _nextSelfKill)
        {
            _nextSelfKill = Time.time + 2f;
            GameAccess.Kill(avatar);
        }

        HandleInput(avatar);
        PushOut(avatar);
        UpdateSpectator();
    }

    private void Step(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            if (_failures.Add(name + exception.Message))
            {
                MelonLoader.MelonLogger.Warning("Dead By Tubbies " + name + " failed: " + exception);
            }
        }
    }

    private void RaiseEye(PlayerNetworkController avatar)
    {
        Transform eye = avatar && IsKiller ? avatar.transform.Find("LookObject") : null;
        if (eye != _eye)
        {
            LowerEye();
            if (eye)
            {
                _eye = eye;
                _eyeRest = eye.localPosition;
            }
        }

        if (!_eye)
        {
            return;
        }

        float lift = _eyeRest.y * (DbtKillerLook.Scale - 1f);
        Vector3 rest = _eye.parent.TransformPoint(_eyeRest);
        if (Physics.SphereCast(rest, 0.2f, Vector3.up, out RaycastHit hit, lift + 0.2f, ~0, QueryTriggerInteraction.Ignore))
        {
            lift = Mathf.Max(0f, hit.distance - 0.2f);
        }

        _eyeLift = Mathf.MoveTowards(_eyeLift, lift, Time.deltaTime * 4f);
        _eye.localPosition = _eyeRest + Vector3.up * (_eyeLift - Dip());
    }

    private float Dip()
    {
        float busy = Mathf.Max(State.KillerKick, State.KillerBreak);
        if (busy <= 0f)
        {
            _busyEnd = 0f;
            return 0f;
        }

        if (_busyEnd <= 0f)
        {
            _busyTotal = State.KillerKick > 0f ? DbtHost.KickSeconds : DbtHost.PalletBreakSeconds;
            _busyEnd = Time.time + busy;
        }

        if (Time.time >= _busyEnd)
        {
            return 0f;
        }

        float progress = 1f - (_busyEnd - Time.time) / _busyTotal;
        float impact = Mathf.Exp(-Mathf.Pow((progress - 0.55f) * 9f, 2f));
        return Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI) * 0.28f + impact * 0.12f;
    }

    private void LowerEye()
    {
        if (_eye)
        {
            _eye.localPosition = _eyeRest;
        }

        _eye = null;
        _eyeLift = 0f;
    }

    private void PushOut(PlayerNetworkController avatar)
    {
        if (Phase != DbtPhase.Playing)
        {
            _dropped.Clear();
            return;
        }

        for (int index = 0; index < State.Pallets.Count; index++)
        {
            DbtObjectState pallet = State.Pallets[index];
            if (!DbtGeometry.Down(pallet) || !_dropped.Add(index) || !avatar || Time.time < _vaultUntil)
            {
                continue;
            }

            Vector3 position = avatar.transform.position;
            if (DbtGeometry.Across(pallet, position, DbtGeometry.PalletWidth * 0.5f + 0.35f))
            {
                Vector3 outside = DbtGeometry.Beside(pallet, position, DbtGeometry.Side(pallet, position), DbtGeometry.PalletWidth * 0.5f + 0.55f);
                GameAccess.Teleport(avatar, outside + Vector3.up * 0.05f, avatar.transform.rotation);
            }
        }
    }

    internal void LateUpdate()
    {
        PlayerNetworkController avatar = GameAccess.LocalAvatar();
        Glue(avatar);
        if (avatar)
        {
            GameAccess.ResetFall(avatar);
        }

        var status = MyStatus;
        bool canMove = status is DbtStatus.Healthy or DbtStatus.Injured or DbtStatus.Downed && (Me?.Task ?? 0) == 0;
        _orbit.Update(avatar, ThirdPerson, canMove && !Diving);
        DbtObjectState hidingIn = Me is { Locker: >= 0 } hider && hider.Locker < State.Lockers.Count ? State.Lockers[hider.Locker] : null;
        if (ThirdPerson && status == DbtStatus.Hooked && Me is { Hook: >= 0 } hanging && hanging.Hook < State.Hooks.Count)
        {
            _orbit.Face(avatar, State.Hooks[hanging.Hook].Yaw);
        }
        else if (ThirdPerson && hidingIn != null)
        {
            _orbit.Face(avatar, hidingIn.Yaw);
        }

        if (Diving && State.Hatch != null)
        {
            _orbit.Hold(State.Hatch.Position + Vector3.down * 0.6f);
        }
        else if (IsKiller)
        {
            _orbit.Place(avatar, 1.6f * DbtKillerLook.Scale, 3.4f * DbtKillerLook.Scale);
        }
        else
        {
            _orbit.Place(avatar, status == DbtStatus.Downed ? 0.8f : 1.6f, status is DbtStatus.Hooked or DbtStatus.Carried ? 4.2f : 3.4f,
                hidingIn != null ? _props.LockerHolder(Me.Locker) : null);
        }
    }

    private void Glue(PlayerNetworkController avatar)
    {
        _glueBase = null;
        Vector3? anchor = Anchor();
        CharacterController body = avatar ? GameAccess.Controller(avatar.GetComponent<FPScontroller>()) : null;
        if (anchor == null || !avatar)
        {
            if (avatar && _frozenBody && _dropBase is { } origin && MyStatus is DbtStatus.Healthy or DbtStatus.Injured or DbtStatus.Downed)
            {
                Vector3 spot = SafeSpot(origin, avatar.transform.position);
                avatar.transform.position = spot;
                avatar.NONANCLLAIH = spot;
            }

            if (avatar && _frozenBody)
            {
                GameAccess.ResetFall(avatar);
            }

            _dropBase = null;
            Unfreeze();
            Recover(avatar, body);
            return;
        }

        _bodyOffSince = -1f;

        _dropBase = _glueBase;

        if (body && body.enabled)
        {
            body.enabled = false;
            _frozenBody = body;
        }

        avatar.transform.position = anchor.Value;
        avatar.NONANCLLAIH = anchor.Value;
    }

    internal bool Diving => Phase == DbtPhase.Playing && (Me?.Dive ?? 0f) > 0f;

    private bool ThirdPerson => Phase == DbtPhase.Playing && (IsKiller ? _killerCamera : !Spectating && Me != null);

    private Vector3? Anchor()
    {
        if (Phase != DbtPhase.Playing || Me is not { Killer: false } me)
        {
            _vaultUntil = 0f;
            _diveStart = -1f;
            return null;
        }

        if (me.Dive > 0f && State.Hatch != null)
        {
            if (_diveStart < 0f)
            {
                _diveStart = Time.time - me.Dive;
                PlayerNetworkController avatar = GameAccess.LocalAvatar();
                _diveFrom = avatar ? avatar.transform.position : State.Hatch.Position;
            }

            float t = Mathf.Clamp01((Time.time - _diveStart) / DbtHost.DiveSeconds);
            Vector3 lip = State.Hatch.Position + Vector3.up * 0.15f;
            if (t < 0.3f)
            {
                float step = t / 0.3f;
                return Vector3.Lerp(_diveFrom, lip, step) + Vector3.up * Mathf.Sin(step * Mathf.PI) * 0.35f;
            }

            float fall = (t - 0.3f) / 0.7f;
            return lip + Vector3.down * fall * fall * 2.6f;
        }

        if ((DbtStatus)me.Status is not (DbtStatus.Healthy or DbtStatus.Injured))
        {
            _diveStart = -1f;
        }

        if (Time.time < _vaultUntil && (DbtStatus)me.Status is DbtStatus.Healthy or DbtStatus.Injured)
        {
            float t = Mathf.Clamp01((Time.time - _vaultStart) / VaultSeconds);
            return Vector3.Lerp(_vaultFrom, _vaultTo, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.55f);
        }

        if (me.Locker >= 0 && me.Locker < State.Lockers.Count && me.LockerPhase != 0 && (DbtStatus)me.Status is DbtStatus.Healthy or DbtStatus.Injured)
        {
            DbtObjectState locker = State.Lockers[me.Locker];
            Quaternion turn = Quaternion.Euler(0f, locker.Yaw, 0f);
            Vector3 inside = locker.Position + turn * new Vector3(0f, 0.02f, 0.02f);
            Vector3 front = locker.Position + turn * Vector3.forward * DbtHost.LockerFront;
            float t = 1f - Mathf.Clamp01((me.LockerLeft - (Time.time - _received)) / Mathf.Max(0.01f, me.LockerSpan));
            _glueBase = front;
            return me.LockerPhase switch
            {
                1 => Vector3.Lerp(front, inside, t),
                3 => Vector3.Lerp(inside, front, t),
                _ => inside
            };
        }

        if ((DbtStatus)me.Status == DbtStatus.Carried)
        {
            Transform carrier = Body(me.Carrier);
            if (!carrier)
            {
                return null;
            }

            _glueBase = carrier.position;
            return carrier.position + Vector3.up * DbtKillerLook.CarryHeight - carrier.forward * 0.45f;
        }

        if ((DbtStatus)me.Status == DbtStatus.Hooked && me.Hook >= 0 && me.Hook < State.Hooks.Count)
        {
            DbtObjectState hook = State.Hooks[me.Hook];
            _glueBase = hook.Position;
            return hook.Position + Quaternion.Euler(0f, hook.Yaw, 0f) * new Vector3(0f, 0.55f, 0.75f);
        }

        return null;
    }

    private int PickGenerator(PlayerNetworkController avatar)
    {
        Camera camera = Camera;
        if (!camera)
        {
            return -1;
        }

        Transform eye = camera.transform;
        int best = -1;
        float closest = 20f;
        for (int index = 0; index < State.Generators.Count; index++)
        {
            DbtObjectState generator = State.Generators[index];
            if (generator.Progress >= 1f || Vector3.Distance(generator.Position, avatar.transform.position) < 8f)
            {
                continue;
            }

            float angle = Vector3.Angle(eye.forward, generator.Position + Vector3.up - eye.position);
            if (angle < closest)
            {
                closest = angle;
                best = index;
            }
        }

        return best;
    }

    private static Vector3 SafeSpot(Vector3 origin, Vector3 wanted)
    {
        Vector3 from = origin + Vector3.up;
        Vector3 flat = new Vector3(wanted.x, from.y, wanted.z) - from;
        Vector3 spot = from + flat;
        float length = flat.magnitude;
        if (length > 0.01f && Physics.SphereCast(from, 0.4f, flat / length, out RaycastHit wall, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            spot = from + flat / length * Mathf.Max(0f, wall.distance - 0.05f);
        }

        if (Physics.Raycast(spot, Vector3.down, out RaycastHit ground, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            return ground.point + Vector3.up * 0.05f;
        }

        return origin + Vector3.up * 0.05f;
    }

    // Outside lockers, carries, hooks, vaults and hatch dives nothing in the mode should hold the player's body. A
    // character controller left disabled there (switched off while the mode froze another body, or by the game)
    // leaves the player unable to walk, so it is switched back on after half a second.
    private void Recover(PlayerNetworkController avatar, CharacterController body)
    {
        if (!avatar || !body || body.enabled || Phase != DbtPhase.Playing || MyStatus is not (DbtStatus.Healthy or DbtStatus.Injured or DbtStatus.Downed))
        {
            _bodyOffSince = -1f;
            return;
        }

        if (_bodyOffSince < 0f)
        {
            _bodyOffSince = Time.time;
            return;
        }

        if (Time.time - _bodyOffSince >= 0.5f)
        {
            _bodyOffSince = -1f;
            body.enabled = true;
            GameAccess.ResetFall(avatar);
            MelonLoader.MelonLogger.Msg("Dead By Tubbies: re-enabled a character controller that was left off.");
        }
    }

    private void Unfreeze()
    {
        if (_frozenBody)
        {
            _frozenBody.enabled = true;
        }

        _frozenBody = null;
    }

    private float SpeedFactor()
    {
        if (Phase != DbtPhase.Playing)
        {
            return 1f;
        }

        if (IsKiller)
        {
            if (State.KillerStun > 0f || State.KillerBreak > 0f || State.KillerKick > 0f || State.KillerTravel > 0f)
            {
                return 0f;
            }

            float factor = _killerSpeed;
            if (State.KillerSlow > 0f)
            {
                factor *= 0.45f;
            }
            else if (_lunging && Time.time - _lungeStart > 0.1f)
            {
                factor *= 1.55f;
            }

            if (State.Players.Any(player => player.Carrier == LocalId && !player.Killer))
            {
                factor *= 0.9f;
            }

            return factor;
        }

        if (Me is { Locker: >= 0 })
        {
            return 0f;
        }

        return MyStatus switch
        {
            DbtStatus.Downed => 0.22f,
            DbtStatus.Carried or DbtStatus.Hooked => 0f,
            _ when Me?.Boost > 0f => 1.5f,
            _ when Me?.Task != 0 => 0f,
            _ => 1f
        };
    }

    private void HandleInput(PlayerNetworkController avatar)
    {
        if (Phase != DbtPhase.Playing || !avatar)
        {
            SetHolding(false);
            return;
        }

        if (IsKiller)
        {
            bool carrying = State.Players.Any(player => player.Carrier == LocalId && !player.Killer);
            if (!_lunging && Input.GetMouseButtonDown(0) && Time.time >= _nextAttack && !carrying &&
                State.KillerCooldown <= 0.05f && State.KillerStun <= 0f)
            {
                _lunging = true;
                _lungeStart = Time.time;
            }

            if (_lunging && (State.KillerBreak > 0f || State.KillerKick > 0f || State.KillerTravel > 0f))
            {
                _lunging = false;
            }

            if (_lunging && (!Input.GetMouseButton(0) || Time.time - _lungeStart >= 0.6f || carrying))
            {
                _lunging = false;
                _nextAttack = Time.time + 0.3f;
                Camera camera = GameAccess.ViewCamera();
                _send(Claim(avatar, camera ? camera.transform.forward : avatar.transform.forward));
                _viewModel.Swing();
                _killerLook.Swing();
            }

            bool ready = !carrying && State.KillerStun <= 0f && State.KillerBreak <= 0f && State.KillerKick <= 0f && State.KillerTravel <= 0f && State.KillerPower <= 0f;
            if (ready && Input.GetMouseButton(1))
            {
                TravelAiming = true;
                TravelAim = PickGenerator(avatar);
            }
            else
            {
                if (TravelAiming && ready && TravelAim >= 0 && Input.GetMouseButtonUp(1))
                {
                    _lunging = false;
                    _send(DbtMessage.Travel(TravelAim));
                }

                TravelAiming = false;
                TravelAim = -1;
            }

            if (Input.GetKeyDown(KeyCode.E))
            {
                _send(DbtMessage.Interact());
            }

            return;
        }

        var status = MyStatus;
        bool free = status is DbtStatus.Healthy or DbtStatus.Injured;
        if (Me is { Locker: >= 0 } hidden)
        {
            SetHolding(false);
            Skill.Tick(false, false);
            if (free && hidden.LockerPhase == 2 && Input.GetKeyDown(KeyCode.E) && Time.time >= _nextLocker)
            {
                _nextLocker = Time.time + 0.5f;
                _send(DbtMessage.Locker(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)));
            }

            return;
        }

        if (free && !Skill.Active && Time.time >= _vaultUntil && Time.time >= _nextLocker && Input.GetKeyDown(KeyCode.E) &&
            LockerNear(avatar.transform.position) >= 0 && !TaskNear(avatar.transform.position))
        {
            _nextLocker = Time.time + 0.5f;
            bool moving = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D);
            SetHolding(false);
            _send(DbtMessage.Locker(moving && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))));
            return;
        }

        if (free && !Skill.Active && Time.time >= _vaultUntil && Time.time >= _nextPallet && Input.GetKeyDown(KeyCode.Space))
        {
            Vector3 position = avatar.transform.position;
            DbtObjectState vault = State.Pallets.Where(item => DbtGeometry.Down(item) && DbtGeometry.Across(item, position, DbtGeometry.PalletVaultReach))
                .OrderBy(item => Vector3.Distance(DbtGeometry.Center(item), position)).FirstOrDefault();
            if (vault != null)
            {
                SetHolding(false);
                _vaultFrom = position;
                _vaultTo = DbtGeometry.Beside(vault, position, -DbtGeometry.Side(vault, position), DbtGeometry.PalletWidth * 0.5f + 0.55f);
                _vaultTo.y = position.y;
                _vaultStart = Time.time;
                _vaultUntil = Time.time + VaultSeconds;
                _nextPallet = _vaultUntil + 0.2f;
                DbtAudio.Play3D("pallet_vault", position, 0.8f, 25f);
            }
            else if (State.Pallets.Any(item => DbtGeometry.Upright(item) && DbtGeometry.Across(item, position, DbtGeometry.PalletDropReach)))
            {
                _nextPallet = Time.time + 0.5f;
                _send(DbtMessage.Pallet());
            }
        }

        bool latched = Latch(free);
        SetHolding(free && Time.time >= _vaultUntil && (Input.GetKey(KeyCode.E) || latched));
        bool repairing = Me != null && (DbtTask)Me.Task is DbtTask.Generator or DbtTask.Heal && status is DbtStatus.Healthy or DbtStatus.Injured;
        bool struggling = status == DbtStatus.Hooked && Me?.Stage == 2;
        Skill.Tick(repairing, struggling);
        if (Skill.Resolve(Input.GetKeyDown(KeyCode.Space)) is byte result)
        {
            _send(DbtMessage.Check(result));
        }

        if (status == DbtStatus.Carried)
        {
            int side = Input.GetKeyDown(KeyCode.A) ? -1 : Input.GetKeyDown(KeyCode.D) ? 1 : 0;
            if (side != 0 && side != _lastWiggle)
            {
                _lastWiggle = side;
                _send(DbtMessage.Wiggle(side));
            }
        }
        else
        {
            _lastWiggle = 0;
        }

        if (status == DbtStatus.Hooked && Me?.Stage == 1 && Me.Attempts < 3 && Input.GetKeyDown(KeyCode.E) && Time.time >= _nextAttempt)
        {
            _nextAttempt = Time.time + 1.6f;
            _send(DbtMessage.Attempt());
        }
    }

    internal int LockerNear(Vector3 position, float range = DbtHost.LockerReach)
    {
        int best = -1;
        float closest = range;
        for (int index = 0; index < State.Lockers.Count; index++)
        {
            DbtObjectState locker = State.Lockers[index];
            float distance = Vector3.Distance(locker.Position + Quaternion.Euler(0f, locker.Yaw, 0f) * Vector3.forward * DbtHost.LockerFront, position);
            if (distance <= closest)
            {
                closest = distance;
                best = index;
            }
        }

        return best;
    }

    internal bool TaskNear(Vector3 position)
    {
        DbtSnapshot state = State;
        if (state.Hatch is { Progress: < 0.5f } hatch && Vector3.Distance(hatch.Position, position) <= DbtHost.HatchRange)
        {
            return true;
        }

        foreach (DbtPlayerState player in state.Players.Where(player => !player.Killer && player.Id != LocalId))
        {
            var status = (DbtStatus)player.Status;
            if (status == DbtStatus.Hooked && player.Hook >= 0 && player.Hook < state.Hooks.Count &&
                Vector3.Distance(state.Hooks[player.Hook].Position, position) <= DbtHost.UseRange)
            {
                return true;
            }

            if (status is DbtStatus.Downed or DbtStatus.Injured && player.Locker < 0 && Body(player.Id) is { } body && Vector3.Distance(body.position, position) <= DbtHost.UseRange)
            {
                return true;
            }
        }

        if (state.Powered)
        {
            return state.Gates.Any(gate => gate.Progress < 1f && Vector3.Distance(DbtGeometry.Switch(gate), position) <= DbtHost.GateRange);
        }

        return state.Generators.Any(generator => generator.Progress < 1f && Vector3.Distance(generator.Position, position) <= DbtHost.UseRange);
    }

    private void HideHidden()
    {
        var keep = new HashSet<Renderer>();
        if (Phase == DbtPhase.Playing)
        {
            foreach (DbtPlayerState player in State.Players.Where(player => !player.Killer && player.Id != LocalId && player.LockerPhase == 2 &&
                         !(player.Locker >= 0 && player.Locker < State.Lockers.Count && State.Lockers[player.Locker].Progress >= 0.5f)))
            {
                Transform body = Body(player.Id);
                if (!body)
                {
                    continue;
                }

                foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>())
                {
                    if (_lockerHidden.Contains(renderer))
                    {
                        keep.Add(renderer);
                    }
                    else if (renderer && !renderer.forceRenderingOff)
                    {
                        renderer.forceRenderingOff = true;
                        keep.Add(renderer);
                    }
                }
            }
        }

        foreach (Renderer renderer in _lockerHidden.Where(renderer => renderer && !keep.Contains(renderer)))
        {
            renderer.forceRenderingOff = false;
        }

        _lockerHidden.Clear();
        _lockerHidden.UnionWith(keep);
    }

    internal DbtAuras Auras => _auras;

    internal DbtProps Props => _props;

    private void Heartbeat(PlayerNetworkController avatar)
    {
        if (Phase != DbtPhase.Playing || IsKiller || Spectating || !avatar)
        {
            return;
        }

        Transform killer = Body(State.Killer);
        if (!killer)
        {
            return;
        }

        float distance = Vector3.Distance(avatar.transform.position, killer.position);
        if (distance > TerrorRadius || Time.time < _nextBeat)
        {
            return;
        }

        float closeness = 1f - distance / TerrorRadius;
        string clip = distance < 12f ? "heartbeat_close" : distance < 24f ? "heartbeat_mid" : "heartbeat_far";
        DbtAudio.Play2D(clip, Mathf.Lerp(0.3f, 1f, closeness), Mathf.Lerp(0.95f, 1.08f, closeness));
        _nextBeat = Time.time + Mathf.Lerp(1.15f, 0.42f, closeness);
    }

    internal const float TerrorRadius = 32f;

    private void BlockJump(PlayerNetworkController avatar)
    {
        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        var jumping = controller ? controller.CCMPMFKGFML : null;
        if (jumping == null)
        {
            return;
        }

        if (_jumpController != controller)
        {
            RestoreJump();
            _jumpController = controller;
            _jumpWas = jumping.enabled;
        }

        jumping.enabled = Phase != DbtPhase.Playing && _jumpWas;
    }

    private void RestoreJump()
    {
        if (_jumpController && _jumpController.CCMPMFKGFML != null)
        {
            _jumpController.CCMPMFKGFML.enabled = _jumpWas;
        }

        _jumpController = null;
    }

    private void Nudge(PlayerNetworkController avatar)
    {
        if (Time.time >= _nudgeUntil || !IsKiller)
        {
            return;
        }

        CharacterController body = GameAccess.Controller(avatar.GetComponent<FPScontroller>());
        if (body && body.enabled)
        {
            body.Move(avatar.transform.right * _nudgeSide * 1.3f * Time.deltaTime);
        }
    }

    private bool Latch(bool free)
    {
        bool generator = Me != null && (DbtTask)Me.Task == DbtTask.Generator;
        if (Input.GetKeyDown(KeyCode.E))
        {
            _latched = !(_latched && generator);
            _latchedAt = Time.time;
        }

        if (!free || Time.time < _vaultUntil || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D) ||
            (!generator && Time.time - _latchedAt > 0.5f))
        {
            _latched = false;
        }

        return _latched;
    }

    private void SetHolding(bool holding)
    {
        if (!holding)
        {
            _latched = false;
        }

        if (_holding == holding)
        {
            return;
        }

        _holding = holding;
        _send(DbtMessage.Work(holding));
    }

    private void ApplySpeed(PlayerNetworkController avatar, float factor)
    {
        factor = Mathf.Max(0.05f, factor);
        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        if (!controller || controller.JJCOFCDEKPA == null)
        {
            return;
        }

        var movement = controller.JJCOFCDEKPA;
        if (_speedController != controller)
        {
            RestoreSpeed();
            _speedController = controller;
            _speeds = (movement.WalkSpeedNow, movement.RunSpeedNow, movement.CrouchSpeedNow);
        }

        float walk = _speeds.Walk * factor;
        float run = (MyStatus == DbtStatus.Downed && !IsKiller ? _speeds.Walk : _speeds.Run) * factor;
        float crouch = _speeds.Crouch * factor;
        float limit = DbtAllowance.Allow(Math.Max(walk, Math.Max(run, crouch)) * 1.05f);
        movement.WalkSpeedNow = Mathf.Min(walk, limit);
        movement.RunSpeedNow = Mathf.Min(run, limit);
        movement.CrouchSpeedNow = Mathf.Min(crouch, limit);
    }

    private void RestoreSpeed()
    {
        if (_speedController && _speedController.JJCOFCDEKPA != null)
        {
            var movement = _speedController.JJCOFCDEKPA;
            movement.WalkSpeedNow = _speeds.Walk;
            movement.RunSpeedNow = _speeds.Run;
            movement.CrouchSpeedNow = _speeds.Crouch;
        }

        DbtAllowance.Release();
        _speedController = null;
    }

    private void HideWeapons()
    {
        if (!_weaponCamera)
        {
            GameObject found = GameObject.Find("__Room/TrueCamera/TrueWeaponCamera");
            _weaponCamera = found ? found.GetComponent<Camera>() : null;
        }

        if (_weaponCamera && _weaponCamera.enabled)
        {
            _weaponCamera.enabled = false;
        }
    }

    private void HideGear()
    {
        if (Time.time < _nextGear)
        {
            return;
        }

        _nextGear = Time.time + 0.5f;
        GameAccess.KnifeOnly(GameAccess.LocalAvatar());
        foreach (PlayerNetworkController player in GameAccess.Players())
        {
            Transform root = player.transform;
            foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas && canvas.enabled && canvas.gameObject.name.StartsWith("HUD", StringComparison.Ordinal))
                {
                    canvas.enabled = false;
                    _hiddenHud.Add(canvas);
                }
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer && !renderer.forceRenderingOff && Gear(renderer.transform, root))
                {
                    renderer.forceRenderingOff = true;
                    _hiddenGear.Add(renderer);
                }
            }
        }
    }

    private static bool Gear(Transform item, Transform root)
    {
        if (item.parent && item.parent.name == "MainAnimData")
        {
            return item.name != "Mesh" && item.GetComponent<SkinnedMeshRenderer>();
        }

        for (Transform node = item; node && node != root; node = node.parent)
        {
            if (node.name.StartsWith("DeadByTubbies", StringComparison.Ordinal))
            {
                return false;
            }

            if (node.name is "WeaponManager" or "ThirdPersonWeapons")
            {
                return true;
            }
        }

        return false;
    }

    private void ShowGear()
    {
        foreach (Renderer renderer in _hiddenGear.Where(renderer => renderer))
        {
            renderer.forceRenderingOff = false;
        }

        foreach (Canvas canvas in _hiddenHud.Where(canvas => canvas))
        {
            canvas.enabled = true;
        }

        _hiddenGear.Clear();
        _hiddenHud.Clear();
        _nextGear = 0f;
    }

    private void UpdateKillerLight()
    {
        int owner = Phase == DbtPhase.Playing ? State.Killer : -1;
        Transform killer = owner >= 0 ? Body(owner) : null;
        if (!killer)
        {
            if (_killerLight)
            {
                Object.Destroy(_killerLight.gameObject);
            }

            _killerLight = null;
            _killerLightOwner = -1;
            return;
        }

        if (!_killerLight || _killerLightOwner != owner || _killerLight.transform.parent != killer)
        {
            if (_killerLight)
            {
                Object.Destroy(_killerLight.gameObject);
            }

            var holder = new GameObject("DeadByTubbiesRedStain");
            holder.transform.SetParent(killer, false);
            holder.transform.localPosition = new Vector3(0f, 2.6f, 0.55f);
            holder.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _killerLight = holder.AddComponent<Light>();
            _killerLight.type = LightType.Spot;
            _killerLight.renderMode = LightRenderMode.ForcePixel;
            _killerLight.cookie = StainCookie();
            _killerLight.color = new Color(1f, 0.04f, 0.02f);
            _killerLight.range = 10f;
            _killerLight.spotAngle = 95f;
            _killerLight.intensity = 8f;
            _killerLight.shadows = LightShadows.None;
            _killerLightOwner = owner;
        }

        _killerLight.enabled = !IsKiller;
    }

    private static Texture2D StainCookie()
    {
        if (_stainCookie)
        {
            return _stainCookie;
        }

        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.hideFlags |= HideFlags.DontUnloadUnusedAsset;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float radius = Mathf.Sqrt(u * u + v * v);
                float alpha = Mathf.Clamp01((0.92f - radius) / 0.25f) * Mathf.Clamp01(v / 0.08f) * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(radius));
                texture.SetPixel(x, y, new Color(alpha, alpha, alpha, alpha));
            }
        }

        texture.Apply();
        _stainCookie = texture;
        return texture;
    }

    private void UpdateSpectator()
    {
        List<int> watchable = State.Players
            .Where(player => player.Killer ? player.Id == State.Killer : (DbtStatus)player.Status is not (DbtStatus.Dead or DbtStatus.Escaped))
            .Select(player => player.Id).Where(id => Body(id)).ToList();
        bool active = Spectating && watchable.Count > 0;
        if (active && !_spectator)
        {
            var holder = new GameObject("DeadByTubbiesSpectator");
            Object.DontDestroyOnLoad(holder);
            _spectator = holder.AddComponent<Camera>();
            Camera source = GameAccess.ViewCamera();
            if (source)
            {
                _spectator.cullingMask = source.cullingMask;
                _spectator.depth = source.depth + 5f;
                _spectator.fieldOfView = source.fieldOfView;
            }

            _spectator.depth = Mathf.Max(_spectator.depth, 90f);
            _spectator.nearClipPlane = 0.05f;
            _spectator.enabled = false;
        }

        if (_spectator && _spectator.enabled != active)
        {
            _spectator.enabled = active;
            _nextRagdollCameras = 0f;
        }

        if (active && Time.unscaledTime >= _nextRagdollCameras)
        {
            // Ragdoll cameras only appear when someone dies; a scene-wide search every frame cost FPS while spectating.
            _nextRagdollCameras = Time.unscaledTime + 0.5f;
            foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<RagdollController>()))
            {
                RagdollController ragdoll = found.TryCast<RagdollController>();
                if (!ragdoll)
                {
                    continue;
                }

                foreach (Camera camera in ragdoll.GetComponentsInChildren<Camera>())
                {
                    camera.gameObject.SetActive(false);
                }
            }
        }

        if (!active)
        {
            return;
        }

        if (Input.GetMouseButtonDown(0) || !watchable.Contains(_watching))
        {
            _watching = watchable[(watchable.IndexOf(_watching) + 1) % watchable.Count];
        }

        Transform target = Body(_watching);
        _spectatorYaw += Input.GetAxis("Mouse X") * 3f;
        _spectatorPitch = Mathf.Clamp(_spectatorPitch - Input.GetAxis("Mouse Y") * 3f, -60f, 80f);
        Vector3 head = target.position + Vector3.up * 1.6f;
        Quaternion look = Quaternion.Euler(_spectatorPitch, _spectatorYaw, 0f);
        Vector3 back = -(look * Vector3.forward);
        float reach = SpectatorDistance;
        if (Physics.SphereCast(head, 0.2f, back, out RaycastHit hit, SpectatorDistance, SpectatorMask(), QueryTriggerInteraction.Ignore))
        {
            reach = Mathf.Max(0.3f, hit.distance - 0.1f);
        }

        _spectatorDistance = reach < _spectatorDistance ? reach : Mathf.MoveTowards(_spectatorDistance, reach, Time.unscaledDeltaTime * 6f);
        _spectator.transform.SetPositionAndRotation(head + back * _spectatorDistance, look);
    }

    private int SpectatorMask()
    {
        if (_spectatorMask != 0)
        {
            return _spectatorMask;
        }

        int mask = ~0;
        foreach (string name in new[] { "Player", "Ragdoll" })
        {
            int layer = LayerMask.NameToLayer(name);
            if (layer >= 0)
            {
                mask &= ~(1 << layer);
            }
        }

        _spectatorMask = mask;
        return mask;
    }

    internal bool Orbiting => ThirdPerson;

    internal (string Lower, string Upper)? Pose(PlayerNetworkController player, string lower, float speed)
    {
        bool local = player.IsOwner;
        int id = local ? LocalId : player.OwnerId;
        DbtPlayerState state = State.Players.FirstOrDefault(item => item.Id == id);
        if (state == null || state.Killer)
        {
            return null;
        }

        switch ((DbtStatus)state.Status)
        {
            case DbtStatus.Downed:
                return (speed > 0.3f ? "Prone_Move_Front" : "Prone_Idle", "Prone_Idle");
            case DbtStatus.Carried:
            case DbtStatus.Hooked:
                return ("Idle", null);
            case DbtStatus.Healthy:
            case DbtStatus.Injured:
                break;
            default:
                return null;
        }

        if (!local || !ThirdPerson || lower is "" or "Idle" or "Crouch_Idle" or "Jump_Pose" or "LandFromHeight")
        {
            return null;
        }

        if (lower.StartsWith("Crouch", StringComparison.Ordinal))
        {
            return ("Crouch_Walk", null);
        }

        return (lower.StartsWith("Run", StringComparison.Ordinal) ? "Run" : "Walk_Run", null);
    }

    private DbtMessage Claim(PlayerNetworkController avatar, Vector3 look)
    {
        DbtMessage message = DbtMessage.Attack(look);
        Vector3 origin = avatar.transform.position;
        Vector3 facing = new(look.x, 0f, look.z);
        facing = facing.sqrMagnitude > 0.01f ? facing.normalized : avatar.transform.forward;
        float best = DbtHost.HitRange;
        foreach (DbtPlayerState player in State.Players.Where(player => !player.Killer && player.Locker < 0 && (DbtStatus)player.Status is DbtStatus.Healthy or DbtStatus.Injured))
        {
            Transform body = Body(player.Id);
            if (!body)
            {
                continue;
            }

            Vector3 offset = body.position - origin;
            Vector3 flat = new(offset.x, 0f, offset.z);
            float distance = flat.magnitude;
            if (distance <= best && Mathf.Abs(offset.y) < 2f && (distance < 0.6f || Vector3.Dot(flat / distance, facing) > 0.45f))
            {
                best = distance;
                message.Target = player.Id;
                message.Seen = new[] { origin.x, origin.y, origin.z, body.position.x, body.position.y, body.position.z };
            }
        }

        return message;
    }

    internal Transform Body(int id)
    {
        if (_bots.TryGetValue(id, out var bot) && bot.Root)
        {
            return bot.Root;
        }

        PlayerNetworkController avatar = GameAccess.Avatar(id);
        return avatar ? avatar.transform : null;
    }

    private void UpdateBots()
    {
        var seen = new HashSet<int>();
        foreach (DbtPlayerState player in State.Players.Where(player => player.Bot))
        {
            var status = (DbtStatus)player.Status;
            if (!player.Killer && status is DbtStatus.Dead or DbtStatus.Escaped)
            {
                continue;
            }

            seen.Add(player.Id);
            if (!_bots.TryGetValue(player.Id, out var bot) || !bot.Root)
            {
                bot = BuildBot(player);
                _bots[player.Id] = bot;
            }

            Vector3 position = new(player.X, player.Y, player.Z);
            float yaw = player.Yaw;
            bool live = DbtHost.Live != null && DbtHost.Live.TryBot(player.Id, out position, out yaw);
            if (!live)
            {
                position = Predict(player.Id, position);
            }

            Transform rootTransform = bot.Root;
            rootTransform.position = live || Vector3.Distance(rootTransform.position, position) > 6f
                ? position
                : Vector3.Lerp(rootTransform.position, position, 1f - Mathf.Exp(-Time.deltaTime * 18f));
            rootTransform.rotation = Quaternion.Slerp(rootTransform.rotation, Quaternion.Euler(0f, yaw, 0f), live ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 12f));
            bool lying = !player.Killer && status is DbtStatus.Downed or DbtStatus.Carried;
            bot.Visual.localRotation = lying ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.identity;
            bot.Visual.localPosition = lying ? new Vector3(0f, 0.35f, -0.9f) : Vector3.zero;
        }

        foreach (int id in _bots.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            if (_bots[id].Root)
            {
                Object.Destroy(_bots[id].Root.gameObject);
            }

            _bots.Remove(id);
            _botTracks.Remove(id);
        }
    }

    private Vector3 Predict(int id, Vector3 reported)
    {
        if (!_botTracks.TryGetValue(id, out var track) || (reported - track.Position).sqrMagnitude > 36f)
        {
            _botTracks[id] = (reported, _received, Vector3.zero);
            return reported;
        }

        if (reported != track.Position)
        {
            float span = Mathf.Max(0.05f, _received - track.Time);
            track = (reported, _received, (reported - track.Position) / span);
            _botTracks[id] = track;
        }

        float ahead = Mathf.Clamp(Time.time - track.Time, 0f, 0.3f);
        return track.Position + new Vector3(track.Velocity.x, 0f, track.Velocity.z) * ahead;
    }

    private static (Transform Root, Transform Visual) BuildBot(DbtPlayerState player)
    {
        var holder = new GameObject("DeadByTubbiesBot " + player.Name);
        var visual = new GameObject("Visual");
        visual.transform.SetParent(holder.transform, false);
        Color body = player.Killer ? new Color(0.35f, 0.05f, 0.08f) : new Color(0.3f, 0.55f, 0.95f);
        BotPart(PrimitiveType.Capsule, visual.transform, new Vector3(0f, 0.95f, 0f), new Vector3(0.7f, 0.9f, 0.6f), body);
        BotPart(PrimitiveType.Sphere, visual.transform, new Vector3(0f, 2f, 0f), Vector3.one * 0.55f, body);
        BotPart(PrimitiveType.Cube, visual.transform, new Vector3(0f, 2f, 0.24f), new Vector3(0.36f, 0.24f, 0.1f), new Color(0.95f, 0.9f, 0.8f));
        BotPart(PrimitiveType.Cylinder, visual.transform, new Vector3(0f, 2.45f, 0f), new Vector3(0.05f, 0.18f, 0.05f), body);
        if (player.Killer)
        {
            BotPart(PrimitiveType.Sphere, visual.transform, new Vector3(-0.09f, 2.05f, 0.29f), Vector3.one * 0.07f, new Color(1f, 0.1f, 0.05f));
            BotPart(PrimitiveType.Sphere, visual.transform, new Vector3(0.09f, 2.05f, 0.29f), Vector3.one * 0.07f, new Color(1f, 0.1f, 0.05f));
        }

        return (holder.transform, visual.transform);
    }

    private static void BotPart(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        Object.Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        _shader ??= Shader.Find("Standard");
        part.GetComponent<Renderer>().material = new Material(_shader) { color = color };
    }

    internal string WatchingName => Spectating ? State.Players.FirstOrDefault(player => player.Id == _watching)?.Name : null;

    internal Camera Camera => _spectator && _spectator.enabled ? _spectator : _orbit.Camera ? _orbit.Camera : GameAccess.ViewCamera();

    internal IReadOnlyList<(Vector3 Position, float Until, string Kind)> Noises => _effects.Noises;

    internal void Leave()
    {
        SetHolding(false);
        Unfreeze();
        RestoreSpeed();
        LowerEye();
        _auras.Clear();
        foreach (Renderer renderer in _lockerHidden.Where(renderer => renderer))
        {
            renderer.forceRenderingOff = false;
        }

        _lockerHidden.Clear();
        _props.Clear();
        foreach (var bot in _bots.Values.Where(bot => bot.Root))
        {
            Object.Destroy(bot.Root.gameObject);
        }

        _bots.Clear();
        _botTracks.Clear();
        ShowGear();
        DbtFences.Clear();
        if (_killerLight)
        {
            Object.Destroy(_killerLight.gameObject);
        }

        if (_spectator)
        {
            Object.Destroy(_spectator.gameObject);
        }

        _orbit.Destroy();
        _marks.Clear();
        _effects.Clear();
        _soundscape.Clear();
        _killerLook.Release();
        _viewModel.Release();
        RestoreJump();
        _atmosphere.Restore();
        DbtAudio.Release();

        if (_weaponCamera)
        {
            _weaponCamera.enabled = true;
        }
    }
}
