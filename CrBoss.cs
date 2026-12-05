using Il2Cpp;
using UnityEngine;

namespace Crusher;

internal sealed class CrBoss
{
    internal const float SpeedFactor = 1.3f;
    internal const float JumpBoost = 1.3f;
    internal const int AirJumps = 2;
    internal const float SuperUp = 17f;
    internal const float SuperForward = 15f;
    internal const float SlamSpeed = 32f;
    internal const float BodyHeight = 1.05f;
    internal const float BodyRadius = 0.27f;

    private readonly CrView _view;
    private readonly Dictionary<int, float> _stompAt = new();
    private readonly List<(Renderer Renderer, UnityEngine.Rendering.ShadowCastingMode Mode)> _hidden = new();
    private Transform _healthBar;
    private Vector3 _healthBarScale;
    private FPScontroller _controller;
    private PlayerNetworkController _avatar;
    private CrAbilities _abilities;
    private string _abilitiesProfile;
    private (float Walk, float Run, float Crouch, float Air, float Gravity, bool Crouching) _saved;
    private (List<WeaponScript> Owned, WeaponScript Current) _loadout;
    private (float Height, float Radius, Vector3 Center, float Step, float Stand, float StandCenter) _body;
    private float _jumpStart = -1f;
    private bool _wasGrounded = true;
    private float _airTime;
    private float _fallPeak;

    internal CrBoss(CrView view)
    {
        _view = view;
    }

    internal bool Active => _avatar;

    internal int AirJumpsUsed { get; private set; }

    internal bool SuperUsed => AirJumpsUsed >= AirJumps;

    internal bool Slamming { get; private set; }

    internal bool Grounded { get; private set; } = true;

    internal CrAbilities Abilities => _abilities;

    internal FPScontroller Controller => _controller;

    internal PlayerNetworkController Avatar => _avatar;

    internal float SavedGravity => _saved.Gravity;

    internal float SavedAir => _saved.Air;

    internal float? GravityOverride { get; set; }

    internal void Enforce(FPScontroller controller)
    {
        if (!_controller || !controller || controller.Pointer != _controller.Pointer)
        {
            return;
        }

        if (Mathf.Abs(controller.transform.localScale.x - CrView.BossScale) > 0.001f)
        {
            controller.transform.localScale = Vector3.one * CrView.BossScale;
        }

        controller.EFCLEMAFHPC = BodyHeight;
        controller.LHMEINFJJGN = BodyHeight * 0.5f + 0.04f;
        CharacterController body = controller.GDNFJHHELFD;
        if (body)
        {
            body.height = BodyHeight;
            body.radius = BodyRadius;
        }

        if (GravityOverride is { } gravity && controller.JJCOFCDEKPA != null)
        {
            controller.JJCOFCDEKPA.gravityNow = gravity;
        }

        GameAccess.ResetFall(controller);
    }

