using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using UnityEngine;

namespace Crusher;

internal sealed class CrSettings
{
    public string Profile = "Random";
    public float RoundSeconds = 1200f;
    public float HealthScale = 1f;
    public int MinPlayers = 2;
    public float CritEvery = 55f;
    public float CritLength = 5f;
    public bool Competition;
}

internal sealed class CrHost
{
    internal const float CountdownSeconds = 10f;
    internal const float EndSeconds = 8f;
    internal const float WrathCooldown = 30f;
    internal const float ShatterCooldown = 15f;
    internal const float SwordShare = 0.4f;
    internal const float SwordReach = 5f;
    internal const float SwordArc = 75f;
    internal const float SwordSlack = 3f;
    internal const float Rewind = 0.5f;
    internal const float WrathWave = 0.7f;
    internal const float WrathRadius = 7f;
    internal const float ChargeShare = 0.55f;
    internal const float StompShare = 0.4f;
    internal const float ShatterRadius = 9f;
    internal const float WallShare = 0.15f;
    internal const float MiniCrit = 2f;
    internal const float FullCrit = 5f;
    internal const float BreakReach = 16f;
    internal const int BreakLimit = 14;
    internal const int CollapseLimit = 24;
    internal const float CollapseDelay = 0.25f;

    private readonly CrSettings _settings;
    private readonly System.Random _random = new();
    private readonly Dictionary<int, string> _names = new();
    private readonly Dictionary<int, PlayerNetworkController> _avatars = new();
    private readonly HashSet<int> _participants = new();
    private readonly HashSet<int> _dead = new();
    private readonly Dictionary<int, float> _randomCritUntil = new();
    private readonly Dictionary<int, float> _nextRandomCrit = new();
    private readonly Dictionary<int, float> _dealt = new();
    private readonly Dictionary<int, float> _wallUntil = new();
    private readonly Dictionary<int, float> _stompAt = new();
    private readonly Dictionary<int, float> _slashAt = new();
    private readonly HashSet<int> _charged = new();
    private readonly HashSet<int> _broken = new();
    private readonly List<(float At, List<int> Pieces)> _collapse = new();
    private readonly Dictionary<int, byte> _teams = new();
    private readonly Dictionary<int, List<(float At, Vector3 Position)>> _trail = new();
    private readonly Dictionary<int, string> _native = new();
    private NetworkManager _manager;
    private float _nextConsole;
    private int _kills;
    private CrPhase _phase;
    private float _phaseEnds;
    private float _nextBroadcast;
    private const float RubbleInterval = 1f;
    private const float MinBroadcastGap = 0.1f;
    private float _rubbleAt;
    private int _rubbleClients = -1;
    private float _lastBroadcast = float.MinValue;
    private int _round;
    private int _crusher = -1;
    private int _lastCrusher = -1;
    private string _profile = CrProfiles.KingFrost;
    private readonly Dictionary<string, List<float>> _tracks = new(StringComparer.Ordinal);
    private int _music;
    private int _musicSeq;
    private float _musicStart;
    private float _musicLength;
    private float _hp;
    private float _maxHp;
    private float _wrathAt;
    private float _wrathCalled = -1f;
    private float _shatterAt;
    private bool _dashing;
    private bool _preparing;
    private CrWinner _winner;
    private (Vector3 Center, int Target)? _wave;
    private int? _slay;

    internal CrHost(CrSettings settings)
    {
        _settings = settings;
    }

    internal CrPhase Phase => _phase;

    internal int Crusher => _crusher;

    internal string Skip()
    {
        switch (_phase)
        {
            case CrPhase.Waiting:
            case CrPhase.Countdown:
                if (_names.Count > 0)
                {
                    StartRound();
                    return "round started";
                }

                return "nobody here";
            case CrPhase.Playing:
                End(CrWinner.Players);
                return "round ended";
            default:
                _phaseEnds = Time.time;
                return "phase " + _phase;
        }
    }

    internal string Force(int crusher)
    {
        _lastCrusher = -1;
        if (!_names.ContainsKey(crusher))
        {
            return "unknown id " + crusher;
        }

        StartRound(crusher);
        return "crusher " + crusher;
    }

