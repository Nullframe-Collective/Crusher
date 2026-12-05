using Il2Cpp;
using UnityEngine;

namespace Crusher;

internal sealed class CrRunner
{
    internal const float ClimbHeight = 3.2f;
    internal const float ClimbDecay = 0.8f;
    internal const int ClimbSteps = 5;
    internal const float ClimbReach = 2.6f;

    private readonly CrView _view;
    private PlayerNetworkController _avatar;
    private FPScontroller _controller;
    private float _savedAir = -1f;
    private int _armedRound = -1;
    private IntPtr _armedAvatar;
    private float _nextArsenal;
    private float _nextClimb;
    private float _lastClimb;
    private float _knockUntil;
    private float _wallUntil;
    private float _lastSpeed;

    internal CrRunner(CrView view)
    {
        _view = view;
    }

    internal int Climbs { get; private set; }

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
            _avatar = avatar;
            _controller = controller;
            _savedAir = controller.JJCOFCDEKPA.maxAirAcceleration;
        }

        if (_armedRound != _view.State.Round || _armedAvatar != avatar.Pointer || Time.time >= _nextArsenal)
        {
            GameAccess.Arsenal(avatar);
            _armedRound = _view.State.Round;
            _armedAvatar = avatar.Pointer;
            _nextArsenal = Time.time + 0.5f;
        }

        float now = Time.time;
        bool grounded = GameAccess.Grounded(controller);
        Vector3 velocity = GameAccess.Velocity(controller);
        if (grounded && now - _lastClimb > 0.2f)
        {
            Climbs = 0;
        }

        if (grounded && now > _knockUntil && _savedAir >= 0f)
        {
            controller.JJCOFCDEKPA.maxAirAcceleration = _savedAir;
        }

        if (Input.GetMouseButtonDown(0) && now >= _nextClimb && GameAccess.HoldingMelee(avatar) && Surface(avatar))
        {
            Climbs++;
            float height = ClimbHeight * Mathf.Pow(ClimbDecay, Mathf.Min(Climbs, ClimbSteps) - 1);
            float gravity = Mathf.Max(1f, controller.JJCOFCDEKPA.gravityNow);
            velocity.y = Mathf.Sqrt(2f * gravity * height);
            GameAccess.SetVelocity(controller, velocity);
            _nextClimb = now + 0.35f;
            _lastClimb = now;
        }

        if (now <= _wallUntil && !grounded)
        {
            CharacterController body = controller.GDNFJHHELFD;
            if (body && (body.collisionFlags & CollisionFlags.Sides) != 0 && _lastSpeed >= 8f)
            {
                _wallUntil = 0f;
                _view.Send(CrMessage.Intent("wallhit", -1, _lastSpeed, avatar.transform.position));
            }
        }

        _lastSpeed = new Vector2(velocity.x, velocity.z).magnitude;
    }

    internal void Knock(Vector3 velocity, float wallWindow)
    {
        PlayerNetworkController avatar = GameAccess.LocalAvatar();
        FPScontroller controller = GameAccess.Controller(avatar);
        if (!controller || controller.JJCOFCDEKPA == null || _view.IsCrusher)
        {
            return;
        }

        if (_controller != controller)
        {
            Restore();
            _avatar = avatar;
            _controller = controller;
            _savedAir = controller.JJCOFCDEKPA.maxAirAcceleration;
        }

        controller.JJCOFCDEKPA.maxAirAcceleration = 2f;
        GameAccess.SetVelocity(controller, velocity);
        _knockUntil = Time.time + 0.3f;
        _lastSpeed = new Vector2(velocity.x, velocity.z).magnitude;
        if (wallWindow > 0f)
        {
            _wallUntil = Time.time + wallWindow;
        }
    }

    private static bool Surface(PlayerNetworkController avatar)
    {
        Vector3 eye = GameAccess.Eye(avatar);
        Vector3 aim = GameAccess.Aim(avatar);
        var hits = Physics.RaycastAll(eye, aim, ClimbReach, -1, QueryTriggerInteraction.Ignore);
        if (hits == null)
        {
            return false;
        }

        foreach (RaycastHit hit in hits.OrderBy(found => found.distance))
        {
            Collider collider = hit.collider;
            if (!collider || collider.transform.IsChildOf(avatar.transform))
            {
                continue;
            }

            if (collider.GetComponentInParent<PlayerNetworkController>())
            {
                return false;
            }

            return true;
        }

        return false;
    }

    private void Restore()
    {
        if (_controller && _controller.JJCOFCDEKPA != null && _savedAir >= 0f)
        {
            _controller.JJCOFCDEKPA.maxAirAcceleration = _savedAir;
        }

        _controller = null;
        _avatar = null;
        _savedAir = -1f;
        Climbs = 0;
        _wallUntil = 0f;
    }
}