    internal void Update(PlayerNetworkController avatar)
    {
        FPScontroller controller = GameAccess.Controller(avatar);
        if (!avatar || !controller || controller.JJCOFCDEKPA == null)
        {
            Restore();
            return;
        }

        if (_controller != controller)
        {
            Restore();
            Setup(avatar, controller);
        }

        if (_abilitiesProfile != _view.State.Profile)
        {
            _abilities?.Stop();
            _abilities = CrProfiles.Create(_view.State.Profile, _view);
            _abilitiesProfile = _view.State.Profile;
        }

        var movement = controller.JJCOFCDEKPA;
        if (_healthBar && _healthBar.localScale != Vector3.zero)
        {
            _healthBar.localScale = Vector3.zero;
        }

        GameAccess.Only(avatar, "Katana");
        GameAccess.ResetFall(controller);
        movement.canCrouch = false;
        ApplySpeed(movement, SpeedFactor * (_abilities?.SpeedFactor ?? 1f));
        var jumping = controller.CCMPMFKGFML;
        if (jumping != null && jumping.jumping && jumping.lastStartTime != _jumpStart)
        {
            _jumpStart = jumping.lastStartTime;
            Vector3 lift = GameAccess.Velocity(controller);
            if (lift.y > 0f)
            {
                lift.y *= JumpBoost;
                GameAccess.SetVelocity(controller, lift);
            }
        }

        float now = Time.time;
        float dt = Time.deltaTime;
        bool grounded = GameAccess.Grounded(controller);
        Grounded = grounded;
        Vector3 velocity = GameAccess.Velocity(controller);
        bool busy = _abilities?.Busy == true;
        if (!grounded)
        {
            _airTime += dt;
            _fallPeak = Mathf.Max(_fallPeak, -velocity.y);
        }

        if (!grounded && !busy && !SuperUsed && _airTime > 0.1f && Input.GetKeyDown(KeyCode.Space))
        {
            AirJumpsUsed++;
            Vector3 forward = GameAccess.Aim(avatar);
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : avatar.transform.forward;
            movement.maxAirAcceleration = 3f;
            GameAccess.SetVelocity(controller, forward * SuperForward + Vector3.up * SuperUp);
            _fallPeak = 0f;
            _view.Send(CrMessage.Intent("superjump", -1, 0f, avatar.transform.position));
        }

        if (!grounded && !busy && !Slamming && Input.GetKeyDown(KeyCode.LeftControl))
        {
            Slamming = true;
            _view.Send(CrMessage.Intent("slam", -1, 0f, avatar.transform.position));
        }

        if (Slamming && !grounded && !busy)
        {
            velocity = GameAccess.Velocity(controller);
            if (velocity.y > -SlamSpeed)
            {
                velocity.y = -SlamSpeed;
                GameAccess.SetVelocity(controller, velocity);
            }
        }

        if (!grounded && velocity.y < -8f)
        {
            Stomp(avatar, controller, -velocity.y, now);
        }

        if (grounded && !_wasGrounded)
        {
            _abilities?.Land(_fallPeak, Slamming);
            if (Slamming)
            {
                _view.Send(CrMessage.Intent("land", -1, _fallPeak, avatar.transform.position));
                _view.Smash(avatar.transform.position, 3.2f, 10f, 4);
            }
            else if (_fallPeak >= 6f)
            {
                _view.Send(CrMessage.Intent("touchdown", -1, _fallPeak, avatar.transform.position));
            }
        }

        if (grounded)
        {
            AirJumpsUsed = 0;
            Slamming = false;
            _airTime = 0f;
            _fallPeak = 0f;
            if (!busy)
            {
                movement.maxAirAcceleration = _saved.Air;
            }
        }

        _wasGrounded = grounded;
        _abilities?.Update(avatar, controller);
    }

    internal void LateUpdate()
    {
        if (_avatar && _controller)
        {
            _abilities?.LateUpdate(_avatar, _controller);
        }
    }

    private void Stomp(PlayerNetworkController avatar, FPScontroller controller, float speed, float now)
    {
        Vector3 feet = avatar.transform.position;
        foreach (PlayerNetworkController target in _view.Targets())
        {
            Vector3 offset = feet - target.transform.position;
            if (new Vector2(offset.x, offset.z).magnitude > 1.7f || offset.y < 0.6f || offset.y > 2.7f)
            {
                continue;
            }

            int id = target.OwnerId;
            if (_stompAt.TryGetValue(id, out float last) && now - last < 0.6f)
            {
                continue;
            }

            _stompAt[id] = now;
            _view.Send(CrMessage.Intent("stomp", id, speed, feet));
            Vector3 velocity = GameAccess.Velocity(controller);
            velocity.y = 9f;
            GameAccess.SetVelocity(controller, velocity);
            Slamming = false;
            break;
        }
    }

