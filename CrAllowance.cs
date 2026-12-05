using System.Runtime.CompilerServices;
using MelonLoader;
using UnityEngine;

namespace Crusher;

internal static class CrAllowance
{
    private const string Owner = "Crusher";
    private const float Hold = 2f;
    private const float FallbackLimit = 14f;
    private static bool? _available;
    private static float _peak;
    private static float _peakUntil;
    private static float _sent = -1f;

    internal static float Allow(float speed)
    {
        if (Available)
        {
            float now = Time.unscaledTime;
            if (speed >= _peak || now >= _peakUntil)
            {
                _peak = speed;
                _peakUntil = now + Hold;
            }

            if (!Mathf.Approximately(_peak, _sent))
            {
                _sent = _peak;
                Send(_peak);
            }

            return speed;
        }

        return Mathf.Min(speed, FallbackLimit);
    }

    internal static void Release()
    {
        _peak = 0f;
        _peakUntil = 0f;
        if (_sent >= 0f && Available)
        {
            Send(0f);
        }

        _sent = -1f;
    }

    private static bool Available
    {
        get
        {
            if (_available == null)
            {
                try
                {
                    Probe();
                    _available = true;
                }
                catch (Exception exception)
                {
                    _available = false;
                    MelonLogger.Warning("NullServers movement allowance is unavailable, speeds stay under " + FallbackLimit + ": " + exception.Message);
                }
            }

            return _available == true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Probe() => _ = NullServers.Game.MovementAllowance.Ceiling;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Send(float speed)
    {
        if (speed > 0f)
        {
            NullServers.Game.MovementAllowance.Set(Owner, speed);
        }
        else
        {
            NullServers.Game.MovementAllowance.Clear(Owner);
        }
    }
}