    internal void Update(NetworkManager manager)
    {
        _manager = manager;
        Roster(manager);
        Track(Time.time);
        float now = Time.time;
        if (now >= _nextConsole)
        {
            _nextConsole = now + 1f;
            try
            {
                RemoveConsole();
            }
            catch (Exception exception)
            {
                _nextConsole = now + 30f;
                MelonLoader.MelonLogger.Warning("Crusher console removal failed: " + exception.Message);
            }
        }

        if (_slay is { } slayer)
        {
            _slay = null;
            if (Alive(_crusher) is { } boss)
            {
                GameAccess.Hurt(boss, GameAccess.KillAmount, slayer >= 0 ? GameAccess.Info(slayer) : null);
            }
        }

        int needed = Math.Max(1, _settings.MinPlayers);
        switch (_phase)
        {
            case CrPhase.Waiting:
                if (_names.Count >= needed)
                {
                    _phase = CrPhase.Countdown;
                    _phaseEnds = now + CountdownSeconds;
                    _nextBroadcast = 0f;
                }

                break;
            case CrPhase.Countdown:
                if (_names.Count < needed)
                {
                    _phase = CrPhase.Waiting;
                    _nextBroadcast = 0f;
                }
                else if (now >= _phaseEnds)
                {
                    StartRound();
                }

                break;
            case CrPhase.Playing:
                Play(now);
                Collapse(now);
                break;
            case CrPhase.Ended:
                if (now >= _phaseEnds)
                {
                    Reset();
                }

                break;
        }

        Music(now);
        if (now >= _nextBroadcast && now - _lastBroadcast >= MinBroadcastGap)
        {
            Broadcast(now);
        }
    }

    private void Music(float now)
    {
        if (_phase != CrPhase.Playing)
        {
            _music = 0;
            return;
        }

        if (_music > 0 && now < _musicStart + _musicLength)
        {
            return;
        }

        if (!_tracks.TryGetValue(_profile, out List<float> lengths))
        {
            lengths = new List<float>();
            for (int index = 1; CrAssets.Music(_profile + "_" + index) is { } clip && clip; index++)
            {
                lengths.Add(clip.length);
            }

            _tracks[_profile] = lengths;
        }

        if (lengths.Count == 0)
        {
            _music = 0;
            return;
        }

        int pick = _random.Next(lengths.Count - (_music > 0 && lengths.Count > 1 ? 1 : 0));
        if (_music > 0 && lengths.Count > 1 && pick >= _music - 1)
        {
            pick++;
        }

        _music = pick + 1;
        _musicLength = Mathf.Max(1f, lengths[pick]);
        _musicStart = now;
        _musicSeq++;
        _nextBroadcast = 0f;
    }

    internal float Filter(PlayerDamage victim, PlayerInfo attackerInfo, float amount)
    {
        int target = victim.OwnerId;
        int attacker = attackerInfo ? attackerInfo.OwnerId : -1;
        if (_phase != CrPhase.Playing)
        {
            return attacker >= 0 && attacker != target ? 0f : amount;
        }

        float max = GameAccess.MaxHealth(victim);
        if (target == _crusher)
        {
            if (attacker == _crusher || amount >= 500f)
            {
                if (amount >= 500f)
                {
                    Rescue();
                }

                return 0f;
            }

            float factor = Crit(attacker);
            if (_dashing)
            {
                factor *= 0.5f;
            }

            float dealt = amount * factor;
            _hp -= dealt;
            if (attacker >= 0)
            {
                _dealt[attacker] = (_dealt.TryGetValue(attacker, out float before) ? before : 0f) + dealt;
            }

            if (factor > 1f && _avatars.TryGetValue(_crusher, out PlayerNetworkController boss) && boss)
            {
                Event(factor >= FullCrit ? "crit" : "minicrit", attacker, boss.transform.position + Vector3.up * 3f, dealt);
            }

            _nextBroadcast = Mathf.Min(_nextBroadcast, Time.time + 0.05f);
            if (_hp <= 0f)
            {
                _hp = 0f;
                _slay = attacker;
                End(Slain(attacker), false);
            }

            return 0f;
        }

        if (attacker == _crusher && _participants.Contains(target))
        {
            return 0f;
        }

        if (attacker >= 0 && attacker != target && (Team(attacker) == CrTeam.None || Team(target) == CrTeam.None || Team(attacker) == Team(target) || (!_settings.Competition && attacker != _crusher && target != _crusher)))
        {
            return 0f;
        }

        return amount;
    }

