using Il2Cpp;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Crusher;

internal sealed class KingFrostAbilities : CrAbilities
{
    internal const float ChargeCooldown = 10f;
    internal const float ShatterCooldown = 15f;
    internal const float HoverLimit = 3f;
    internal const float DashSpeed = 36f;
    internal const float DashDistance = 24f;
    internal const float DashTime = 0.9f;
    internal const float HitRadius = 1.8f;
    internal const float ShatterMinSpeed = 18f;

    private enum Charge
    {
        None,
        Prep,
        Dash
    }

    private readonly HashSet<int> _hit = new();
    private Charge _charge;
    private float _chargeReady;
    private float _shatterReady;
    private float _prepStart;
    private float _nextSwing;
    private float _swingHit;
    private bool _prepAir;
    private Vector3 _dashDirection;
    private float _dashUntil;
    private float _travelled;
    private FPScontroller _controller;
    private PlayerNetworkController _avatar;

    internal KingFrostAbilities(CrView view) : base(view)
    {
    }

    internal override bool Busy => _charge != Charge.None;

    internal override float SpeedFactor => _charge == Charge.Prep && !_prepAir ? 0.35f : 1f;

    internal bool ShatterReady => Time.time >= _shatterReady;

    internal override void Update(PlayerNetworkController avatar, FPScontroller controller)
    {
        _avatar = avatar;
        _controller = controller;
        float now = Time.time;
        var movement = controller.JJCOFCDEKPA;
        if (Input.GetMouseButtonDown(0) && now >= _nextSwing)
        {
            _nextSwing = now + 0.4f;
            _swingHit = now + 0.15f;
            View.Send(CrMessage.Intent("swing", -1, 0f, avatar.transform.position));
        }

        if (_swingHit > 0f && now >= _swingHit)
        {
            _swingHit = 0f;
            View.Smash(GameAccess.Eye(avatar) + GameAccess.Aim(avatar).normalized * 2.4f, 1.8f, 11f, 2);
            Slash(avatar);
        }

        switch (_charge)
        {
            case Charge.None:
                if (Input.GetKeyDown(KeyCode.R) && now >= _chargeReady && !View.Boss.Slamming)
                {
                    _charge = Charge.Prep;
                    _prepStart = now;
                    _prepAir = !GameAccess.Grounded(controller);
                    View.Send(CrMessage.Intent("prep", -1, 0f, avatar.transform.position, true));
                }

                break;
            case Charge.Prep:
                if (_prepAir)
                {
                    View.Boss.GravityOverride = 0f;
                    movement.gravityNow = 0f;
                    GameAccess.SetVelocity(controller, Vector3.zero);
                }

                if (Random.value < 0.6f)
                {
                    Vector3 around = avatar.transform.position + Vector3.up * Random.Range(0.5f, 3.5f) + Random.insideUnitSphere * 1.6f;
                    CrFx.Emit("smoke", around, (avatar.transform.position + Vector3.up * 2f - around) * 1.5f, 0.45f, 0.1f, 0.5f, new Color(1f, 1f, 1f, 0.2f), 0f, FxMode.Billboard, false);
                }

                if (!Input.GetKey(KeyCode.R) || (_prepAir && now - _prepStart >= HoverLimit))
                {
                    StartDash(avatar, controller, now);
                }

                break;
            case Charge.Dash:
                View.Boss.GravityOverride = 0f;
                movement.gravityNow = 0f;
                break;
        }
    }

    internal override void LateUpdate(PlayerNetworkController avatar, FPScontroller controller)
    {
        if (_charge != Charge.Dash)
        {
            return;
        }

        float now = Time.time;
        float dt = Time.deltaTime;
        CharacterController body = controller.GDNFJHHELFD;
        if (!body || dt <= 0f)
        {
            return;
        }

        Vector3 step = _dashDirection * DashSpeed * dt;
        Vector3 before = avatar.transform.position;
        View.Smash(before + Vector3.up * 2.3f + _dashDirection * 2.2f, 2.4f, 20f, 6);
        body.Move(step);
        Vector3 after = avatar.transform.position;
        float moved = (after - before).magnitude;
        _travelled += moved;
        GameAccess.SetVelocity(controller, Vector3.zero);
        GameAccess.ResetFall(controller);
        Vector3 from = before + Vector3.up * 1.8f;
        Vector3 to = after + Vector3.up * 1.8f;
        foreach (PlayerNetworkController target in View.Targets())
        {
            int id = target.OwnerId;
            if (_hit.Contains(id))
            {
                continue;
            }

            Vector3 chest = target.transform.position + Vector3.up * 1f;
            if (Segment(chest, from, to) <= HitRadius || Segment(chest, before + Vector3.up * 0.6f, after + Vector3.up * 0.6f) <= HitRadius)
            {
                _hit.Add(id);
                View.Send(CrMessage.Intent("charge_hit", id, _travelled, after));
            }
        }

        bool wall = _travelled > 0.6f && moved < step.magnitude * 0.4f;
        if (wall || _travelled >= DashDistance || now >= _dashUntil)
        {
            EndDash(controller, wall);
        }
    }