    private void Setup(PlayerNetworkController avatar, FPScontroller controller)
    {
        _controller = controller;
        _avatar = avatar;
        var movement = controller.JJCOFCDEKPA;
        _saved = (movement.WalkSpeedNow, movement.RunSpeedNow, movement.CrouchSpeedNow, movement.maxAirAcceleration, movement.gravityNow, movement.canCrouch);
        _loadout = GameAccess.Loadout(avatar);
        _jumpStart = controller.CCMPMFKGFML != null ? controller.CCMPMFKGFML.lastStartTime : -1f;
        CharacterController body = controller.GDNFJHHELFD;
        if (body)
        {
            _body = (body.height, body.radius, body.center, body.stepOffset, controller.EFCLEMAFHPC, controller.LHMEINFJJGN);
            body.height = BodyHeight;
            body.radius = BodyRadius;
            body.center = new Vector3(0f, BodyHeight * 0.5f + 0.04f, 0f);
            body.stepOffset = Mathf.Min(body.stepOffset, BodyHeight * 0.4f);
        }

        _hidden.Clear();
        Transform local = avatar.transform.Find("MainAnimData");
        if (local)
        {
            foreach (Renderer renderer in local.GetComponentsInChildren<Renderer>(true))
            {
                _hidden.Add((renderer, renderer.shadowCastingMode));
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
        }

        _healthBar = avatar.transform.Find("HUD/HealthBar");
        if (_healthBar)
        {
            _healthBarScale = _healthBar.localScale;
            _healthBar.localScale = Vector3.zero;
        }

        _wasGrounded = true;
        AirJumpsUsed = 0;
        Slamming = false;
        _stompAt.Clear();
    }

    private void ApplySpeed(FPScontroller.FPScontrollerMovement movement, float factor)
    {
        float walk = _saved.Walk * factor;
        float run = walk;
        float crouch = _saved.Crouch * factor;
        float limit = CrAllowance.Allow(Math.Max(walk, Math.Max(run, crouch)) * 1.05f);
        movement.WalkSpeedNow = Mathf.Min(walk, limit);
        movement.RunSpeedNow = Mathf.Min(run, limit);
        movement.CrouchSpeedNow = Mathf.Min(crouch, limit);
    }

    private void Restore()
    {
        _abilities?.Stop();
        _abilities = null;
        _abilitiesProfile = null;
        if (_controller && _controller.JJCOFCDEKPA != null)
        {
            var movement = _controller.JJCOFCDEKPA;
            movement.WalkSpeedNow = _saved.Walk;
            movement.RunSpeedNow = _saved.Run;
            movement.CrouchSpeedNow = _saved.Crouch;
            movement.maxAirAcceleration = _saved.Air;
            movement.gravityNow = _saved.Gravity;
            movement.canCrouch = _saved.Crouching;
            CharacterController body = _controller.GDNFJHHELFD;
            if (body && _body.Height > 0f)
            {
                body.height = _body.Height;
                body.radius = _body.Radius;
                body.center = _body.Center;
                body.stepOffset = _body.Step;
                _controller.EFCLEMAFHPC = _body.Stand;
                _controller.LHMEINFJJGN = _body.StandCenter;
            }
        }

        foreach ((Renderer renderer, UnityEngine.Rendering.ShadowCastingMode mode) in _hidden)
        {
            if (renderer)
            {
                renderer.shadowCastingMode = mode;
            }
        }

        _hidden.Clear();
        if (_healthBar)
        {
            _healthBar.localScale = _healthBarScale;
        }

        _healthBar = null;
        if (_controller)
        {
            CrAllowance.Release();
        }

        if (_avatar)
        {
            GameAccess.Reload(_avatar, _loadout.Owned, _loadout.Current);
        }

        _loadout = default;
        _controller = null;
        _avatar = null;
        _body = default;
        GravityOverride = null;
        AirJumpsUsed = 0;
        Slamming = false;
        Grounded = true;
    }
}