    internal void Receive(int id, CrMessage message)
    {
        if (message.Kind != "intent" || _phase != CrPhase.Playing)
        {
            return;
        }

        float now = Time.time;
        if (id == _crusher)
        {
            PlayerNetworkController boss = Alive(_crusher);
            switch (message.Action)
            {
                case "prep":
                    _preparing = message.Live;
                    Event(message.Live ? "prep" : "unprep", id, message.Point);
                    break;
                case "dash":
                    _dashing = message.Live;
                    _preparing = false;
                    if (message.Live)
                    {
                        _charged.Clear();
                    }

                    Event(message.Live ? "dash" : "undash", id, message.Point, message.A);
                    break;
                case "charge_hit" when boss && !_charged.Contains(message.Target):
                    ChargeHit(boss, message.Target, message.A, message.Point);
                    break;
                case "stomp" when boss:
                    Stomp(boss, message.Target, message.A, message.Point);
                    break;
                case "slash" when boss:
                    Slash(boss, message.Target, message.Point);
                    break;
                case "shatter" when boss && now >= _shatterAt:
                    Shatter(boss, message.Point, message.A);
                    break;
                case "break" when boss && message.Pieces != null:
                    Demolish(boss, message.Point, message.A, message.Pieces);
                    break;
                case "superjump":
                case "slam":
                case "swing":
                case "land":
                case "touchdown":
                    Event(message.Action, id, message.Point, message.A);
                    break;
            }

            return;
        }

        if (message.Action == "wallhit" && _wallUntil.TryGetValue(id, out float until) && now <= until)
        {
            _wallUntil.Remove(id);
            PlayerNetworkController victim = Alive(id);
            if (victim)
            {
                float speed = Mathf.Clamp(message.A / 20f, 0.5f, 1.5f);
                GameAccess.Hurt(victim, GameAccess.MaxHealth(GameAccess.Damage(victim)) * WallShare * speed, null);
                Event("wallhit", id, victim.transform.position + Vector3.up, speed);
                Rubble(victim.transform.position + Vector3.up, 2.5f, 12f * speed, 2);
            }
        }
    }

    private void Demolish(PlayerNetworkController boss, Vector3 point, float power, List<int> pieces)
    {
        if (Vector3.Distance(point, boss.transform.position) > BreakReach)
        {
            return;
        }

        List<int> accepted = pieces.Distinct().Take(BreakLimit)
            .Where(id => !_broken.Contains(id) && CrDestruction.Valid(id) && Vector3.Distance(CrDestruction.Center(id), point) <= BreakReach)
            .ToList();
        Confirm(point, Mathf.Clamp(power, 0f, 30f), accepted);
    }

    private void Rubble(Vector3 point, float radius, float power, int max) =>
        Confirm(point, power, CrDestruction.Near(point, radius, max * 2).Where(id => !_broken.Contains(id)).Take(max).ToList());

    private void Confirm(Vector3 point, float power, List<int> pieces)
    {
        if (pieces.Count == 0 || !_manager)
        {
            return;
        }

        _broken.UnionWith(pieces);
        CrChannel.ToAll(_manager, CrMessage.Demolish(point, power, pieces, false, _crusher));
        _collapse.Add((Time.time + CollapseDelay, pieces));
    }

    private void Collapse(float now)
    {
        for (int i = 0; i < _collapse.Count; i++)
        {
            if (now < _collapse[i].At)
            {
                continue;
            }

            List<int> fallen = _collapse[i].Pieces;
            _collapse.RemoveAt(i);
            List<int> unsupported = CrDestruction.Unsupported(fallen, _broken);
            List<int> falling = unsupported.Take(CollapseLimit).ToList();
            if (unsupported.Count > CollapseLimit)
            {
                _collapse.Add((now + CollapseDelay, fallen));
            }

            if (falling.Count > 0)
            {
                Vector3 center = falling.Aggregate(Vector3.zero, (sum, id) => sum + CrDestruction.Center(id)) / falling.Count;
                Confirm(center + Vector3.up * 3f, 0f, falling);
            }

            return;
        }
    }