    internal override void Land(float fallSpeed, bool slammed)
    {
        if (!slammed || !_avatar || Time.time < _shatterReady || fallSpeed < ShatterMinSpeed)
        {
            return;
        }

        _shatterReady = Time.time + ShatterCooldown;
        View.Send(CrMessage.Intent("shatter", -1, fallSpeed, _avatar.transform.position));
        View.Smash(_avatar.transform.position + Vector3.up * 0.5f, 7f, 15f, 12);
    }

    internal override void Stop()
    {
        if (_charge != Charge.None && _controller)
        {
            EndDash(_controller, false);
        }

        _charge = Charge.None;
    }

    internal override IEnumerable<CrSkill> Skills()
    {
        float now = Time.time;
        yield return new CrSkill("ICE CHARGE", "R", Mathf.Max(0f, _chargeReady - now), _charge != Charge.None);
        yield return new CrSkill("ICE SHATTER", "CTRL IN AIR", Mathf.Max(0f, _shatterReady - now), View.Boss.Slamming && now >= _shatterReady);
        yield return new CrSkill("WRATH OF FROSTMOURNE", "LMB", View.State.Wrath ? 0f : View.State.WrathIn, View.State.Wrath);
        yield return new CrSkill("CRUSHER JUMP", "SPACE IN AIR", 0f, View.Boss.SuperUsed);
    }

    private void StartDash(PlayerNetworkController avatar, FPScontroller controller, float now)
    {
        _dashDirection = GameAccess.Aim(avatar).normalized;
        if (GameAccess.Grounded(controller) && _dashDirection.y < 0f)
        {
            _dashDirection.y = 0f;
            _dashDirection.Normalize();
        }

        _charge = Charge.Dash;
        _travelled = 0f;
        _dashUntil = now + DashTime;
        _chargeReady = now + ChargeCooldown;
        _hit.Clear();
        View.Boss.GravityOverride = 0f;
        controller.JJCOFCDEKPA.gravityNow = 0f;
        if (_dashDirection.y > 0.05f)
        {
            GameAccess.SetVelocity(controller, Vector3.up * 0.1f);
        }

        View.Send(CrMessage.Intent("dash", -1, 0f, avatar.transform.position, true));
    }

    private void EndDash(FPScontroller controller, bool wall)
    {
        var movement = controller.JJCOFCDEKPA;
        View.Boss.GravityOverride = null;
        if (movement != null)
        {
            movement.gravityNow = View.Boss.SavedGravity;
        }

        if (_charge == Charge.Dash)
        {
            Vector3 carry = _dashDirection * (wall ? 0f : 8f);
            carry.y = Mathf.Max(0f, carry.y * 0.5f);
            GameAccess.SetVelocity(controller, carry);
            View.Send(CrMessage.Intent("dash", -1, wall ? 1f : 0f, controller.transform.position, false));
        }
        else if (_charge == Charge.Prep)
        {
            View.Send(CrMessage.Intent("prep", -1, 0f, controller.transform.position, false));
        }

        _charge = Charge.None;
    }

    private void Slash(PlayerNetworkController avatar)
    {
        Vector3 eye = GameAccess.Eye(avatar);
        Vector3 forward = GameAccess.Aim(avatar);
        forward.y = 0f;
        forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : avatar.transform.forward;
        foreach (CrPlayerState player in View.State.Players)
        {
            if (!player.Participant || !player.Alive || player.Id == View.State.Crusher)
            {
                continue;
            }

            PlayerNetworkController target = GameAccess.Avatar(player.Id);
            if (!target)
            {
                continue;
            }

            Vector3 feet = target.transform.position;
            float height = 1.9f * Mathf.Abs(target.transform.lossyScale.y);
            if (Segment(eye, feet, feet + Vector3.up * height) > CrHost.SwordReach)
            {
                continue;
            }

            Vector3 flat = feet - avatar.transform.position;
            flat.y = 0f;
            if (flat.magnitude > 1f && Vector3.Angle(forward, flat) > CrHost.SwordArc)
            {
                continue;
            }

            View.Send(CrMessage.Intent("slash", player.Id, 0f, feet));
        }
    }

    private static float Segment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector3.Distance(point, a + ab * t);
    }
}