    private void ChargeHit(PlayerNetworkController boss, int target, float travelled, Vector3 point)
    {
        PlayerNetworkController victim = Victim(target);
        if (!victim)
        {
            return;
        }

        Vector3 origin = Claim(_crusher, point, 12f);
        Vector3 struck = Closest(target, origin);
        if (Vector3.Distance(struck, origin) > 7f)
        {
            return;
        }

        _charged.Add(target);
        float falloff = Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(6f, 30f, travelled));
        float max = GameAccess.MaxHealth(GameAccess.Damage(victim));
        Vector3 push = Flat(victim.transform.position - origin, boss.transform.forward);
        Knock(target, push * 24f + Vector3.up * 7f, 1.2f);
        GameAccess.Hurt(victim, max * ChargeShare * falloff, null);
        Event("charge_hit", _crusher, victim.transform.position + Vector3.up, falloff, target);
    }

    private void Slash(PlayerNetworkController boss, int target, Vector3 point)
    {
        PlayerNetworkController victim = Victim(target);
        float now = Time.time;
        if (!victim || (_slashAt.TryGetValue(target, out float last) && now - last < 0.3f))
        {
            return;
        }

        Vector3 struck = Claim(target, point, 3f);
        Vector3 offset = struck - Closest(_crusher, struck);
        offset.y = 0f;
        if (offset.magnitude > SwordReach + SwordSlack)
        {
            return;
        }

        _slashAt[target] = now;
        if (now >= _wrathAt)
        {
            _wrathAt = now + WrathCooldown;
            _wave = (struck, target);
            _nextBroadcast = 0f;
            return;
        }

        GameAccess.Hurt(victim, GameAccess.MaxHealth(GameAccess.Damage(victim)) * SwordShare, GameAccess.Info(_crusher));
        Event("sword_hit", _crusher, struck + Vector3.up, 0f, target);
    }

    private void Stomp(PlayerNetworkController boss, int target, float speed, Vector3 point)
    {
        PlayerNetworkController victim = Victim(target);
        float now = Time.time;
        if (!victim || (_stompAt.TryGetValue(target, out float last) && now - last < 0.6f))
        {
            return;
        }

        Vector3 feet = Claim(_crusher, point, 10f);
        Vector3 offset = feet - Closest(target, feet);
        if (new Vector2(offset.x, offset.z).magnitude > 3.5f || offset.y < -1f || offset.y > 5f)
        {
            return;
        }

        _stompAt[target] = now;
        float scale = Mathf.Clamp(speed / 18f, 0.75f, 1.75f);
        GameAccess.Hurt(victim, GameAccess.MaxHealth(GameAccess.Damage(victim)) * StompShare * scale, null);
        Event("stomp", _crusher, victim.transform.position + Vector3.up * 1.8f, scale, target);
    }

    private void Shatter(PlayerNetworkController boss, Vector3 point, float speed)
    {
        point = Claim(_crusher, point, 10f);
        _shatterAt = Time.time + ShatterCooldown - 0.5f;
        float power = Mathf.Clamp(speed / 30f, 0.6f, 1.2f);
        foreach (int id in _participants.ToList())
        {
            PlayerNetworkController victim = Victim(id);
            if (!victim)
            {
                continue;
            }

            Vector3 at = Closest(id, point);
            float distance = Vector3.Distance(at, point);
            if (distance > ShatterRadius || Mathf.Abs(at.y - point.y) > 4f)
            {
                continue;
            }

            float share = Mathf.Lerp(0.6f, 0.1f, distance / ShatterRadius) * power;
            Vector3 push = Flat(at - point, Vector3.forward);
            Knock(id, push * Mathf.Lerp(16f, 6f, distance / ShatterRadius) + Vector3.up * 8f, 0f);
            GameAccess.Hurt(victim, GameAccess.MaxHealth(GameAccess.Damage(victim)) * share, null);
        }

        Event("shatter", _crusher, point, power);
    }

    private void Wrath(Vector3 center, int target)
    {
        if (Victim(target) is { } struck)
        {
            GameAccess.Hurt(struck, GameAccess.KillAmount, GameAccess.Info(_crusher));
        }

        foreach (int id in _participants.ToList())
        {
            PlayerNetworkController other = id == target ? null : Victim(id);
            if (!other)
            {
                continue;
            }

            Vector3 at = Closest(id, center);
            float distance = Vector3.Distance(at, center);
            if (distance > WrathRadius)
            {
                continue;
            }

            float share = WrathWave * (1f - distance / WrathRadius);
            Knock(id, Flat(at - center, Vector3.forward) * 12f + Vector3.up * 6f, 0f);
            GameAccess.Hurt(other, GameAccess.MaxHealth(GameAccess.Damage(other)) * share, null);
        }

        Event("wrath_hit", _crusher, center + Vector3.up, 1f, target);
        Rubble(center + Vector3.up, 6f, 16f, 10);
    }

    private void Knock(int id, Vector3 velocity, float wallWindow)
    {
        if (wallWindow > 0f)
        {
            _wallUntil[id] = Time.time + wallWindow;
        }

        CrChannel.ToClient(_manager, CrMessage.Knock(velocity, wallWindow), id);
    }

    private static Vector3 Flat(Vector3 direction, Vector3 fallback)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f)
        {
            direction = fallback;
            direction.y = 0f;
        }

        return direction.sqrMagnitude < 0.0001f ? Vector3.forward : direction.normalized;
    }

    private void Track(float now)
    {
        foreach (var (id, avatar) in _avatars)
        {
            if (!avatar)
            {
                continue;
            }

            if (!_trail.TryGetValue(id, out var trail))
            {
                _trail[id] = trail = new List<(float At, Vector3 Position)>();
            }

            trail.Add((now, avatar.transform.position));
            int stale = trail.FindIndex(entry => now - entry.At <= Rewind);
            if (stale > 0)
            {
                trail.RemoveRange(0, stale);
            }
        }

        foreach (int id in _trail.Keys.Where(id => !_avatars.ContainsKey(id)).ToList())
        {
            _trail.Remove(id);
        }
    }

    private Vector3 Closest(int id, Vector3 point)
    {
        Vector3 best = _avatars.TryGetValue(id, out PlayerNetworkController avatar) && avatar ? avatar.transform.position : point;
        if (!_trail.TryGetValue(id, out var trail))
        {
            return best;
        }

        float nearest = (best - point).sqrMagnitude;
        foreach ((float _, Vector3 position) in trail)
        {
            float distance = (position - point).sqrMagnitude;
            if (distance < nearest)
            {
                nearest = distance;
                best = position;
            }
        }

        return best;
    }

    private Vector3 Claim(int id, Vector3 point, float tolerance)
    {
        Vector3 known = Closest(id, point);
        return Vector3.Distance(known, point) <= tolerance ? point : known;
    }

    private PlayerNetworkController Victim(int id) =>
        _participants.Contains(id) && !_dead.Contains(id) ? Alive(id) : null;

    private PlayerNetworkController Alive(int id) =>
        _avatars.TryGetValue(id, out PlayerNetworkController avatar) && avatar && GameAccess.Alive(avatar) ? avatar : null;

    private float Crit(int attacker)
    {
        return CritTier(attacker, Time.time) switch
        {
            2 => FullCrit,
            1 => MiniCrit,
            _ => 1f
        };
    }

    private byte CritTier(int id, float now)
    {
        if (!_participants.Contains(id) || _dead.Contains(id))
        {
            return 0;
        }

        int mates = Mates(id);
        if (mates <= 1 || (_randomCritUntil.TryGetValue(id, out float until) && now < until))
        {
            return 2;
        }

        return mates <= 3 ? (byte)1 : (byte)0;
    }

    private int Mates(int id)
    {
        byte team = Team(id);
        return _participants.Count(p => !_dead.Contains(p) && Team(p) == team);
    }

    private byte Team(int id) => id == _crusher ? CrTeam.Crusher : _teams.TryGetValue(id, out byte team) ? team : CrTeam.None;

    private float TeamScore(byte team) =>
        _maxHp <= 0f ? 0f : _participants.Where(id => Team(id) == team).Sum(id => _dealt.TryGetValue(id, out float dealt) ? dealt : 0f) / _maxHp * 100f;

    private float CrusherScore => _kills * 100f / Math.Max(1, _participants.Count);

    private CrWinner Slain(int attacker)
    {
        if (!_settings.Competition)
        {
            return CrWinner.Players;
        }

        return Team(attacker) switch
        {
            CrTeam.A => CrWinner.TeamA,
            CrTeam.B => CrWinner.TeamB,
            _ => Leader(false)
        };
    }

    private CrWinner Leader(bool crusherCounts)
    {
        float a = TeamScore(CrTeam.A);
        float b = TeamScore(CrTeam.B);
        if (crusherCounts && CrusherScore >= Math.Max(a, b))
        {
            return CrWinner.Crusher;
        }

        return a > b ? CrWinner.TeamA : b > a ? CrWinner.TeamB : CrWinner.Players;
    }

    private static void RemoveConsole()
    {
        foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.Of<Volume>()))
        {
            Volume volume = found.TryCast<Volume>();
            if (volume && volume.IsServerInitialized && volume.NetworkObject)
            {
                volume.NetworkObject.Despawn(new Il2CppSystem.Nullable<Il2CppFishNet.Object.DespawnType>());
            }
        }
    }

    internal void Release()
    {
        NativeTeams(false);
    }

    private void NativeTeams(bool active)
    {
        foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.Of<PlayerInfo>()))
        {
            PlayerInfo info = found.TryCast<PlayerInfo>();
            var sync = info ? info.DCFPFEGFDHG : null;
            if (sync == null)
            {
                continue;
            }

            int id = info.OwnerId;
            byte team = active ? Team(id) : CrTeam.None;
            string wanted = team switch
            {
                CrTeam.A => "Team A",
                CrTeam.B => "Team B",
                CrTeam.Crusher => "Team C",
                _ => null
            };

            if (wanted != null)
            {
                if (!_native.ContainsKey(id))
                {
                    _native[id] = sync.Value;
                }

                if (sync.Value != wanted)
                {
                    sync.Value = wanted;
                }
            }
            else if (_native.TryGetValue(id, out string original))
            {
                if (sync.Value != original)
                {
                    sync.Value = string.IsNullOrEmpty(original) || original == "Team C" ? "Team A" : original;
                }

                _native.Remove(id);
            }
        }
    }

    private void Roster(NetworkManager manager)
    {
        _names.Clear();
        _avatars.Clear();
        List<PlayerNetworkController> players = GameAccess.Players().ToList();
        foreach (NetworkConnection connection in manager.ServerManager.Clients.Values)
        {
            if (connection == null || !connection.IsAuthenticated)
            {
                continue;
            }

            int id = connection.ClientId;
            PlayerNetworkController any = players.FirstOrDefault(player => player.OwnerId == id);
            if (!any && !_participants.Contains(id) && id != _crusher)
            {
                continue;
            }

            string name = any ? GameAccess.Name(any) : "";
            _names[id] = string.IsNullOrWhiteSpace(name) ? "Player " + id : name;
            PlayerNetworkController alive = players.FirstOrDefault(player => player.OwnerId == id && GameAccess.Alive(player));
            if (alive)
            {
                _avatars[id] = alive;
            }
        }
    }

    private void StartRound(int forced = -1)
    {
        List<int> ids = _names.Keys.ToList();
        if (ids.Count == 0)
        {
            return;
        }

        List<int> pool = ids.Count > 1 ? ids.Where(id => id != _lastCrusher).ToList() : ids;
        _crusher = forced >= 0 ? forced : pool[_random.Next(pool.Count)];
        _lastCrusher = _crusher;
        _profile = CrProfiles.Pick(_settings.Profile, _random);
        _participants.Clear();
        _dead.Clear();
        _dealt.Clear();
        _randomCritUntil.Clear();
        _nextRandomCrit.Clear();
        _wallUntil.Clear();
        _stompAt.Clear();
        _slashAt.Clear();
        _trail.Clear();
        _charged.Clear();
        _broken.Clear();
        _collapse.Clear();
        _teams.Clear();
        _kills = 0;
        List<int> runners = ids.Where(id => id != _crusher).OrderBy(_ => _random.Next()).ToList();
        byte first = _random.Next(2) == 0 ? CrTeam.A : CrTeam.B;
        for (int i = 0; i < runners.Count; i++)
        {
            int id = runners[i];
            _participants.Add(id);
            _teams[id] = i % 2 == 0 ? first : (byte)(CrTeam.A + CrTeam.B - first);
            _nextRandomCrit[id] = Time.time + NextCritDelay();
        }

        int n = Math.Max(1, _participants.Count);
        double raw = Math.Pow((760.8 + n) * (n - 1), 1.0341) + 2046.0;
        _maxHp = Mathf.Round((float)(raw * 0.57 * 15.0 * _settings.HealthScale));
        _hp = _maxHp;
        _wrathAt = Time.time + WrathCooldown;
        _shatterAt = 0f;
        _dashing = false;
        _preparing = false;
        _winner = CrWinner.None;
        _round++;
        _phase = CrPhase.Playing;
        _phaseEnds = Time.time + _settings.RoundSeconds;

        List<Vector3> spots = GameAccess.SpawnPoints();
        Vector3 center = Vector3.zero;
        int placed = 0;
        foreach (int id in _participants)
        {
            if (spots.Count > 0)
            {
                Vector3 spot = spots[_random.Next(spots.Count)];
                center += spot;
                placed++;
                CrChannel.ToClient(_manager, CrMessage.Teleport(spot + Vector3.up * 0.2f, (float)_random.NextDouble() * 360f), id);
            }

            Heal(id);
        }

        if (spots.Count > 0)
        {
            center = placed > 0 ? center / placed : spots[0];
            Vector3 far = spots.OrderByDescending(spot => (spot - center).sqrMagnitude).First();
            Vector3 face = center - far;
            CrChannel.ToClient(_manager, CrMessage.Teleport(far + Vector3.up * 0.2f, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg), _crusher);
        }

        Heal(_crusher);
        Event("round_start", _crusher, Vector3.zero, (float)_random.NextDouble());
        _nextBroadcast = 0f;
    }

    private void Heal(int id)
    {
        PlayerNetworkController avatar = Alive(id);
        if (!avatar)
        {
            return;
        }

        float max = GameAccess.MaxHealth(GameAccess.Damage(avatar));
        GameAccess.SetHealth(avatar, max);
        CrChannel.ToClient(_manager, CrMessage.Heal(max), id);
    }

    private void Rescue()
    {
        List<Vector3> spots = GameAccess.SpawnPoints();
        if (spots.Count > 0)
        {
            CrChannel.ToClient(_manager, CrMessage.Teleport(spots[_random.Next(spots.Count)] + Vector3.up * 0.2f, 0f), _crusher);
        }
    }

    private float NextCritDelay()
    {
        float every = Mathf.Max(5f, _settings.CritEvery);
        return every * (0.7f + (float)_random.NextDouble() * 0.6f);
    }

    private void Play(float now)
    {
        if (_wave is { } wave)
        {
            _wave = null;
            Wrath(wave.Center, wave.Target);
        }

        if (!_names.ContainsKey(_crusher))
        {
            End(CrWinner.Players);
            return;
        }

        if (_hp > 0f && Alive(_crusher) is { } crusher)
        {
            PlayerDamage body = GameAccess.Damage(crusher);
            if (GameAccess.Health(body) < GameAccess.MaxHealth(body))
            {
                Heal(_crusher);
            }
        }

        Join(now);
        if (now >= _wrathAt && _wrathCalled != _wrathAt)
        {
            _wrathCalled = _wrathAt;
            Event("wrath_ready", _crusher, Vector3.zero, (float)_random.NextDouble());
        }

        foreach (int id in _participants)
        {
            bool down = !_names.ContainsKey(id) || !Alive(id);
            if (down && _dead.Add(id))
            {
                if (_names.ContainsKey(id))
                {
                    _kills++;
                    Event("death", id, Vector3.zero);
                }

                _nextBroadcast = 0f;
            }
            else if (!down && _dead.Remove(id))
            {
                _nextBroadcast = 0f;
            }

            if (_settings.CritLength > 0f && _nextRandomCrit.TryGetValue(id, out float next) && now >= next && !_dead.Contains(id))
            {
                if (Mates(id) <= 1)
                {
                    _randomCritUntil.Remove(id);
                    _nextRandomCrit[id] = now + NextCritDelay();
                    continue;
                }

                _randomCritUntil[id] = now + _settings.CritLength;
                _nextRandomCrit[id] = now + _settings.CritLength + NextCritDelay();
                _nextBroadcast = 0f;
            }
        }

        if (now >= _phaseEnds)
        {
            End(_settings.Competition ? Leader(true) : CrWinner.Crusher);
        }
    }

    private void Join(float now)
    {
        foreach (int id in _names.Keys.ToList())
        {
            if (id == _crusher || _participants.Contains(id) || !Alive(id))
            {
                continue;
            }

            int a = _participants.Count(p => Team(p) == CrTeam.A);
            int b = _participants.Count(p => Team(p) == CrTeam.B);
            _teams[id] = a < b ? CrTeam.A : b < a ? CrTeam.B : _random.Next(2) == 0 ? CrTeam.A : CrTeam.B;
            _participants.Add(id);
            _nextRandomCrit[id] = now + NextCritDelay();
            Heal(id);
            _nextBroadcast = 0f;
        }
    }

    private void End(CrWinner winner, bool kill = true)
    {
        if (_phase != CrPhase.Playing)
        {
            return;
        }

        _winner = winner;
        _phase = CrPhase.Ended;
        _phaseEnds = Time.time + EndSeconds;
        _dashing = false;
        _preparing = false;
        if (kill && winner != CrWinner.Crusher && Alive(_crusher) is { } boss)
        {
            GameAccess.Kill(boss);
        }

        Event(winner == CrWinner.Crusher ? "crusher_win" : "players_win", _crusher, Vector3.zero);
        _nextBroadcast = 0f;
    }

    private void Reset()
    {
        _slay = null;
        _phase = CrPhase.Waiting;
        _participants.Clear();
        _dead.Clear();
        _randomCritUntil.Clear();
        _nextRandomCrit.Clear();
        _crusher = -1;
        _broken.Clear();
        _collapse.Clear();
        _teams.Clear();
        _kills = 0;
        _winner = CrWinner.None;
        _hp = 0f;
        _maxHp = 0f;
        _nextBroadcast = 0f;
    }

    private void Event(string action, int source, Vector3 point, float a = 0f, int target = -1)
    {
        if (_manager)
        {
            CrChannel.ToAll(_manager, CrMessage.Event(action, source, point, a, target));
        }
    }

    private void Broadcast(float now)
    {
        _nextBroadcast = now + 0.25f;
        _lastBroadcast = now;
        try
        {
            NativeTeams(_phase is CrPhase.Playing or CrPhase.Ended);
        }
        catch (Exception exception)
        {
            MelonLoader.MelonLogger.Warning("Crusher native teams failed: " + exception.Message);
        }

        var state = new CrSnapshot
        {
            Round = _round,
            Phase = (byte)_phase,
            Timer = _phase is CrPhase.Countdown or CrPhase.Playing or CrPhase.Ended ? Mathf.Max(0f, _phaseEnds - now) : 0f,
            MinPlayers = Math.Max(1, _settings.MinPlayers),
            Crusher = _crusher,
            CrusherName = _crusher >= 0 && _names.TryGetValue(_crusher, out string bossName) ? bossName : "",
            Profile = _profile,
            Hp = _hp,
            MaxHp = _maxHp,
            Wrath = _phase == CrPhase.Playing && now >= _wrathAt,
            WrathIn = Mathf.Max(0f, _wrathAt - now),
            Dashing = _dashing,
            Preparing = _preparing,
            Winner = (byte)_winner,
            Alive = _participants.Count(id => !_dead.Contains(id)),
            Total = _participants.Count,
            Competition = _settings.Competition,
            ScoreA = TeamScore(CrTeam.A),
            ScoreB = TeamScore(CrTeam.B),
            ScoreCrusher = CrusherScore,
            Music = _music,
            MusicSeq = _musicSeq,
            MusicTime = _music > 0 ? now - _musicStart : 0f,
            Rubble = RubbleUpdate(now)
        };

        foreach (var (id, name) in _names)
        {
            bool participant = _participants.Contains(id);
            state.Players.Add(new CrPlayerState
            {
                Id = id,
                Name = name,
                Participant = participant,
                Alive = id == _crusher ? _phase == CrPhase.Playing : participant && !_dead.Contains(id),
                Crit = _phase == CrPhase.Playing ? CritTier(id, now) : (byte)0,
                CritLeft = _randomCritUntil.TryGetValue(id, out float until) ? Mathf.Max(0f, until - now) : 0f,
                Damage = _dealt.TryGetValue(id, out float dealt) ? dealt : 0f,
                Team = _phase is CrPhase.Playing or CrPhase.Ended ? Team(id) : CrTeam.None
            });
        }

        CrChannel.ToAll(_manager, CrMessage.Snapshot(state));
    }

    // Breaks reach clients at once through "break" events; the full rubble list only reconciles late joiners and
    // lost packets, so it rides along about once a second instead of in every snapshot.
    private string RubbleUpdate(float now)
    {
        int clients = _manager && _manager.ServerManager.Started ? _manager.ServerManager.Clients.Count : 0;
        if (now < _rubbleAt && clients == _rubbleClients)
        {
            return null;
        }

        _rubbleAt = now + RubbleInterval;
        _rubbleClients = clients;
        return CrRubble.Encode(_broken);
    }
}
